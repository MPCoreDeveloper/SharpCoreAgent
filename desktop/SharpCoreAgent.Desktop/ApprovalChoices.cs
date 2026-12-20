namespace SharpCoreAgent.Desktop;

/// <summary>One answer to an approval question: the words on the button and the word that travels to the agent.</summary>
/// <param name="Label">What the button says.</param>
/// <param name="Word">What <c>POST /api/approval</c> carries, which <c>WebApprover.Parse</c> maps back to an outcome.</param>
internal sealed record ApprovalChoice(string Label, string Word);

/// <summary>
/// The four answers a question can get.
/// </summary>
/// <remarks>
/// A table rather than four lines in the middle of the window for the reason the session records taught twice over:
/// the words are a contract with <c>WebApprover.Parse</c> on the other side of the wire, and prose in a method body
/// is not something a test can hold. <c>WebApproverTests</c> pins what each word becomes; <c>ApprovalChoicesTests</c>
/// pins that these are the words sent. Neither suite can see the other's half, so together they are the contract.
/// </remarks>
internal static class ApprovalChoices
{
    /// <summary>The answers, in the order they are drawn: approve once, then narrower trusts, then refusal.</summary>
    internal static IReadOnlyList<ApprovalChoice> All { get; } =
    [
        new("Run once", "approve"),
        new("This tool", "tool"),
        new("All tools", "session"),
        new("Deny", "deny"),
    ];
}