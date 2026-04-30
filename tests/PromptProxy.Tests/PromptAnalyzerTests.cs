using PromptProxy.Services;

namespace PromptProxy.Tests;

public class PromptAnalyzerTests
{
    private readonly PromptAnalyzer _analyzer = new();

    #region Should Skip Optimization

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ShouldOptimize_EmptyOrWhitespace_ReturnsFalse(string? prompt)
    {
        Assert.False(_analyzer.ShouldOptimize(prompt!));
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("no")]
    [InlineData("continue")]
    [InlineData("looks good")]
    [InlineData("lgtm")]
    [InlineData("ok")]
    [InlineData("y")]
    [InlineData("Yes")]
    [InlineData("CONTINUE")]
    public void ShouldOptimize_ShortPassthroughPhrase_ReturnsFalse(string prompt)
    {
        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    [Theory]
    [InlineData("In src/auth/login.ts, change the timeout from 5000 to 10000")]
    [InlineData("Update the function in controllers/UserController.cs to return 404 instead of 500")]
    [InlineData("Look at the error in /var/log/app.log and tell me what happened")]
    public void ShouldOptimize_ContainsFilePath_ReturnsFalse(string prompt)
    {
        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    [Theory]
    [InlineData("Fix the bug on line 42 of the auth module")]
    [InlineData("The error is at L127, please check it")]
    [InlineData("Look at lines 10-20 in the config")]
    public void ShouldOptimize_ContainsLineNumbers_ReturnsFalse(string prompt)
    {
        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    [Fact]
    public void ShouldOptimize_ContainsCodeBlock_ReturnsFalse()
    {
        const string prompt = """
            Fix this function:
            ```
            function add(a, b) { return a - b; }
            ```
            It should add, not subtract
            """;

        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    [Fact]
    public void ShouldOptimize_ContainsNumberedSteps_ReturnsFalse()
    {
        string prompt = """
            Please do the following:
            1. Add a new endpoint for user preferences
            2. Create the migration for the preferences table
            3. Write tests for the new endpoint
            """;

        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    [Fact]
    public void ShouldOptimize_ContainsBulletPoints_ReturnsFalse()
    {
        string prompt = """
            I need you to:
            - Add error handling to the payment service
            - Log all failed transactions
            - Send an alert email on failure
            """;

        Assert.False(_analyzer.ShouldOptimize(prompt));
    }

    #endregion

    #region Should Optimize

    [Theory]
    [InlineData("fix the auth bug")]
    [InlineData("add error handling")]
    [InlineData("create a new endpoint")]
    [InlineData("cheapest model to use")]
    [InlineData("good example of AI prompt")]
    [InlineData("my tests are failing")]
    [InlineData("it keeps crashing")]
    [InlineData("what does this return")]
    [InlineData("show me the tests")]
    [InlineData("list all endpoints")]
    [InlineData("this is a very vague unclear prompt")]
    [InlineData("the requirements are underspecified")]
    [InlineData("how to select the best model")]
    public void ShouldOptimize_VagueOrShortPrompt_ReturnsTrue(string prompt)
    {
        Assert.True(_analyzer.ShouldOptimize(prompt));
    }

    [Theory]
    [InlineData("gpt-4.1-nano")]
    [InlineData("how to select Cheapest OpenAI API text model right now is gpt-4.1-nano")]
    [InlineData("in codex how to set it I use /model and it does not appear")]
    public void ShouldOptimize_VersionNumbersOrModelNames_NotMistakenForFilePaths(string prompt)
    {
        Assert.True(_analyzer.ShouldOptimize(prompt));
    }

    [Fact]
    public void ShouldOptimize_LongVaguePrompt_ReturnsTrue()
    {
        string prompt = "I have this problem where the application keeps crashing when users try to do something " +
                        "with their account and I think it might be related to the way we handle the sessions " +
                        "but I'm not sure exactly where the issue is can you take a look and fix it";

        Assert.True(_analyzer.ShouldOptimize(prompt));
    }

    #endregion
}
