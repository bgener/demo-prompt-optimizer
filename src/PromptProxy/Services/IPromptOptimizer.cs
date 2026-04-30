namespace PromptProxy.Services;

public interface IPromptOptimizer
{
    string ModelName { get; }
    Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default);
}
