using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using MyFashion.Web.Services;

namespace MyFashion.Tests.Web;

public sealed class ClaudeKeyStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("myfashion-claude-").FullName;
    private string? _environmentKey;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private ClaudeKeyStore Create()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["MyFashion:DataRoot"] = _root }).Build();
        return new ClaudeKeyStore(new EphemeralDataProtectionProvider(), AppPaths.Create(config), () => _environmentKey);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Saves_encrypted_with_owner_only_permissions_and_reads_back()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = Create();

        await store.SaveAsync("sk-ant-test-not-real", ct);

        var file = Path.Combine(_root, "secrets", "claude.dat");
        Assert.DoesNotContain("sk-ant-test-not-real", await File.ReadAllTextAsync(file, ct), StringComparison.Ordinal);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        Assert.Equal("sk-ant-test-not-real", await store.GetKeyAsync(ct));
        Assert.Equal(ClaudeKeySource.Stored, await store.GetSourceAsync(ct));
    }

    [Fact]
    public async Task Stored_key_wins_over_the_environment_and_the_environment_is_the_fallback()
    {
        var ct = TestContext.Current.CancellationToken;
        _environmentKey = "from-environment";
        var store = Create();

        Assert.Equal("from-environment", await store.GetKeyAsync(ct));
        Assert.Equal(ClaudeKeySource.Environment, await store.GetSourceAsync(ct));

        await store.SaveAsync("from-settings", ct);
        Assert.Equal("from-settings", await store.GetKeyAsync(ct));

        store.Clear();
        Assert.Equal("from-environment", await store.GetKeyAsync(ct));
    }

    [Fact]
    public async Task A_tampered_file_and_no_environment_means_no_key()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = Create();
        await store.SaveAsync("k", ct);
        await File.WriteAllTextAsync(Path.Combine(_root, "secrets", "claude.dat"), "tampered", ct);

        Assert.Null(await store.GetKeyAsync(ct));
        Assert.Equal(ClaudeKeySource.None, await store.GetSourceAsync(ct));
    }
}
