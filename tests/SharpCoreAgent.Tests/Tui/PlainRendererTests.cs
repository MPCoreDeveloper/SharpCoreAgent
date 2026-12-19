using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The plain surface's vocabulary: one item, one line, no colour, no width. The cases hold the two rules that
/// make it usable in a pipe — nothing is emitted twice, and nothing secretly contains a newline.
/// </summary>
public sealed class PlainRendererTests
{
    [Fact]
    public void AUserMessageIsOneLabelledLine()
    {
        Assert.Equal("user: read the file", PlainRenderer.Line(new UserMessageItem { Text = "read the file" }));
    }

    [Fact]
    public void AMultiLineAnswerCollapsesToOneLine()
    {
        var line = PlainRenderer.Line(new AssistantTextItem { Text = "first\r\nsecond\n\nthird" });

        Assert.Equal("assistant: first second third", line);
        Assert.DoesNotContain('\n', line!);
    }

    [Fact]
    public void ARunningToolPrintsNothingUntilItSettles()
    {
        var running = new ToolCallItem
        {
            CallId = "c1",
            ToolName = "read_file",
            ArgumentsJson = "{}",
            Status = ToolStatus.Running,
        };

        Assert.Null(PlainRenderer.Line(running));
        Assert.Equal(
            "tool: read_file · ok · 1 line · 12 ms",
            PlainRenderer.Line(running with { Status = ToolStatus.Ok, Summary = "1 line", Duration = TimeSpan.FromMilliseconds(12) }));
    }

    [Fact]
    public void AFailedToolSaysFailedRatherThanOk()
    {
        Assert.Equal(
            "tool: read_file · failed",
            PlainRenderer.Line(new ToolCallItem
            {
                CallId = "c1",
                ToolName = "read_file",
                ArgumentsJson = "{}",
                Status = ToolStatus.Failed,
            }));
    }

    [Fact]
    public void APendingApprovalSaysPendingAndAnAnsweredOneSaysWhatWasChosen()
    {
        var approval = new ApprovalItem
        {
            Id = "a1",
            ToolName = "write_file",
            Summary = "writes a.txt",
            ArgumentsJson = "{}",
        };

        Assert.Equal("approval: write_file · writes a.txt · pending", PlainRenderer.Line(approval));
        Assert.Equal(
            "approval: write_file · writes a.txt · approved",
            PlainRenderer.Line(approval with { Outcome = ApprovalOutcome.Approved }));
    }

    [Fact]
    public void ASummaryCarriesTheOutcomeTheIterationsAndTheTokens()
    {
        var summary = new SummaryItem
        {
            Report = new AgentReport
            {
                Outcome = AgentOutcome.Completed,
                ModelId = "demo:demo-scripted",
                Iterations = 2,
                Usage = new TokenUsage(2_778, 24),
            },
        };

        Assert.Equal("turn: completed · 2 iteration(s) · 2778 in / 24 out", PlainRenderer.Line(summary));
    }

    [Fact]
    public void ANoticeAndAnErrorAreLabelledDifferently()
    {
        Assert.Equal("note: compacted", PlainRenderer.Line(new NoticeItem { Kind = NoticeKind.Info, Text = "compacted" }));
        Assert.Equal("error: no key", PlainRenderer.Line(new ErrorItem { Text = "no key" }));
    }

    [Fact]
    public void RenderSkipsTheUnsettledItemsAndKeepsTheOrder()
    {
        var lines = PlainRenderer.Render(
        [
            new UserMessageItem { Text = "hi" },
            new ToolCallItem { CallId = "c1", ToolName = "read_file", ArgumentsJson = "{}", Status = ToolStatus.Running },
            new AssistantTextItem { Text = "there" },
        ]);

        Assert.Equal(["user: hi", "assistant: there"], lines);
    }

    [Fact]
    public void NoLineEverCarriesAnEscapeByte()
    {
        var lines = PlainRenderer.Render(
        [
            new UserMessageItem { Text = "hi" },
            new ThinkingItem { Text = "hmm" },
            new AssistantTextItem { Text = "there" },
            new ToolCallItem { CallId = "c1", ToolName = "read_file", ArgumentsJson = "{}", Status = ToolStatus.Ok },
            new SummaryItem { Report = new AgentReport { Outcome = AgentOutcome.Completed, ModelId = "demo:demo-scripted" } },
        ]);

        Assert.All(lines, line => Assert.DoesNotContain('\u001b', line));
    }
}
