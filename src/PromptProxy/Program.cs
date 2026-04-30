using PromptProxy;
using PromptProxy.Metrics;
using PromptProxy.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddReverseProxy()
    .LoadFromConfig(config.GetSection("ReverseProxy"));

builder.Services.AddSingleton<PromptAnalyzer>();
builder.Services.AddSingleton<TokenMetrics>();

builder.Services.AddHttpClient<GitHubModelsPromptOptimizer>(c =>
{
    c.BaseAddress = new Uri(config["GitHubModels:BaseUrl"] ?? "https://models.github.ai");
    c.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHttpClient<LocalRuntimePromptOptimizer>(c =>
{
    c.BaseAddress = new Uri(config["LocalRuntime:BaseUrl"] ?? "http://localhost:8080");
    c.Timeout = TimeSpan.FromSeconds(60);
});

builder.Services.AddHttpClient<OllamaPromptOptimizer>(c =>
{
    c.BaseAddress = new Uri(config["Ollama:BaseUrl"] ?? "http://localhost:11434");
    c.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSingleton<IPromptOptimizer>(sp =>
{
    ILogger<Program> logger = sp.GetRequiredService<ILogger<Program>>();
    string provider = (config["PromptOptimizer:Provider"] ?? "GitHubModels").Trim();

    IPromptOptimizer SelectGitHub()
    {
        string? token = config["GitHubModels:Token"]
            ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN")
            ?? Environment.GetEnvironmentVariable("GH_MODELS_TOKEN")
            ?? Environment.GetEnvironmentVariable("GITHUB_MODELS_TOKEN");

        if (!string.IsNullOrWhiteSpace(token))
            return sp.GetRequiredService<GitHubModelsPromptOptimizer>();

        logger.LogWarning("No GitHub token found. Checked: GitHubModels:Token, GITHUB_TOKEN, GH_MODELS_TOKEN, GITHUB_MODELS_TOKEN");
        logger.LogWarning("Falling back to LocalRuntime at {Url}", config["LocalRuntime:BaseUrl"] ?? "http://localhost:8080");
        return sp.GetRequiredService<LocalRuntimePromptOptimizer>();
    }

    IPromptOptimizer SelectDual()
    {
        logger.LogInformation("DualOptimizer active: GitHub Models and LocalRuntime run in parallel, best result wins");
        return new DualOptimizer(
            sp.GetRequiredService<GitHubModelsPromptOptimizer>(),
            sp.GetRequiredService<LocalRuntimePromptOptimizer>(),
            sp.GetRequiredService<ILogger<DualOptimizer>>());
    }

    IPromptOptimizer optimizer = provider.ToLowerInvariant() switch
    {
        "githubmodels" or "github-models" or "github_models" => SelectGitHub(),
        "both" or "dual" => SelectDual(),
        "ollama" => sp.GetRequiredService<OllamaPromptOptimizer>(),
        "localruntime" or "local-runtime" or "local_runtime"
            or "llamafile" or "localai" or "local-ai" or "local_ai"
            => sp.GetRequiredService<LocalRuntimePromptOptimizer>(),
        "passthrough" => new PassthroughOptimizer(),
        _ => throw new InvalidOperationException(
            $"Unknown PromptOptimizer:Provider '{provider}'. Valid values: GitHubModels, Both, Ollama, LocalRuntime, Passthrough.")
    };

    logger.LogInformation("Selected optimizer: {Type}, model: {Model}", optimizer.GetType().Name, optimizer.ModelName);
    return optimizer;
});

WebApplication app = builder.Build();

IPromptOptimizer activeOptimizer = app.Services.GetRequiredService<IPromptOptimizer>();
ILogger startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
startupLogger.LogInformation("============================================");
startupLogger.LogInformation("  Prompt optimizer: {Optimizer}", activeOptimizer.GetType().Name);
startupLogger.LogInformation("  Optimizer model:  {Model}", activeOptimizer.ModelName);
startupLogger.LogInformation("  Listening on:     http://localhost:4000");
startupLogger.LogInformation("============================================");

app.UseMiddleware<ProxyMiddleware>();
app.MapReverseProxy();

app.MapGet("/health", (TokenMetrics metrics) => new
{
    status = "healthy",
    metrics = new
    {
        requestsOptimized = metrics.TotalRequestsOptimized,
        requestsSkipped = metrics.TotalRequestsSkipped,
        totalOriginalTokens = metrics.TotalOriginalTokens,
        totalOptimizedTokens = metrics.TotalOptimizedTokens,
        tokensSaved = metrics.TokensSaved,
        savingsPercent = Math.Round(metrics.SavingsPercent, 1),
        totalLatencyMs = metrics.TotalLatencyMs
    }
});

app.Run();
