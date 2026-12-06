using System.Security.Cryptography;
using MyFashion.Core.Analysis;
using MyFashion.Core.Media;

namespace MyFashion.Core.Wardrobe;

/// <summary>
/// Adds the user's own photos to the wardrobe. Each file is checked by content, re-encoded as a small JPEG
/// (which also drops EXIF such as location), skipped if already uploaded, and analyzed by the local model.
/// The original upload is deleted; only the re-encoded copy is kept.
/// </summary>
public sealed class WardrobeImporter(IMediaToolkit toolkit, IVisionAnalyzer analyzer, IWardrobeStore store, string dataRoot)
{
    /// <summary>Folder for own photos, relative to the data root. "~" cannot appear in an Instagram username, so it never collides with an account folder.</summary>
    public const string PhotoFolder = "media/~me";

    public async Task<IReadOnlyList<UploadResult>> ImportAsync(IReadOnlyList<(string FileName, Stream Content)> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        var results = new List<UploadResult>(files.Count);
        var incoming = Path.Combine(dataRoot, "incoming");
        Directory.CreateDirectory(incoming);

        for (var i = 0; i < files.Count; i++)
        {
            var (name, content) = files[i];
            if (i >= UploadCheck.MaxFiles)
            {
                results.Add(new UploadResult(name, null, UploadRejection.TooMany));
                continue;
            }

            var temp = Path.Combine(incoming, Guid.NewGuid().ToString("N"));
            try
            {
                results.Add(await ImportOneAsync(name, content, temp, cancellationToken).ConfigureAwait(false));
            }
            finally
            {
                foreach (var leftover in Directory.EnumerateFiles(incoming, Path.GetFileName(temp) + "*"))
                {
                    File.Delete(leftover);
                }
            }
        }

        return results;
    }

    private async Task<UploadResult> ImportOneAsync(string name, Stream content, string temp, CancellationToken cancellationToken)
    {
        var length = await CopyLimitedAsync(content, temp, cancellationToken).ConfigureAwait(false);
        var header = new byte[UploadCheck.HeaderLength];
        await using (var read = File.OpenRead(temp))
        {
            _ = await read.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        }

        if (UploadCheck.Check(header, length) is { } rejected)
        {
            return new UploadResult(name, null, rejected);
        }

        var sha = await HashAsync(temp, cancellationToken).ConfigureAwait(false);
        if (await store.FindBySha256Async(sha, cancellationToken).ConfigureAwait(false) is not null)
        {
            return new UploadResult(name, null, UploadRejection.Duplicate);
        }

        // The toolkit picks the decoder by extension (HEIC needs conversion first).
        var typed = temp + UploadCheck.ExtensionFor(header);
        File.Move(temp, typed);
        var relative = $"{PhotoFolder}/{sha}.jpg";
        PreparedImage prepared;
        try
        {
            prepared = await toolkit.PrepareImageAsync(typed, Path.Combine(dataRoot, relative), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The header looked like an image but it could not be decoded.
            return new UploadResult(name, null, UploadRejection.NotAnImage);
        }

        ImageAnalysis? analysis;
        try
        {
            analysis = await analyzer.AnalyzeAsync(prepared.Path, null, cancellationToken).ConfigureAwait(false);
        }
        catch (AnalysisFailedException)
        {
            // Keep the photo; the local model can be retried later and Opus can still review it.
            analysis = null;
        }

        var photo = await store.AddAsync(sha, relative, analysis, cancellationToken).ConfigureAwait(false);
        return new UploadResult(name, photo, null);
    }

    /// <summary>Copies at most one byte past the limit, so a huge upload is never written in full.</summary>
    private static async Task<long> CopyLimitedAsync(Stream source, string path, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        await using var target = File.Create(path);
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > UploadCheck.MaxBytes)
            {
                return total;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return total;
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }
}
