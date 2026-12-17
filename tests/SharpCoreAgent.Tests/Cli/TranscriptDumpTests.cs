using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// T003's developer switch: the folded items as JSON lines. The shape is asserted field by field, because a
/// reader that consumes the dump relies on exactly these names.
/// </summary>
public sealed class TranscriptDumpTests
{
    [Fact]
    public void AUserMessageKeepsItsTextAndItsImages()
    {
        var line = TranscriptDump.Line(new UserMessageItem { Text = "look at this", ImageNames = ["shot.png"] });

        Assert.Equal(
            """{"type":"user_message","text":"look at this","images":["shot.png"]}""",
            line);
    }

    [Fact]
    public void AMessageWithoutImagesHasNoImagesField()
    {
        var line = TranscriptDump.Line(new AssistantTextItem { Text = "done" });

        Assert.Equal("""{"type":"assistant_text","text":"done"}""", line);
    }

    [Fact]
    public void AToolCallCarriesItsStatusSummaryAndDuration()
    {
        var line = TranscriptDump.Line(new ToolCallItem
        {
            CallId = "c1",
            ToolName = "read_file",
            ArgumentsJson = """{"path":"a.txt"}""",
            Output = "ok",
            Status = ToolStatus.Ok,
            Summary = "1 line",
            Duration = TimeSpan.FromMilliseconds(7),
        });

        Assert.Contains("\"type\":\"tool_call\"", line, StringComparison.Ordinal);
        Assert.Contains("\"tool\":\"read_file\"", line, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Ok\"", line, StringComparison.Ordinal);
        Assert.Contains("\"ms\":7", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AnApprovalSaysWhetherItIsStillPending()
    {
        var line = TranscriptDump.Line(new ApprovalItem
        {
            Id = "a1",
            ToolName = "write_file",
            Summary = "writes a.txt",
            ArgumentsJson = "{}",
        });

        Assert.Contains("\"outcome\":\"pending\"", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ASummaryCarriesTheReportRatherThanProse()
    {
        var line = TranscriptDump.Line(new SummaryItem
        {
            Report = new AgentReport
            {
                Outcome = AgentOutcome.Completed,
                ModelId = "demo:demo-scripted",
                Iterations = 2,
            },
        });

        Assert.Equal(
            """{"type":"summary","outcome":"Completed","model":"demo:demo-scripted","iterations":2}""",
            line);
    }

    [Fact]
    public void AnUnknownItemTypeIsStillNamedRatherThanHidden()
    {
        var line = TranscriptDump.Line(new NoticeItem { Kind = NoticeKind.Info, Text = "note" });

        Assert.Contains("\"type\":\"notice\"", line, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"Info\"", line, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteEmitsOneLinePerItem()
    {
        using var output = new StringWriter();

        TranscriptDump.Write(
            [
                new UserMessageItem { Text = "one" },
                new ErrorItem { Text = "two" },
            ],
            output);

        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("{\"type\":\"user_message\"", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("{\"type\":\"error\"", lines[1], StringComparison.Ordinal);
    }
}
