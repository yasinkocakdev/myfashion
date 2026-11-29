using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyFashion.Tests.Web;

/// <summary>
/// The repository is public: settings files that ship with it must never hold a secret.
/// Secrets (Instagram token, API keys) are entered in the app and stored encrypted outside the repository.
/// </summary>
public sealed partial class SettingsFilesTests
{
    [GeneratedRegex("token|secret|password|passwd|apikey|api_key|connectionstring|clientsecret", RegexOptions.IgnoreCase)]
    private static partial Regex SecretName();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MyFashion.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    public static TheoryData<string> AppSettingsFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "appsettings*.json", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                              && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            data.Add(Path.GetRelativePath(RepositoryRoot(), file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AppSettingsFiles))]
    public void App_settings_hold_no_secret_values(string relativePath)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), relativePath)));

        var offenders = new List<string>();
        Collect(json.RootElement, "", offenders);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Env_example_holds_no_secret_settings()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".env.example"))
            .Where(l => !l.TrimStart().StartsWith('#') && l.Contains('=', StringComparison.Ordinal));

        Assert.DoesNotContain(lines, l => SecretName().IsMatch(l[..l.IndexOf('=', StringComparison.Ordinal)]));
    }

    private static void Collect(JsonElement element, string path, List<string> offenders)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in element.EnumerateObject())
        {
            var name = path.Length == 0 ? property.Name : $"{path}:{property.Name}";
            if (property.Value.ValueKind == JsonValueKind.String
                && SecretName().IsMatch(property.Name)
                && !string.IsNullOrEmpty(property.Value.GetString()))
            {
                offenders.Add(name);
            }

            Collect(property.Value, name, offenders);
        }
    }
}
