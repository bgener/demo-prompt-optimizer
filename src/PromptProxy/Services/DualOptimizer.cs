namespace PromptProxy.Services;

// Runs two optimizers in parallel, logs both results, and returns the better rewrite.
public class DualOptimizer : IPromptOptimizer
{
    private readonly IPromptOptimizer _primary;
    private readonly IPromptOptimizer _secondary;
    private readonly ILogger<DualOptimizer> _logger;

    public DualOptimizer(IPromptOptimizer primary, IPromptOptimizer secondary, ILogger<DualOptimizer> logger)
    {
        _primary = primary;
        _secondary = secondary;
        _logger = logger;
    }

    public string ModelName => $"{_primary.ModelName}+{_secondary.ModelName}";

    public async Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        Task<string> primaryTask = SafeOptimize(_primary, prompt, cancellationToken);
        Task<string> secondaryTask = SafeOptimize(_secondary, prompt, cancellationToken);

        await Task.WhenAll(primaryTask, secondaryTask);

        string primaryResult = await primaryTask;
        string secondaryResult = await secondaryTask;

        _logger.LogInformation("  [{Model}]: {Result}", _primary.ModelName, primaryResult);
        _logger.LogInformation("  [{Model}]: {Result}", _secondary.ModelName, secondaryResult);

        string winner = PickBest(prompt, primaryResult, secondaryResult);
        string winnerName = string.Equals(winner, primaryResult, StringComparison.Ordinal)
            ? _primary.ModelName
            : _secondary.ModelName;

        _logger.LogInformation("  [Winner]: {Model}", winnerName);
        return winner;
    }

    private static string PickBest(string original, string primary, string secondary)
    {
        bool primaryChanged = !string.Equals(primary, original, StringComparison.Ordinal);
        bool secondaryChanged = !string.Equals(secondary, original, StringComparison.Ordinal);

        if (primaryChanged && !secondaryChanged) return primary;
        if (secondaryChanged && !primaryChanged) return secondary;

        // Both changed or both unchanged: prefer the longer (more specific) result
        return primary.Length >= secondary.Length ? primary : secondary;
    }

    private async Task<string> SafeOptimize(IPromptOptimizer optimizer, string prompt, CancellationToken cancellationToken)
    {
        try
        {
            return await optimizer.OptimizeAsync(prompt, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "{Optimizer} failed, using original prompt", optimizer.GetType().Name);
            return prompt;
        }
    }
}
