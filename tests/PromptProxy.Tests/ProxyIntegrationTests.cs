using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PromptProxy.Metrics;
using PromptProxy.Services;

namespace PromptProxy.Tests;

public class ProxyIntegrationTests
{
    private readonly IPromptOptimizer _mockOptimizer = Substitute.For<IPromptOptimizer>();
    private readonly PromptAnalyzer _analyzer = new();
    private readonly TokenMetrics _metrics;
    private string? _capturedBody;
    private string? _capturedAuthorization;

    public ProxyIntegrationTests()
    {
        _metrics = new TokenMetrics(Substitute.For<ILogger<TokenMetrics>>());
        _mockOptimizer.ModelName.Returns("test-model");
    }

    private ProxyMiddleware CreateMiddleware(RequestDelegate? next = null, IConfiguration? configuration = null)
    {
        next ??= async context =>
        {
            // Capture the (possibly modified) request body
            context.Request.Body.Position = 0;
            using StreamReader reader = new(context.Request.Body, Encoding.UTF8, leaveOpen: true);
            _capturedBody = await reader.ReadToEndAsync();
            _capturedAuthorization = context.Request.Headers.Authorization.ToString();

            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"ok":true}""");
        };

        return new ProxyMiddleware(
            next,
            _mockOptimizer,
            _analyzer,
            _metrics,
            configuration ?? new ConfigurationBuilder().Build(),
            Substitute.For<ILogger<ProxyMiddleware>>());
    }

    private static DefaultHttpContext CreateHttpContext(string path, string body)
    {
        DefaultHttpContext context = new();
        context.Request.Method = "POST";
        context.Request.Path = path;
        context.Request.ContentType = "application/json";

        byte[] bytes = Encoding.UTF8.GetBytes(body);
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = bytes.Length;
        context.Response.Body = new MemoryStream();

        return context;
    }

    [Fact]
    public async Task AnthropicRequest_VaguePrompt_GetsOptimized()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "fix the auth bug" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Contains("[OPTIMIZED]", _capturedBody);
        Assert.Contains("fix the auth bug", _capturedBody);

        await _mockOptimizer.Received(1).OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnthropicRequest_ExplicitlyUnclearPrompt_GetsOptimized()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "this is a very vague unclear prompt" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Contains("[OPTIMIZED] this is a very vague unclear prompt", _capturedBody);

        await _mockOptimizer.Received(1).OptimizeAsync("this is a very vague unclear prompt", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnthropicRequest_ClearPrompt_SkipsOptimization()
    {
        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "yes" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.DoesNotContain("[OPTIMIZED]", _capturedBody);
        Assert.Contains("yes", _capturedBody);

        await _mockOptimizer.DidNotReceive().OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BypassHeader_SkipsOptimization()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "fix the auth bug" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        context.Request.Headers["X-Skip-Optimization"] = "true";
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.DoesNotContain("[OPTIMIZED]", _capturedBody);

        await _mockOptimizer.DidNotReceive().OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenAIRequest_VaguePrompt_GetsOptimized()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "gpt-4",
            messages = new[]
            {
                new { role = "system", content = "You are a helpful assistant." },
                new { role = "user", content = "change the database stuff to work better" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/chat/completions", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Contains("[OPTIMIZED]", _capturedBody);
        Assert.Contains("change the database stuff to work better", _capturedBody);
    }

    [Fact]
    public async Task NonApiPath_PassesThroughWithoutInterception()
    {
        bool nextCalled = false;
        ProxyMiddleware middleware = CreateMiddleware(async context =>
        {
            nextCalled = true;
            context.Response.StatusCode = 200;
            await Task.CompletedTask;
        });

        DefaultHttpContext context = CreateHttpContext("/some/other/path", "{}");
        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Null(_capturedBody); // Our capture delegate was not used
    }

    [Fact]
    public async Task AnthropicRequest_MultipartContent_OptimizesTextPart()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = """
        {
            "model": "claude-sonnet-4-20250514",
            "max_tokens": 1024,
            "messages": [
                {
                    "role": "user",
                    "content": [
                        { "type": "text", "text": "fix the auth bug" }
                    ]
                }
            ]
        }
        """;

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Contains("[OPTIMIZED]", _capturedBody);
    }

    [Fact]
    public async Task Metrics_TrackedCorrectly_WhenOptimized()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult("optimized prompt"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "fix the auth bug" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.Equal(1, _metrics.TotalRequestsOptimized);
        Assert.Equal(0, _metrics.TotalRequestsSkipped);
    }

    [Fact]
    public async Task Metrics_TrackedCorrectly_WhenSkipped()
    {
        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new[]
            {
                new { role = "user", content = "yes" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.Equal(0, _metrics.TotalRequestsOptimized);
        Assert.Equal(1, _metrics.TotalRequestsSkipped);
    }

    [Fact]
    public async Task MultipleUserMessages_OptimizesOnlyLast()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        string body = JsonSerializer.Serialize(new
        {
            model = "claude-sonnet-4-20250514",
            max_tokens = 1024,
            messages = new object[]
            {
                new { role = "user", content = "first message" },
                new { role = "assistant", content = "response" },
                new { role = "user", content = "fix the auth bug" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        // The last user message should be optimized
        Assert.Contains("[OPTIMIZED] fix the auth bug", _capturedBody);
        // The first user message should be unchanged
        Assert.Contains("first message", _capturedBody);
        Assert.DoesNotContain("[OPTIMIZED] first message", _capturedBody);
    }

    [Fact]
    public async Task InvalidJson_StartsWithParenthesis_SkipsGracefully()
    {
        ProxyMiddleware middleware = CreateMiddleware();

        string body = "(this is not json)";
        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Equal(body, _capturedBody);
        await _mockOptimizer.DidNotReceive().OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvalidJson_MalformedObject_SkipsGracefully()
    {
        ProxyMiddleware middleware = CreateMiddleware();

        string body = "{ \"messages\": [ { \"role\": \"user\", \"content\": \"missing quotes and brackets }";
        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Equal(body, _capturedBody);
        await _mockOptimizer.DidNotReceive().OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenAIRequest_JwtAuth_UsesConfiguredUpstreamApiKey()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenAI:ApiKey"] = "sk-test-upstream"
            })
            .Build();

        ProxyMiddleware middleware = CreateMiddleware(configuration: configuration);

        string body = JsonSerializer.Serialize(new
        {
            input = "yes"
        });

        DefaultHttpContext context = CreateHttpContext("/responses", body);
        context.Request.Headers.Authorization = "Bearer eyJ.fake.jwt";

        await middleware.InvokeAsync(context);

        Assert.Equal("Bearer sk-test-upstream", _capturedAuthorization);
    }

    [Fact]
    public async Task ResponsesApi_InputTextContentType_GetsOptimized()
    {
        _mockOptimizer.OptimizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult($"[OPTIMIZED] {callInfo.Arg<string>()}"));

        ProxyMiddleware middleware = CreateMiddleware();

        // Codex CLI sends content parts with type "input_text" instead of "text"
        string body = """
        {
            "model": "gpt-4o",
            "input": [
                {
                    "role": "user",
                    "content": [
                        { "type": "input_text", "text": "fix the auth bug" }
                    ]
                }
            ]
        }
        """;

        DefaultHttpContext context = CreateHttpContext("/responses", body);
        await middleware.InvokeAsync(context);

        Assert.NotNull(_capturedBody);
        Assert.Contains("[OPTIMIZED]", _capturedBody);
        Assert.Contains("fix the auth bug", _capturedBody);
    }

    [Fact]
    public async Task AnthropicRequest_JwtAuth_DoesNotUseOpenAIUpstreamApiKey()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenAI:ApiKey"] = "sk-test-upstream"
            })
            .Build();

        ProxyMiddleware middleware = CreateMiddleware(configuration: configuration);

        string body = JsonSerializer.Serialize(new
        {
            messages = new[]
            {
                new { role = "user", content = "yes" }
            }
        });

        DefaultHttpContext context = CreateHttpContext("/v1/messages", body);
        context.Request.Headers.Authorization = "Bearer eyJ.fake.jwt";

        await middleware.InvokeAsync(context);

        Assert.Equal("Bearer eyJ.fake.jwt", _capturedAuthorization);
    }
}
