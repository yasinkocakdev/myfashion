using Microsoft.AspNetCore.DataProtection;
using MyFashion.Infrastructure.Claude;

namespace MyFashion.Web.Services;

/// <summary>Where the active Claude key comes from. Shown in Settings; the key itself never is.</summary>
public enum ClaudeKeySource
{
    None,
    Stored,
    Environment,
}

/// <summary>
/// Keeps the Claude API key encrypted on disk (ASP.NET Core Data Protection) in a file only the current user can read.
/// A key saved in Settings wins over the ANTHROPIC_API_KEY environment variable. The key is never sent to the browser or logged.
/// </summary>
public sealed class ClaudeKeyStore(IDataProtectionProvider protection, AppPaths paths, Func<string?>? environmentKey = null) : IClaudeKeyProvider
{
    public const string EnvironmentVariable = "ANTHROPIC_API_KEY";

    private readonly IDataProtector _protector = protection.CreateProtector("MyFashion.ClaudeKey.v1");
    private readonly Func<string?> _environmentKey = environmentKey ?? (() => Environment.GetEnvironmentVariable(EnvironmentVariable));

    private string FilePath => Path.Combine(paths.DataRoot, "secrets", "claude.dat");

    public async Task<string?> GetKeyAsync(CancellationToken cancellationToken) =>
        await ReadStoredAsync(cancellationToken).ConfigureAwait(false) ?? NullIfBlank(_environmentKey());

    public async Task<ClaudeKeySource> GetSourceAsync(CancellationToken cancellationToken)
    {
        if (await ReadStoredAsync(cancellationToken).ConfigureAwait(false) is not null)
        {
            return ClaudeKeySource.Stored;
        }

        return NullIfBlank(_environmentKey()) is null ? ClaudeKeySource.None : ClaudeKeySource.Environment;
    }

    public async Task SaveAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var folder = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(folder);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await File.WriteAllTextAsync(FilePath, _protector.Protect(key.Trim()), cancellationToken).ConfigureAwait(false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public void Clear()
    {
        if (File.Exists(FilePath))
        {
            File.Delete(FilePath);
        }
    }

    private async Task<string?> ReadStoredAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            return NullIfBlank(_protector.Unprotect(await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false)));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            // Keys changed or the file was tampered with: treat as not stored.
            return null;
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
