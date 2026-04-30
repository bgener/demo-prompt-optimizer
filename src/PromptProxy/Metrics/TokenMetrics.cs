using System.Diagnostics;

namespace PromptProxy.Metrics;

public class TokenMetrics(ILogger<TokenMetrics> logger)
{
    private long _totalOriginalTokens;
    private long _totalOptimizedTokens;
    private long _totalRequestsOptimized;
    private long _totalRequestsSkipped;
    private long _totalLatencyMs;

    public long TotalOriginalTokens => Interlocked.Read(ref _totalOriginalTokens);
    public long TotalOptimizedTokens => Interlocked.Read(ref _totalOptimizedTokens);
    public long TotalRequestsOptimized => Interlocked.Read(ref _totalRequestsOptimized);
    public long TotalRequestsSkipped => Interlocked.Read(ref _totalRequestsSkipped);
    public long TotalLatencyMs => Interlocked.Read(ref _totalLatencyMs);

    public long TokensSaved => TotalOriginalTokens - TotalOptimizedTokens;

    public double SavingsPercent => TotalOriginalTokens > 0
        ? (double)TokensSaved / TotalOriginalTokens * 100
        : 0;

    public void RecordOptimization(string original, string optimized, long latencyMs)
    {
        int originalTokens = EstimateTokens(original);
        int optimizedTokens = EstimateTokens(optimized);

        Interlocked.Add(ref _totalOriginalTokens, originalTokens);
        Interlocked.Add(ref _totalOptimizedTokens, optimizedTokens);
        Interlocked.Increment(ref _totalRequestsOptimized);
        Interlocked.Add(ref _totalLatencyMs, latencyMs);

        logger.LogInformation(
            """
            [Prompt Optimizer] Optimized request
              Original ({OriginalTokens} tokens): {OriginalPrompt}
              Optimized ({OptimizedTokens} tokens): {OptimizedPrompt}
              Latency: {Latency}ms | Session: {TokensSaved} tokens saved ({SavingsPercent:F1}%) across {TotalRequests} requests
            """,
            originalTokens,
            Truncate(original, 200),
            optimizedTokens,
            Truncate(optimized, 200),
            latencyMs,
            TokensSaved,
            SavingsPercent,
            TotalRequestsOptimized);
    }

    public void RecordSkipped(string prompt)
    {
        Interlocked.Increment(ref _totalRequestsSkipped);
        logger.LogDebug("[Prompt Optimizer] Skipped optimization for: {Prompt}", Truncate(prompt, 100));
    }

    public void RecordPassthrough()
    {
        Interlocked.Increment(ref _totalRequestsSkipped);
    }

    public static int EstimateTokens(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        return (int)Math.Ceiling(text.Length / 4.0);
    }

    public Stopwatch StartTimer() => Stopwatch.StartNew();

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : $"{text[..maxLength]}...";
}
