namespace PromptProxy.Services;

internal static class ModelfileReader
{
    internal const string DefaultSystemPrompt =
        "Rewrite vague developer prompts into clear coding instructions. " +
        "Preserve the user's intent, keep file references and constraints when present, " +
        "and keep the rewrite concise. Prefer one or two sentences and avoid unnecessary expansion. " +
        "If the prompt contains no actionable task, ask for the missing task, context, goal, constraints, and desired output. " +
        "Return only the rewritten prompt.";

    internal static string ReadSystemPrompt(ILogger logger)
    {
        try
        {
            DirectoryInfo? dir = new(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                string path = Path.Combine(dir.FullName, "modelfiles", "prompt-optimizer");
                if (File.Exists(path))
                {
                    string? extracted = TryExtractSystemBlock(File.ReadAllText(path));
                    if (extracted != null) return extracted;
                }
                dir = dir.Parent;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read Modelfile system prompt, using default");
        }
        return DefaultSystemPrompt;
    }

    private static string? TryExtractSystemBlock(string content)
    {
        int start = content.IndexOf("SYSTEM \"\"\"", StringComparison.Ordinal);
        if (start < 0) return null;
        start += 10;
        int end = content.IndexOf("\"\"\"", start, StringComparison.Ordinal);
        return end < 0 ? null : content[start..end].Trim();
    }
}
