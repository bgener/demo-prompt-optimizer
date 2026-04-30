using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PromptProxy.Metrics;
using PromptProxy.Services;

namespace PromptProxy;

public class ProxyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IPromptOptimizer _optimizer;
    private readonly string _optimizerName;
    private readonly string _modelName;
    private readonly PromptAnalyzer _analyzer;
    private readonly TokenMetrics _metrics;
    private readonly ILogger<ProxyMiddleware> _logger;
    private readonly string? _openAiUpstreamApiKey;

    private static readonly HashSet<string> OptimizablePaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/v1/messages",
        "/v1/chat/completions",
        "/responses"
    };

    public ProxyMiddleware(
        RequestDelegate next,
        IPromptOptimizer optimizer,
        PromptAnalyzer analyzer,
        TokenMetrics metrics,
        IConfiguration configuration,
        ILogger<ProxyMiddleware> logger)
    {
        _next = next;
        _optimizer = optimizer;
        _optimizerName = optimizer.GetType().Name.Replace("PromptOptimizer", "");
        _modelName = optimizer.ModelName;
        _analyzer = analyzer;
        _metrics = metrics;
        _openAiUpstreamApiKey = GetOpenAiUpstreamApiKey(configuration);
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        string path = context.Request.Path.Value ?? "";
        string method = context.Request.Method;

        // Identify auth type
        string authHeader = context.Request.Headers.Authorization.ToString();
        string authKind = string.IsNullOrWhiteSpace(authHeader) ? "no-auth"
            : authHeader.StartsWith("Bearer sk-", StringComparison.Ordinal) ? "api-key"
            : authHeader.StartsWith("Bearer eyJ", StringComparison.Ordinal) ? "jwt-token"
            : "unknown";

        // Non-optimizable paths: log one line and pass through
        if (!OptimizablePaths.Contains(path))
        {
            await _next(context);
            return;
        }

        _logger.LogInformation("--- {Method} {Path} | auth: {AuthKind} | optimizer: {Optimizer} | model: {Model} ---",
            method, path, authKind, _optimizerName, _modelName);

        string upstreamAuthKind = EnsureOpenAiUpstreamAuth(context, path, authKind);

        // Check bypass header
        if (context.Request.Headers.TryGetValue("X-Skip-Optimization", out Microsoft.Extensions.Primitives.StringValues skipHeader)
            && string.Equals(skipHeader.ToString(), "true", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("    skip: X-Skip-Optimization header present");
            _metrics.RecordPassthrough();
            await _next(context);
            _logger.LogInformation("    result: {Status}", context.Response.StatusCode);
            return;
        }

        // Read the request body
        context.Request.EnableBuffering();
        string requestBody;
        using (StreamReader reader = new(context.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            requestBody = await reader.ReadToEndAsync();
        }

        if (requestBody.Length == 0)
        {
            _logger.LogInformation("    body: empty (likely WebSocket probe or GET)");
        }

        // Try to optimize the prompt in the request
        string? modifiedBody = await TryOptimizeRequest(requestBody, path);

        if (modifiedBody != null)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(modifiedBody);
            context.Request.Body = new MemoryStream(bytes);
            context.Request.ContentLength = bytes.Length;
        }
        else
        {
            context.Request.Body.Position = 0;
        }

        await _next(context);

        int statusCode = context.Response.StatusCode;

        if (statusCode == 401 || statusCode == 403)
        {
            _logger.LogWarning("    result: {Status} AUTH REJECTED by upstream. Auth type sent: {AuthKind}. ", statusCode, upstreamAuthKind);
        }
        else
        {
            _logger.LogInformation("    result: {Status}", statusCode);
        }
    }

    private string EnsureOpenAiUpstreamAuth(HttpContext context, string path, string inboundAuthKind)
    {
        if (!IsOpenAiPath(path) || !string.Equals(inboundAuthKind, "jwt-token", StringComparison.Ordinal))
        {
            return inboundAuthKind;
        }

        if (string.IsNullOrWhiteSpace(_openAiUpstreamApiKey))
        {
            _logger.LogWarning("    auth: OpenAI request used ChatGPT/JWT auth, but no OPENAI_API_KEY or OpenAI:ApiKey is configured for upstream forwarding");
            return inboundAuthKind;
        }

        context.Request.Headers.Authorization = $"Bearer {_openAiUpstreamApiKey}";
        _logger.LogInformation("    auth: translated ChatGPT/JWT auth to upstream OpenAI API key");
        return "api-key";
    }

    private static bool IsOpenAiPath(string path)
    {
        return string.Equals(path, "/responses", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/v1/responses", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/v1/chat/completions", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetOpenAiUpstreamApiKey(IConfiguration configuration)
    {
        string? value = configuration["OpenAI:ApiKey"]
            ?? configuration["OPENAI_API_KEY"]
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private async Task<string?> TryOptimizeRequest(string requestBody, string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(requestBody))
            {
                return null;
            }

            // Skip non-JSON bodies (WebSocket handshakes, health probes, etc.)
            char first = requestBody.TrimStart()[0];
            if (first != '{' && first != '[')
            {
                return null;
            }

            JsonNode? root = JsonNode.Parse(requestBody);
            if (root == null)
            {
                return null;
            }

            // Extract the last user message based on API format
            (JsonNode? messageNode, string? userPrompt) = path switch
            {
                "/v1/messages" or "/v1/chat/completions" => ExtractUserMessageFromArray(root["messages"]?.AsArray()),
                "/responses" => ExtractResponsesApiUserMessage(root),
                _ => (null, null)
            };

            if (messageNode == null || string.IsNullOrWhiteSpace(userPrompt))
            {
                string bodyPreview = requestBody.Length > 500 ? requestBody[..500] + "..." : requestBody;
                _logger.LogWarning("  Analyzer: no user message found in body. Raw body preview:\n{Body}", bodyPreview);
                _metrics.RecordPassthrough();
                return null;
            }

            _logger.LogInformation("  IN >>> {Prompt}", userPrompt);

            // Check if this prompt should be optimized
            if (!_analyzer.ShouldOptimize(userPrompt))
            {
                _logger.LogInformation("  Analyzer: SKIP (prompt is already clear)");
                _metrics.RecordSkipped(userPrompt);
                return null;
            }

            _logger.LogInformation("  Analyzer: OPTIMIZE (vague prompt detected)");

            // Optimize the prompt
            System.Diagnostics.Stopwatch timer = _metrics.StartTimer();
            string optimized = await _optimizer.OptimizeAsync(userPrompt);
            timer.Stop();

            // If optimization returned the same prompt, skip replacement
            if (string.Equals(optimized, userPrompt, StringComparison.Ordinal))
            {
                _logger.LogInformation("  Rewrite returned same text, skipping");
                _metrics.RecordSkipped(userPrompt);
                return null;
            }

            _logger.LogInformation("  OUT <<< {Optimized}", optimized);
            _logger.LogInformation("  Stats: optimizer={Optimizer}, model={Model}, latency={Latency}ms, original={OrigLen}chars, rewritten={OptLen}chars",
                _optimizerName, _modelName, timer.ElapsedMilliseconds, userPrompt.Length, optimized.Length);
            _metrics.RecordOptimization(userPrompt, optimized, timer.ElapsedMilliseconds);

            // Replace the user message content
            ReplaceMessageContent(messageNode, optimized, path);

            return root.ToJsonString();
        }
        catch (JsonException ex)
        {
            _logger.LogDebug(ex, "Invalid JSON in request body, skipping optimization");
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to optimize prompt, forwarding original request");
            return null;
        }
    }

    private static (JsonNode? messageNode, string? userPrompt) ExtractUserMessageFromArray(JsonArray? messages)
    {
        if (messages == null || messages.Count == 0)
        {
            return (null, null);
        }

        // Find the last user message
        for (int i = messages.Count - 1; i >= 0; i--)
        {
            JsonNode? msg = messages[i];
            if (msg == null) continue;

            string? role = msg["role"]?.GetValue<string>();
            if (!string.Equals(role, "user", StringComparison.OrdinalIgnoreCase)) continue;

            string? content = ExtractTextContent(msg["content"]);
            if (content != null)
            {
                return (msg, content);
            }
        }

        return (null, null);
    }

    private static (JsonNode? messageNode, string? userPrompt) ExtractResponsesApiUserMessage(JsonNode root)
    {
        // Responses API format:
        // String input: { "input": "fix the auth bug" }
        // Array input:  { "input": [{ "role": "user", "content": "..." }] }
        JsonNode? input = root["input"];
        if (input == null)
        {
            return (null, null);
        }

        // Simple string input
        if (input is JsonValue jsonValue)
        {
            string? text = jsonValue.GetValue<string>();
            return string.IsNullOrWhiteSpace(text) ? (null, null) : (root, text);
        }

        // Array of messages (same structure as OpenAI chat)
        if (input is JsonArray messages)
        {
            return ExtractUserMessageFromArray(messages);
        }

        return (null, null);
    }

    private static string? ExtractTextContent(JsonNode? contentNode)
    {
        if (contentNode == null)
        {
            return null;
        }

        // Simple string content
        if (contentNode is JsonValue jsonValue)
        {
            return jsonValue.GetValue<string>();
        }

        // Array content: [{ "type": "text", "text": "..." }] (Anthropic)
        //            or: [{ "type": "input_text", "text": "..." }] (OpenAI Responses API)
        if (contentNode is JsonArray contentArray)
        {
            foreach (JsonNode? part in contentArray)
            {
                if (part == null)
                {
                    continue;
                }

                string? type = part["type"]?.GetValue<string>();
                if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(type, "input_text", StringComparison.OrdinalIgnoreCase))
                {
                    return part["text"]?.GetValue<string>();
                }
            }
        }

        return null;
    }

    private static void ReplaceMessageContent(JsonNode messageNode, string newContent, string path)
    {
        // Responses API: string input lives on the root node as "input"
        if (string.Equals(path, "/responses", StringComparison.OrdinalIgnoreCase))
        {
            JsonNode? input = messageNode["input"];
            if (input is JsonValue)
            {
                // String input - replace directly
                messageNode["input"] = newContent;
                return;
            }
        }

        JsonNode? contentNode = messageNode["content"];

        if (contentNode is JsonValue)
        {
            // Simple string content - replace directly
            messageNode["content"] = newContent;
        }
        else if (contentNode is JsonArray contentArray)
        {
            // Array content - replace the first text or input_text part
            foreach (JsonNode? part in contentArray)
            {
                if (part == null)
                {
                    continue;
                }

                string? type = part["type"]?.GetValue<string>();
                if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(type, "input_text", StringComparison.OrdinalIgnoreCase))
                {
                    part["text"] = newContent;
                    return;
                }
            }
        }
    }
}
