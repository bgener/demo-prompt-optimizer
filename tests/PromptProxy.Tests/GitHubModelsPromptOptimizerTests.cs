using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PromptProxy.Services;

namespace PromptProxy.Tests;

public class GitHubModelsPromptOptimizerTests
{
    [Fact]
    public async Task OptimizeAsync_NoToken_ReturnsOriginalPrompt()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        using HttpClient client = new(new StubHttpMessageHandler(_ => throw new InvalidOperationException()))
        {
            BaseAddress = new Uri("https://models.github.ai")
        };

        GitHubModelsPromptOptimizer optimizer = new(
            client,
            Substitute.For<ILogger<GitHubModelsPromptOptimizer>>(),
            config);

        string result = await optimizer.OptimizeAsync("fix the auth bug");

        Assert.Equal("fix the auth bug", result);
    }

    [Fact]
    public async Task OptimizeAsync_Success_ReturnsRewrittenPrompt()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GitHubModels:Token"] = "test-token",
                ["GitHubModels:Model"] = "openai/gpt-4o-mini"
            })
            .Build();

        using HttpClient client = new(new StubHttpMessageHandler(_ =>
        {
            const string body = """
            {
              "choices": [
                {
                  "message": {
                    "content": "Rewrite the auth flow with tighter scope."
                  }
                }
              ]
            }
            """;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://models.github.ai")
        };

        GitHubModelsPromptOptimizer optimizer = new(
            client,
            Substitute.For<ILogger<GitHubModelsPromptOptimizer>>(),
            config);

        string result = await optimizer.OptimizeAsync("fix the auth bug");

        Assert.Equal("Rewrite the auth flow with tighter scope.", result);
    }

    [Fact]
    public async Task OptimizeAsync_FailureStatus_ReturnsOriginalPrompt()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GitHubModels:Token"] = "test-token"
            })
            .Build();

        using HttpClient client = new(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)))
        {
            BaseAddress = new Uri("https://models.github.ai")
        };

        GitHubModelsPromptOptimizer optimizer = new(
            client,
            Substitute.For<ILogger<GitHubModelsPromptOptimizer>>(),
            config);

        string result = await optimizer.OptimizeAsync("fix the auth bug");

        Assert.Equal("fix the auth bug", result);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(handler(request));
        }
    }
}
