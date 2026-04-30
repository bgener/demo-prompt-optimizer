using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PromptProxy.Services;

public class LocalRuntimePromptOptimizer(
    HttpClient httpClient,
    ILogger<LocalRuntimePromptOptimizer> logger,
    IConfiguration configuration) : IPromptOptimizer
{
    public string ModelName { get; } = configuration["LocalRuntime:Model"] ?? "LLaMA_CPP";

    private readonly string _apiKey = configuration["LocalRuntime:ApiKey"] ?? "no-key";
    private readonly string _systemPrompt = ModelfileReader.ReadSystemPrompt(logger);

    public async Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpRequestMessage request = BuildRequest(prompt);
            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Local runtime returned {StatusCode}, using original prompt", response.StatusCode);
                return prompt;
            }

            using JsonDocument doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

            string? extracted = ChatCompletionsParser.ExtractContent(doc.RootElement)?.Trim().Trim('"');
            return string.IsNullOrWhiteSpace(extracted) ? prompt : extracted;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Local runtime unreachable ({Error}), using original prompt", ex.Message);
            return prompt;
        }
    }

    private HttpRequestMessage BuildRequest(string prompt)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = new StringContent(
            JsonSerializer.Serialize(new
            {
                model = ModelName,
                temperature = 0.1,
                messages = new object[]
                {
                    new { role = "system", content = _systemPrompt },
                    new { role = "user", content = prompt }
                }
            }),
            Encoding.UTF8, "application/json");
        return request;
    }
}
