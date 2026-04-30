using Microsoft.Extensions.Logging;
using NSubstitute;
using PromptProxy.Metrics;

namespace PromptProxy.Tests;

public class TokenMetricsTests
{
    private readonly TokenMetrics _metrics;

    public TokenMetricsTests()
    {
        ILogger<TokenMetrics> logger = Substitute.For<ILogger<TokenMetrics>>();
        _metrics = new TokenMetrics(logger);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("test", 1)]
    [InlineData("hello world", 3)] // 11 chars / 4 = 2.75 -> 3
    [InlineData("a", 1)]
    public void EstimateTokens_ReturnsExpectedCount(string text, int expected)
    {
        Assert.Equal(expected, TokenMetrics.EstimateTokens(text));
    }

    [Fact]
    public void EstimateTokens_NullString_ReturnsZero()
    {
        Assert.Equal(0, TokenMetrics.EstimateTokens(null!));
    }

    [Fact]
    public void RecordOptimization_UpdatesTotals()
    {
        _metrics.RecordOptimization("original prompt text here", "optimized", 150);

        Assert.Equal(1, _metrics.TotalRequestsOptimized);
        Assert.True(_metrics.TotalOriginalTokens > 0);
        Assert.True(_metrics.TotalOptimizedTokens > 0);
        Assert.Equal(150, _metrics.TotalLatencyMs);
    }

    [Fact]
    public void RecordSkipped_IncrementsTotalSkipped()
    {
        _metrics.RecordSkipped("some prompt");

        Assert.Equal(1, _metrics.TotalRequestsSkipped);
        Assert.Equal(0, _metrics.TotalRequestsOptimized);
    }

    [Fact]
    public void RecordPassthrough_IncrementsTotalSkipped()
    {
        _metrics.RecordPassthrough();

        Assert.Equal(1, _metrics.TotalRequestsSkipped);
    }

    [Fact]
    public void TokensSaved_CalculatesCorrectly()
    {
        // "original prompt text" = 20 chars -> 5 tokens
        // "short" = 5 chars -> 2 tokens
        _metrics.RecordOptimization("original prompt text", "short", 100);

        Assert.True(_metrics.TokensSaved > 0);
        Assert.True(_metrics.SavingsPercent > 0);
    }

    [Fact]
    public void SavingsPercent_WhenNoRequests_ReturnsZero()
    {
        Assert.Equal(0, _metrics.SavingsPercent);
    }

    [Fact]
    public void MultipleRecords_AccumulateCorrectly()
    {
        _metrics.RecordOptimization("first original", "first opt", 100);
        _metrics.RecordOptimization("second original", "second opt", 200);
        _metrics.RecordSkipped("skipped one");

        Assert.Equal(2, _metrics.TotalRequestsOptimized);
        Assert.Equal(1, _metrics.TotalRequestsSkipped);
        Assert.Equal(300, _metrics.TotalLatencyMs);
    }
}
