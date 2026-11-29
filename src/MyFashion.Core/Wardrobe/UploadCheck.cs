namespace MyFashion.Core.Wardrobe;

/// <summary>Checks an uploaded file by its content (magic bytes), never by its name.</summary>
public static class UploadCheck
{
    public const long MaxBytes = 15L * 1024 * 1024;

    public const int MaxFiles = 20;

    /// <summary>Bytes needed from the start of the file to recognize its type.</summary>
    public const int HeaderLength = 12;

    public static UploadRejection? Check(ReadOnlySpan<byte> header, long length) =>
        length > MaxBytes ? UploadRejection.TooLarge
        : ExtensionFor(header) is null ? UploadRejection.NotAnImage
        : null;

    /// <summary>".jpg", ".png" or ".heic" for a recognized image, otherwise null.</summary>
    public static string? ExtensionFor(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return ".jpg";
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return ".png";
        }

        // ISO base media: bytes 4-7 are "ftyp", then the brand.
        if (header.Length >= 12 && header[4..8].SequenceEqual("ftyp"u8))
        {
            var brand = header[8..12];
            if (brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8) || brand.SequenceEqual("mif1"u8) || brand.SequenceEqual("msf1"u8))
            {
                return ".heic";
            }
        }

        return null;
    }
}
