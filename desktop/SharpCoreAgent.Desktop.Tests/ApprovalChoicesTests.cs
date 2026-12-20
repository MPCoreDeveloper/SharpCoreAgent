using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The four answers the window offers, and the words it posts.
/// </summary>
/// <remarks>
/// The words are half of a contract whose other half is <c>WebApprover.Parse</c>: the tool's suite proves that
/// <c>approve</c>, <c>tool</c>, <c>session</c> and <c>deny</c> become the four different outcomes, and this pins that
/// these are the words this window sends. Both ends have drifted before — the session records twice — and a word
/// that drifts here silently turns "Run once" into "always", which is a decision nobody made.
/// </remarks>
public sealed class ApprovalChoicesTests
{
    [Fact]
    public void TheWordsAreTheFourTheAgentParses() =>
        Assert.Equal(["approve", "tool", "session", "deny"], ApprovalChoices.All.Select(choice => choice.Word));

    [Fact]
    public void EveryButtonSaysSomethingDifferent() =>
        Assert.Equal(
            ApprovalChoices.All.Count,
            ApprovalChoices.All.Select(choice => choice.Label).Distinct(StringComparer.Ordinal).Count());

    [Fact]
    public void NoWordIsUsedTwice()
    {
        // Two buttons carrying one word is two buttons that do the same thing while claiming otherwise, which is
        // exactly how "Run once" would end up meaning "always".
        Assert.Equal(
            ApprovalChoices.All.Count,
            ApprovalChoices.All.Select(choice => choice.Word).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void RefusalIsLastAndNotTheDefault()
    {
        // Order is a promise: the first button is the one a hurried hand finds, and it must not be the one that
        // writes the most.
        Assert.Equal("approve", ApprovalChoices.All[0].Word);
        Assert.Equal("deny", ApprovalChoices.All[^1].Word);
    }
}