using MyFashion.Core.Analysis;
using MyFashion.Core.Media;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Data;
using MyFashion.Tests.Infrastructure;

namespace MyFashion.Tests.Core;

public sealed class WardrobeImporterTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1];
    private readonly string _root = Directory.CreateTempSubdirectory("myfashion-wardrobe-").FullName;
    private readonly SqliteTestDatabase _db = new();
    private readonly FakeToolkit _toolkit = new();
    private readonly FakeAnalyzer _analyzer = new();
    private readonly EfWardrobeStore _store;

    public WardrobeImporterTests() => _store = new EfWardrobeStore(_db, TimeProvider.System);

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private WardrobeImporter Create() => new(_toolkit, _analyzer, _store, _root);

    private static (string, Stream) File(string name, params byte[][] parts) => (name, new MemoryStream([.. parts.SelectMany(p => p)]));

    private static byte[] Unique(int i) => BitConverter.GetBytes(i);

    [Fact]
    public void Checks_content_not_names()
    {
        Assert.Equal(UploadRejection.NotAnImage, UploadCheck.Check("hello"u8, 5));
        Assert.Equal(UploadRejection.TooLarge, UploadCheck.Check(Jpeg, UploadCheck.MaxBytes + 1));
        Assert.Null(UploadCheck.Check(Jpeg, 1000));
        Assert.Equal(".png", UploadCheck.ExtensionFor([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]));
        Assert.Equal(".heic", UploadCheck.ExtensionFor([0, 0, 0, 0x18, .. "ftypheic"u8]));
    }

    [Fact]
    public async Task Rejects_text_renamed_to_jpg_and_files_over_15_mb_but_keeps_the_rest()
    {
        var results = await Create().ImportAsync(
        [
            File("not-a-photo.jpg", "hello"u8.ToArray()),
            File("huge.jpg", Jpeg, new byte[UploadCheck.MaxBytes]),
            File("ok.jpg", Jpeg, Unique(1)),
        ], TestContext.Current.CancellationToken);

        Assert.Equal(UploadRejection.NotAnImage, results[0].Rejected);
        Assert.Equal(UploadRejection.TooLarge, results[1].Rejected);
        Assert.NotNull(results[2].Photo);
        Assert.StartsWith("media/~me/", results[2].Photo!.ImagePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Imports_up_to_20_files_and_rejects_the_rest()
    {
        var files = Enumerable.Range(0, 21).Select(i => File($"{i}.jpg", Jpeg, Unique(i))).ToList();

        var results = await Create().ImportAsync(files, TestContext.Current.CancellationToken);

        Assert.Equal(20, results.Count(r => r.Photo is not null));
        Assert.Equal(UploadRejection.TooMany, results[20].Rejected);
    }

    [Fact]
    public async Task Same_photo_twice_is_stored_once()
    {
        var ct = TestContext.Current.CancellationToken;
        await Create().ImportAsync([File("a.jpg", Jpeg, Unique(7))], ct);

        var second = await Create().ImportAsync([File("a-kopya.jpg", Jpeg, Unique(7))], ct);

        Assert.Equal(UploadRejection.Duplicate, Assert.Single(second).Rejected);
        Assert.Single(await _store.ListAsync(ct));
    }

    [Fact]
    public async Task Keeps_the_photo_when_local_analysis_fails()
    {
        _analyzer.Fail = true;

        var result = Assert.Single(await Create().ImportAsync([File("a.jpg", Jpeg, Unique(1))], TestContext.Current.CancellationToken));

        Assert.NotNull(result.Photo);
        Assert.Null(result.Photo!.Analysis);
    }

    [Fact]
    public async Task Stores_the_local_analysis_and_builds_the_wardrobe()
    {
        var ct = TestContext.Current.CancellationToken;
        await Create().ImportAsync([File("a.jpg", Jpeg, Unique(1)), File("b.jpg", Jpeg, Unique(2))], ct);

        var photos = await _store.ListAsync(ct);

        var piece = Assert.Single(WardrobeItems.From(photos));
        Assert.Equal("hoodie", piece.Type);
        Assert.Equal(GarmentCategory.Top, piece.Category);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "incoming")));
    }

    [Fact]
    public async Task Undecodable_images_are_rejected_and_uploads_are_never_left_behind()
    {
        _toolkit.Fail = true;

        var result = Assert.Single(await Create().ImportAsync([File("bozuk.jpg", Jpeg, Unique(1))], TestContext.Current.CancellationToken));

        Assert.Equal(UploadRejection.NotAnImage, result.Rejected);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "incoming")));
    }

    private sealed class FakeToolkit : IMediaToolkit
    {
        public bool Fail { get; set; }

        public Task<IReadOnlyList<PreparedImage>> ExtractFramesAsync(string videoPath, string outputDirectory, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PreparedImage> PrepareImageAsync(string imagePath, string outputPath, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("cannot decode");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            System.IO.File.Copy(imagePath, outputPath, overwrite: true);
            return Task.FromResult(new PreparedImage(outputPath, 0));
        }
    }

    private sealed class FakeAnalyzer : IVisionAnalyzer
    {
        public bool Fail { get; set; }

        public string ModelName => "fake";

        public Task<ImageAnalysis> AnalyzeAsync(string imagePath, string? caption, CancellationToken cancellationToken) => Fail
            ? throw new AnalysisFailedException("model down")
            : Task.FromResult(new ImageAnalysis(true,
                [new Garment(GarmentCategory.Top, "hoodie", "black", GarmentPattern.Solid, GarmentFit.Oversized, null, BrandEvidence.None, 0.9)],
                ["streetwear"]));
    }
}
