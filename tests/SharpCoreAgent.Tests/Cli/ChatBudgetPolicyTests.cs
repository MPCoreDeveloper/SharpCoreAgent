using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The budget rules the console loop used to keep inside itself: which spend ends a request, when to warn, and
/// what an answer means.
/// </summary>
public sealed class ChatBudgetPolicyTests
{
    [Theory]
    [InlineData(AgentOutcome.BudgetExhausted, "the session token budget is spent", true)]
    [InlineData(AgentOutcome.BudgetExhausted, "iteration budget", false)]
    [InlineData(AgentOutcome.BudgetExhausted, null, false)]
    [InlineData(AgentOutcome.Completed, "the session token budget is spent", false)]
    public void OnlyASpentTokenBudgetCanBeRescuedWithMoreTokens(
        AgentOutcome outcome,
        string? detail,
        bool expected)
    {
        var report = new AgentReport { Outcome = outcome, ModelId = "deepseek:deepseek-chat", Detail = detail };

        Assert.Equal(expected, ChatBudgetPolicy.IsSessionBudgetSpent(report));
    }

    [Fact]
    public void ASpentReportIsRequired()
    {
        Assert.Throws<ArgumentNullException>(() => ChatBudgetPolicy.IsSessionBudgetSpent(null!));
    }

    [Theory]
    [InlineData(800, 1_000L, null, false, false, true)]
    [InlineData(700, 1_000L, null, false, false, false)]
    [InlineData(990, 1_000L, null, true, false, false)]
    [InlineData(990, 1_000L, null, false, true, false)]
    [InlineData(990, long.MaxValue, null, false, false, false)]
    [InlineData(990, null, 1_000L, false, false, true)]
    [InlineData(0, 0L, null, false, false, false)]
    public void TheWarningFiresOnceAtFourFifths(
        long spent,
        long? ceiling,
        long? defaultCeiling,
        bool alreadyWarned,
        bool quiet,
        bool expected)
    {
        Assert.Equal(
            expected,
            ChatBudgetPolicy.ShouldWarn(spent, ceiling, defaultCeiling ?? 0, alreadyWarned, quiet));
    }

    [Fact]
    public void TheWarningNamesThePercentageBeforeTheCeilingAndTheShortfallAfterIt()
    {
        var before = ChatBudgetPolicy.Warn(900, 1_000, 500);
        Assert.Contains("90%", before, StringComparison.Ordinal);
        Assert.Contains("'/budget +500' raises it", before, StringComparison.Ordinal);

        var after = ChatBudgetPolicy.Warn(1_200, 1_000, 500);
        Assert.Contains("is spent", after, StringComparison.Ordinal);
        Assert.Contains("needs '/budget +500'", after, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("y", true)]
    [InlineData("Y", true)]
    [InlineData(" yes ", true)]
    [InlineData("n", false)]
    [InlineData("no", false)]
    [InlineData("later", false)]
    [InlineData(null, false)]
    public void EnterAndYesContinueAndAnythingElsePauses(string? answer, bool expected) =>
        Assert.Equal(expected, ChatBudgetPolicy.IsYes(answer));
}
