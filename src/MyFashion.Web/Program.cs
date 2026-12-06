using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MyFashion.Core.Analysis;
using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Media;
using MyFashion.Core.Recommendations;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Brands;
using MyFashion.Infrastructure.Claude;
using MyFashion.Infrastructure.Data;
using MyFashion.Infrastructure.Instagram;
using MyFashion.Infrastructure.Media;
using MyFashion.Infrastructure.Ollama;
using MyFashion.Infrastructure.Processes;
using MyFashion.Web.Components;
using MyFashion.Web.Endpoints;
using MyFashion.Web.Security;
using MyFashion.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Paths and database
var paths = AppPaths.Create(builder.Configuration);
builder.Services.AddSingleton(paths);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContextFactory<MyFashionDbContext>(options => options.UseSqlite($"Data Source={paths.DatabasePath}"));
builder.Services.AddSingleton<IAnalysisStore, EfAnalysisStore>();
builder.Services.AddSingleton<IAnalysisReader, EfAnalysisReader>();
builder.Services.AddSingleton<IPreferencesStore, EfPreferencesStore>();
builder.Services.AddSingleton<IWardrobeStore, EfWardrobeStore>();

// Media tools (ffmpeg)
var mediaOptions = builder.Configuration.GetSection("Media").Get<MediaToolkitOptions>() ?? new MediaToolkitOptions();
builder.Services.AddSingleton(mediaOptions);
builder.Services.AddSingleton<IProcessRunner, ProcessRunner>();
builder.Services.AddSingleton<IMediaToolkit, FfmpegMediaToolkit>();

// Local AI (Ollama)
var ollamaOptions = builder.Configuration.GetSection("Ollama").Get<OllamaOptions>() ?? new OllamaOptions();
builder.Services.AddSingleton(ollamaOptions);
builder.Services.AddHttpClient<OllamaChatClient>(http => http.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddTransient<IVisionAnalyzer, OllamaVisionAnalyzer>();
builder.Services.AddTransient<OllamaRecommendationGenerator>();
builder.Services.AddTransient<ClaudeRecommendationGenerator>();
builder.Services.AddTransient<IRecommendationGenerator, SwitchingRecommendationGenerator>();

// Official Instagram API (optional). The token is encrypted at rest with Data Protection.
builder.Services.AddDataProtection()
    .SetApplicationName("MyFashion")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(paths.DataRoot, "keys")));
builder.Services.AddSingleton<InstagramCredentialStore>();
var instagramOptions = builder.Configuration.GetSection("Instagram").Get<InstagramApiOptions>() ?? new InstagramApiOptions();
builder.Services.AddSingleton(instagramOptions);
builder.Services.AddHttpClient<InstagramGraphClient>(http => http.Timeout = Timeout.InfiniteTimeSpan);

// Claude Opus (optional). The key is encrypted at rest; without one the app uses the local model.
var claudeOptions = builder.Configuration.GetSection("Claude").Get<ClaudeOptions>() ?? new ClaudeOptions();
builder.Services.AddSingleton(claudeOptions);
builder.Services.AddSingleton(sp => new ClaudeKeyStore(sp.GetRequiredService<IDataProtectionProvider>(), paths));
builder.Services.AddSingleton<IClaudeKeyProvider>(sp => sp.GetRequiredService<ClaudeKeyStore>());
builder.Services.AddHttpClient(nameof(AnthropicMessageSender), http => http.Timeout = TimeSpan.FromMinutes(10));
builder.Services.AddTransient<IClaudeMessageSender>(sp => new AnthropicMessageSender(
    sp.GetRequiredService<IClaudeKeyProvider>(),
    claudeOptions,
    sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(AnthropicMessageSender))));

// Media downloads: no automatic redirects, so a CDN URL cannot bounce the request to another host (SSRF).
builder.Services.AddHttpClient(AnalysisJobService.InstagramCdn, http => http.Timeout = TimeSpan.FromMinutes(2))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

// Brands: curated catalog, plus Wikidata research for unknown text (only the text is sent), cached in SQLite.
builder.Services.AddSingleton(BrandCatalog.Default);
builder.Services.AddSingleton(builder.Configuration.GetSection("Brands").Get<BrandOptions>() ?? new BrandOptions());
builder.Services.AddHttpClient<WikidataBrandResearcher>(http => http.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<IBrandResearcher>(sp => new CachedBrandResearcher(
    sp.GetRequiredService<WikidataBrandResearcher>(),
    sp.GetRequiredService<IDbContextFactory<MyFashionDbContext>>(),
    sp.GetRequiredService<TimeProvider>()));

// Application services
builder.Services.AddSingleton(new AnalysisRunnerOptions(paths.DataRoot));
builder.Services.AddTransient<AnalysisRunner>();
builder.Services.AddTransient(sp => new WardrobeImporter(
    sp.GetRequiredService<IMediaToolkit>(),
    sp.GetRequiredService<IVisionAnalyzer>(),
    sp.GetRequiredService<IWardrobeStore>(),
    paths.DataRoot));
builder.Services.AddSingleton<AnalysisJobService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AnalysisJobService>());
builder.Services.AddSingleton<RecommendationService>();
builder.Services.AddTransient<IStyleReviewer>(sp => new ClaudeStyleReviewer(
    sp.GetRequiredService<IClaudeMessageSender>(), claudeOptions, sp.GetRequiredService<BrandCatalog>(), paths.DataRoot));
builder.Services.AddTransient<StyleReviewService>();
builder.Services.AddSingleton<SystemCheck>();
builder.Services.AddHttpClient(nameof(SystemCheck));

builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MyFashionDbContext>>();
    await using var db = await factory.CreateDbContextAsync();
    await db.Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseSecurityHeaders();
app.UseSameOriginGuard();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapMediaEndpoints();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();

/// <summary>Entry point; public so integration tests can start the app.</summary>
public partial class Program
{
}
