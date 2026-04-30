using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PromptProxy.Services;

namespace PromptProxy.Tests;

public class DualOptimizerTests
{
    private const string Original = "fix the auth bug";

    private static DualOptimizer Build(IPromptOptimizer primary, IPromptOptimizer secondary) =>
        new(primary, secondary, Substitute.For<ILogger<DualOptimizer>>());

    [Fact]
    public async Task ModelName_CombinesBothModels()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.ModelName.Returns("gpt-4o-mini");
        secondary.ModelName.Returns("gemma-2-2b");

        Assert.Equal("gpt-4o-mini+gemma-2-2b", Build(primary, secondary).ModelName);
    }

    [Fact]
    public async Task OptimizeAsync_OnlyPrimaryChanges_ReturnsPrimary()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("Resolve the auth issue in the authentication module.");
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Original);

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal("Resolve the auth issue in the authentication module.", result);
    }

    [Fact]
    public async Task OptimizeAsync_OnlySecondaryChanges_ReturnsSecondary()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Original);
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("Resolve the auth issue in the authentication module.");

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal("Resolve the auth issue in the authentication module.", result);
    }

    [Fact]
    public async Task OptimizeAsync_BothChange_ReturnsLonger()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("Short fix.");
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("Resolve the auth issue by reviewing the authentication module and running the existing tests.");

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal("Resolve the auth issue by reviewing the authentication module and running the existing tests.", result);
    }

    [Fact]
    public async Task OptimizeAsync_BothReturnOriginal_ReturnsOriginal()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Original);
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Original);

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal(Original, result);
    }

    [Fact]
    public async Task OptimizeAsync_PrimaryThrows_ReturnsSecondaryResult()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("Resolve the auth issue.");

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal("Resolve the auth issue.", result);
    }

    [Fact]
    public async Task OptimizeAsync_BothThrow_ReturnsOriginal()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Timeout"));

        string result = await Build(primary, secondary).OptimizeAsync(Original);

        Assert.Equal(Original, result);
    }

    [Fact]
    public async Task OptimizeAsync_RunsBothInParallel()
    {
        var primary = Substitute.For<IPromptOptimizer>();
        var secondary = Substitute.For<IPromptOptimizer>();
        primary.ModelName.Returns("p");
        secondary.ModelName.Returns("s");
        primary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Original);
        secondary.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Original);

        await Build(primary, secondary).OptimizeAsync(Original);

        await primary.Received(1).OptimizeAsync(Original, Arg.Any<CancellationToken>());
        await secondary.Received(1).OptimizeAsync(Original, Arg.Any<CancellationToken>());
    }
}
