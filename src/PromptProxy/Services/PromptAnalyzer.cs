using System.Text.RegularExpressions;

namespace PromptProxy.Services;

public partial class PromptAnalyzer
{
    private static readonly HashSet<string> ShortPassthroughPhrases = new(StringComparer.OrdinalIgnoreCase)
    {
        "yes", "no", "ok", "okay", "sure", "continue", "go ahead", "looks good",
        "lgtm", "thanks", "thank you", "done", "next", "correct", "right",
        "proceed", "approved", "confirm", "y", "n", "yep", "nope"
    };

    public bool ShouldOptimize(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
            return false;

        string trimmed = prompt.Trim();

        if (ShortPassthroughPhrases.Contains(trimmed))
            return false;

        if (ContainsCodeBlock(trimmed) || ContainsStructuredList(trimmed))
            return false;

        if (ContainsFilePath(trimmed) || ContainsLineNumbers(trimmed))
            return false;

        return true;
    }

    private static bool ContainsFilePath(string prompt) => FilePathRegex().IsMatch(prompt);

    private static bool ContainsLineNumbers(string prompt) => LineNumberRegex().IsMatch(prompt);

    private static bool ContainsCodeBlock(string prompt) => prompt.Contains("```");

    private static bool ContainsStructuredList(string prompt) => StructuredListRegex().IsMatch(prompt);

    // Extension must be 2-5 letters only — prevents matching version numbers like "4.1" or model names like "gpt-4.1-nano"
    [GeneratedRegex(@"[\w./\\]+\.[a-zA-Z]{2,5}(?::\d+)?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FilePathRegex();

    [GeneratedRegex(@"\b(?:line\s+\d+|L\d+|lines?\s+\d+\s*[-–]\s*\d+)\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LineNumberRegex();

    [GeneratedRegex(@"(?m)^\s*(?:\d+\.\s|[-*]\s)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StructuredListRegex();
}
