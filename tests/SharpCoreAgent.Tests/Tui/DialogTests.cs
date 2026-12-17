using System.Text;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Cli.Tui.Dialogs;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// Dialogs are tested by pressing keys: every rule in this phase is about what a keystroke is allowed to mean,
/// not about how a panel looks, and the renderer has its own cases for the pixels.
/// </summary>
public sealed class DialogTests
{
    [Fact]
    public void TheHostTrapsEveryKeyWhileADialogIsOpen()
    {
        var host = new DialogHost();
        var dialog = new StubbornDialog();
        host.Open(dialog);

        Assert.True(host.Handle(Key(TerminalKeyKind.Tab)));
        Assert.True(host.Handle(Character('x')));
        Assert.True(host.IsOpen);
    }

    [Fact]
    public void WithNothingOpenTheHostLeavesTheKeyAlone()
    {
        var host = new DialogHost();

        Assert.False(host.Handle(Character('x')));
        Assert.Null(host.Focused);
    }

    [Fact]
    public void EscapeClosesAndNeverApproves()
    {
        var host = new DialogHost();
        var dialog = new ApprovalDialog(Request(preview: "--- a\n+++ b\n+one"));
        host.Open(dialog);

        host.Handle(Key(TerminalKeyKind.Escape));

        Assert.False(host.IsOpen);
        Assert.Equal(ApprovalOutcome.Denied, dialog.Outcome);
        Assert.Equal(DialogResult.Cancelled, dialog.Result);
    }

    [Fact]
    public void ADialogThatMustBeAnsweredSurvivesEscape()
    {
        var host = new DialogHost();
        var dialog = new StubbornDialog { Required = true };
        host.Open(dialog);

        host.Handle(Key(TerminalKeyKind.Escape));

        Assert.True(host.IsOpen);
        Assert.Equal(DialogResult.None, dialog.Result);
    }

    [Theory]
    [InlineData('y', ApprovalOutcome.Approved)]
    [InlineData('t', ApprovalOutcome.ApprovedForTool)]
    [InlineData('a', ApprovalOutcome.ApprovedForSession)]
    [InlineData('n', ApprovalOutcome.Denied)]
    [InlineData('Y', ApprovalOutcome.Approved)]
    [InlineData('T', ApprovalOutcome.ApprovedForTool)]
    [InlineData('A', ApprovalOutcome.ApprovedForSession)]
    [InlineData('N', ApprovalOutcome.Denied)]
    public void EveryApprovalKeyMeansItsOutcome(char key, ApprovalOutcome expected)
    {
        var dialog = new ApprovalDialog(Request());

        Assert.True(dialog.OnKey(Character(key)));
        Assert.Equal(expected, dialog.Outcome);
        Assert.True(dialog.IsClosed);
    }

    [Fact]
    public void EnterDeniesBecauseAHandLandsOnIt()
    {
        var dialog = new ApprovalDialog(Request());

        dialog.OnKey(Key(TerminalKeyKind.Enter));

        Assert.Equal(ApprovalOutcome.Denied, dialog.Outcome);
    }

    [Fact]
    public void AnUnknownKeyIsNotAnAnswer()
    {
        var dialog = new ApprovalDialog(Request());

        Assert.False(dialog.OnKey(Character('q')));
        Assert.Null(dialog.Outcome);
        Assert.False(dialog.IsClosed);
    }

    [Fact]
    public void TheBodyShowsTheSummaryAndMarksTheDiff()
    {
        var dialog = new ApprovalDialog(Request(preview: "@@ -1 +1 @@\n-old\n+new"));
        var body = dialog.Body(60);

        Assert.Equal("write src/a.cs (12 lines)", body[0].Text);
        Assert.Equal(DialogEmphasis.Strong, body[0].Emphasis);
        Assert.Contains(body, line => line.Text == "+new" && line.Emphasis == DialogEmphasis.Success);
        Assert.Contains(body, line => line.Text == "-old" && line.Emphasis == DialogEmphasis.Error);
        Assert.Contains(body, line => line.Text.StartsWith("@@", StringComparison.Ordinal) && line.Emphasis == DialogEmphasis.Accent);
    }

    [Fact]
    public void ALongPreviewCollapsesInsteadOfPushingTheQuestionAway()
    {
        var preview = string.Join('\n', Enumerable.Range(0, ApprovalDialog.PreviewRows + 5).Select(i => $"+line {i}"));
        var dialog = new ApprovalDialog(Request(preview: preview));

        var body = dialog.Body(60);

        Assert.Contains(body, line => line.Text.Contains("5 more lines", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNoPreviewTheArgumentsAreTheDetail()
    {
        var dialog = new ApprovalDialog(Request());

        var body = dialog.Body(40);

        Assert.Contains(body, line => line.Text.Contains("src/a.cs", StringComparison.Ordinal));
        Assert.Contains(body, line => line.Emphasis == DialogEmphasis.Muted);
    }

    [Fact]
    public async Task ACancelledPromptIsADenial()
    {
        ApprovalDialog? seen = null;
        var approver = new TuiApprover((dialog, cancellationToken) =>
        {
            seen = dialog;
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(ApprovalOutcome.Approved);
        });

        var outcome = await approver.DecideAsync(Request(), new CancellationToken(canceled: true));

        Assert.Equal(ApprovalOutcome.Denied, outcome);
        Assert.NotNull(seen);
        Assert.Equal(ApprovalOutcome.Denied, seen.Outcome);
        Assert.Equal(DialogResult.Cancelled, seen.Result);
    }

    [Fact]
    public async Task TheApproverReturnsTheAnswerTheDialogCollected()
    {
        var approver = new TuiApprover((dialog, _) =>
        {
            dialog.OnKey(Character('a'));
            return ValueTask.FromResult(dialog.Decision);
        });

        Assert.Equal(ApprovalOutcome.ApprovedForSession, await approver.DecideAsync(Request(), CancellationToken.None));
    }

    [Fact]
    public void TheStackClosesEveryEndedDialogAbove()
    {
        var host = new DialogHost();
        var bottom = new StubbornDialog { Required = true };
        var top = new ApprovalDialog(Request());
        host.Open(bottom);
        host.Open(top);

        host.Handle(Key(TerminalKeyKind.Escape));
        Assert.Single(host.Dialogs);
        Assert.Same(bottom, host.Focused);

        bottom.Cancel();
        bottom.Cancel();
        host.Prune();
        Assert.False(host.IsOpen);
    }

    [Fact]
    public void OpeningNothingIsRejected()
    {
        var host = new DialogHost();

        Assert.Throws<ArgumentNullException>(() => host.Open(null!));
    }

    [Fact]
    public void ADialogThatEndedWhileCoveredIsClosedByTheNextPrune()
    {
        var host = new DialogHost();
        var bottom = new ApprovalDialog(Request());
        host.Open(bottom);
        host.Open(new StubbornDialog());

        bottom.Cancel();
        host.Prune();
        Assert.Equal(2, host.Dialogs.Count);

        host.Handle(Key(TerminalKeyKind.Escape));
        Assert.False(host.IsOpen);
    }

    [Fact]
    public void TheDefaultHintsAreEmpty()
    {
        Assert.Empty(new StubbornDialog().Hints);
    }

    private static ToolApprovalRequest Request(string? preview = null) => new(
        "write_file",
        ToolSafety.Destructive,
        "write src/a.cs (12 lines)",
        """{"path":"src/a.cs"}""")
    {
        Preview = preview,
    };

    private static TerminalKey Character(char key) => TerminalKey.FromCharacter(new Rune(key));

    private static TerminalKey Key(TerminalKeyKind kind) => TerminalKey.Press(kind);

    private sealed class StubbornDialog : Dialog
    {
        public bool Required { get; init; }

        public override string Title => "Stubborn";

        public override bool Dismissible => !Required;

        public override IReadOnlyList<DialogLine> Body(int width) => [new DialogLine("nothing to decide")];

        public override bool OnKey(TerminalKey key) => false;
    }
}
