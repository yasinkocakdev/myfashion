namespace MyFashion.Core.Brands;

/// <summary>What an online lookup found about text seen on clothing that is not in the catalog.</summary>
/// <param name="Name">The brand's name as the source spells it.</param>
/// <param name="Description">A short description from the source (for example "UK fashion streetwear brand").</param>
/// <param name="Website">Official website, https only, when the source has one.</param>
/// <param name="SourceUrl">Where the information came from, so the user can check it.</param>
public sealed record ExternalBrandInfo(string Name, string? Description, Uri? Website, Uri SourceUrl);

/// <summary>Looks up text read on clothing online. Only the text leaves the computer, never photos.</summary>
public interface IBrandResearcher
{
    /// <summary>Returns the brand, or null when nothing fashion-related was found. Never throws for network problems.</summary>
    Task<ExternalBrandInfo?> LookupAsync(string text, CancellationToken cancellationToken);
}
