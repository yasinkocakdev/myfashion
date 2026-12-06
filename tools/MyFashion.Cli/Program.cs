using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;
using MyFashion.Infrastructure.Claude;
using MyFashion.Infrastructure.Data;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Media;
using MyFashion.Infrastructure.Ollama;
using MyFashion.Infrastructure.Processes;

// Reviews done in Claude Code, covered by the user's Claude subscription (no API key).
//
//   dotnet run --project tools/MyFashion.Cli -- export [--reference <account>] [--out <file>]
//       Writes instructions, text, schema and photo paths (own first, then reference) as JSON.
//   dotnet run --project tools/MyFashion.Cli -- save --file <answer.json> [--reference <account>]
//       Validates the review JSON with the app's own parser and saves it; it then shows on the "Benim stilim" page.
//   dotnet run --project tools/MyFashion.Cli -- import <folder> [--model qwen3-vl:8b-instruct]
//       Adds every JPEG/PNG/HEIC in the folder to "Benim stilim" (same checks as the page, scanned by the local model).
//   dotnet run --project tools/MyFashion.Cli -- accounts
//       Lists analyzed accounts that can be used as a reference.
//
// --data-root <folder> overrides the data folder (default: the app's, or MyFashion__DataRoot).
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: import <folder> | export [--reference a] [--out f] | save --file f [--reference a] | accounts  [--data-root d]");
    return 2;
}

var dataRoot = Option("--data-root") ?? DefaultDataRoot();
var database = Path.Combine(dataRoot, "myfashion.db");
if (!File.Exists(database))
{
    Console.Error.WriteLine($"Veritabanı bulunamadı: {database}. Önce uygulamayı bir kez açıp fotoğraf ekle.");
    return 1;
}

var factory = new DbFactory(new DbContextOptionsBuilder<MyFashionDbContext>().UseSqlite($"Data Source={database}").Options);
await using (var db = factory.CreateDbContext())
{
    await db.Database.MigrateAsync();
}

var catalog = BrandCatalog.Default;
var reader = new EfAnalysisReader(factory);
var workflow = new StyleReviewWorkflow(
    new EfWardrobeStore(factory, TimeProvider.System),
    reader,
    new EfPreferencesStore(factory),
    catalog,
    new ClaudeOptions(),
    TimeProvider.System,
    (profile, ct) => BrandInsightsBuilder.BuildAsync(profile, catalog, null, 0, ct));
var reference = Option("--reference")?.TrimStart('@');

try
{
    switch (args[0])
    {
        case "accounts":
            foreach (var a in await reader.GetAccountsAsync(CancellationToken.None))
            {
                Console.WriteLine($"{a.Username}\t{a.AnalyzedImages} görsel");
            }

            return 0;

        case "import":
        {
            var folder = args.Length > 1 ? Path.GetFullPath(args[1]) : throw new ArgumentException("Klasör gerekli: import <klasör>");
            var files = Directory.EnumerateFiles(folder)
                .Where(f => Path.GetExtension(f).ToUpperInvariant() is ".JPG" or ".JPEG" or ".PNG" or ".HEIC")
                .Order(StringComparer.Ordinal)
                .ToList();
            Console.WriteLine($"{files.Count} fotoğraf bulundu. Yerel model her birini tarıyor (fotoğraf başına birkaç saniye)…");
            var ollama = new OllamaOptions { VisionModel = Option("--model") ?? "qwen3-vl:8b-instruct" };
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var importer = new WardrobeImporter(
                new FfmpegMediaToolkit(new ProcessRunner(), new MediaToolkitOptions()),
                new OllamaVisionAnalyzer(new OllamaChatClient(http, ollama), ollama),
                new EfWardrobeStore(factory, TimeProvider.System),
                dataRoot);
            int added = 0, duplicates = 0, rejected = 0, done = 0;
            foreach (var chunk in files.Chunk(UploadCheck.MaxFiles))
            {
                var streams = chunk.Select(f => (Path.GetFileName(f), (Stream)File.OpenRead(f))).ToList();
                try
                {
                    foreach (var result in await importer.ImportAsync(streams, CancellationToken.None))
                    {
                        if (result.Photo is not null) added++;
                        else if (result.Rejected == UploadRejection.Duplicate) duplicates++;
                        else { rejected++; Console.WriteLine($"  atlandı: {result.FileName} ({result.Rejected})"); }
                    }
                }
                finally
                {
                    foreach (var (_, stream) in streams)
                    {
                        await stream.DisposeAsync();
                    }
                }

                done += chunk.Length;
                Console.WriteLine($"{done}/{files.Count} işlendi");
            }

            Console.WriteLine($"Bitti: {added} eklendi, {duplicates} zaten vardı, {rejected} atlandı.");
            return 0;
        }

        case "export":
        {
            var input = await workflow.BuildInputAsync(reference, CancellationToken.None);
            var built = new ClaudeStyleReviewer(new NoSender(), new ClaudeOptions(), catalog, dataRoot).BuildRequest(input);
            var images = built.Request.Images.Select(i => i.Path).ToList();
            var package = new JsonObject
            {
                ["instructions"] = built.Request.System,
                ["text"] = built.Request.UserText,
                ["schema"] = built.Request.Schema.DeepClone(),
                ["own_photos"] = new JsonArray([.. images.Take(built.OwnPhotoCount).Select(p => (JsonNode)p)]),
                ["reference_photos"] = new JsonArray([.. images.Skip(built.OwnPhotoCount).Select(p => (JsonNode)p)]),
                ["reference_account"] = reference,
            };
            var json = package.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            if (Option("--out") is { } outFile)
            {
                await File.WriteAllTextAsync(outFile, json);
                Console.WriteLine($"{outFile}: {built.OwnPhotoCount} kendi fotoğrafı, {images.Count - built.OwnPhotoCount} referans fotoğrafı.");
            }
            else
            {
                Console.WriteLine(json);
            }

            return 0;
        }

        case "save":
        {
            var file = Option("--file") ?? throw new ArgumentException("--file gerekli.");
            var saved = await workflow.SaveAsync(reference, await File.ReadAllTextAsync(file), StyleReviewWorkflow.ClaudeCodeModel, new ClaudeUsage(0, 0), CancellationToken.None);
            Console.WriteLine($"Kaydedildi (#{saved.Record.Id}): {saved.Review.Good.Count} iyi giden, {saved.Review.Fix.Count} düzeltilecek, " +
                $"{saved.Review.Buy.Count} alınacak, {saved.Review.Outfits.Count} kombin. Benim stilim sayfasında görünür.");
            return 0;
        }

        default:
            Console.Error.WriteLine($"Bilinmeyen komut: {args[0]}");
            return 2;
    }
}
catch (AnalysisFailedException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string DefaultDataRoot()
{
    var configured = Environment.GetEnvironmentVariable("MyFashion__DataRoot");
    if (!string.IsNullOrWhiteSpace(configured))
    {
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
    }

    var baseDir = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
        : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    return Path.Combine(baseDir, "MyFashion");
}

internal sealed class DbFactory(DbContextOptions<MyFashionDbContext> options) : IDbContextFactory<MyFashionDbContext>
{
    public MyFashionDbContext CreateDbContext() => new(options);
}

/// <summary>The CLI only builds requests; Claude Code itself does the reviewing.</summary>
internal sealed class NoSender : IClaudeMessageSender
{
    public Task<ClaudeReply> SendAsync(ClaudeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> CheckKeyAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();
}
