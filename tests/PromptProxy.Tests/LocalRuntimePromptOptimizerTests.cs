using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PromptProxy.Services;

namespace PromptProxy.Tests;

public class LocalRuntimePromptOptimizerTests
{
    [Fact]
    public async Task OptimizeAsync_Success_ReturnsRewrittenPrompt()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LocalRuntime:Model"] = "LLaMA_CPP",
                ["LocalRuntime:ApiKey"] = "no-key"
            })
            .Build();

        using HttpClient client = new(new StubHttpMessageHandler(_ =>
        {
            const string body = """
            {
              "choices": [
                {
                  "message": {
                    "content": "Limit the auth fix to auth-related files and verify the existing tests still pass."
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
            BaseAddress = new Uri("http://localhost:8080")
        };

        LocalRuntimePromptOptimizer optimizer = new(
            client,
            Substitute.For<ILogger<LocalRuntimePromptOptimizer>>(),
            config);

        string result = await optimizer.OptimizeAsync("fix the auth bug");

        Assert.Equal("Limit the auth fix to auth-related files and verify the existing tests still pass.", result);
    }

    [Fact]
    public async Task OptimizeAsync_FailureStatus_ReturnsOriginalPrompt()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        using HttpClient client = new(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)))
        {
            BaseAddress = new Uri("http://localhost:8080")
        };

        LocalRuntimePromptOptimizer optimizer = new(
            client,
            Substitute.For<ILogger<LocalRuntimePromptOptimizer>>(),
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
