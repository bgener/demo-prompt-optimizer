namespace PromptProxy.Services;

public class PassthroughOptimizer : IPromptOptimizer
{
    public string ModelName => "none";

    public Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(prompt);
    }
}
