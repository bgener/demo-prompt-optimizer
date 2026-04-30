using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PromptProxy.Services;

public class GitHubModelsPromptOptimizer(
    HttpClient httpClient,
    ILogger<GitHubModelsPromptOptimizer> logger,
    IConfiguration configuration) : IPromptOptimizer
{
    public string ModelName { get; } = configuration["GitHubModels:Model"] ?? "openai/gpt-4o-mini";

    private readonly string _apiVersion = configuration["GitHubModels:ApiVersion"] ?? "2026-03-10";
    private readonly string? _token = ResolveToken(configuration);
    private readonly string _systemPrompt = ModelfileReader.ReadSystemPrompt(logger);

    public async Task<string> OptimizeAsync(string prompt, CancellationToken cancellationToken = default)
    {
        if (_token == null)
        {
            logger.LogWarning("No GitHub Models token found. Set GitHubModels:Token or GITHUB_TOKEN");
            return prompt;
        }

        try
        {
            using HttpRequestMessage request = BuildRequest(prompt);
            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("GitHub Models returned {StatusCode}, using original prompt", response.StatusCode);
                return prompt;
            }

            using JsonDocument doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

            string? extracted = ChatCompletionsParser.ExtractContent(doc.RootElement)?.Trim().Trim('"');
            return string.IsNullOrWhiteSpace(extracted) ? prompt : extracted;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("GitHub Models unreachable ({Error}), using original prompt", ex.Message);
            return prompt;
        }
    }

    private HttpRequestMessage BuildRequest(string prompt)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/inference/chat/completions");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Headers.Add("X-GitHub-Api-Version", _apiVersion);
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

    private static string? ResolveToken(IConfiguration configuration)
    {
        string? token = configuration["GitHubModels:Token"]
            ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN")
            ?? Environment.GetEnvironmentVariable("GH_MODELS_TOKEN")
            ?? Environment.GetEnvironmentVariable("GITHUB_MODELS_TOKEN");
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }
}
