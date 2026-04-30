using System.Text;
using System.Text.Json;

namespace PromptProxy.Services;

public class OllamaPromptOptimizer : IPromptOptimizer
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OllamaPromptOptimizer> _logger;
    private readonly string _model;

    public OllamaPromptOptimizer(HttpClient httpClient, ILogger<OllamaPromptOptimizer> logger, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _logger = logger;
        _model = configuration.GetValue<string>("Ollama:Model") ?? "prompt-optimizer";
    }

    public string ModelName => _model;

    public async Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        JsonElement requestBody = JsonSerializer.SerializeToElement(new
        {
            model = _model,
            prompt = prompt,
            stream = false
        });

        using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(
            "/api/generate",
            requestBody,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Ollama returned {StatusCode}, falling back to original prompt", response.StatusCode);
            return prompt;
        }

        using JsonDocument doc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        string optimized = doc.RootElement.GetProperty("response").GetString() ?? prompt;

        // Trim any leading/trailing whitespace or quotes the model might add
        optimized = optimized.Trim().Trim('"');

        if (string.IsNullOrWhiteSpace(optimized))
        {
            return prompt;
        }

        return optimized;
    }
}
