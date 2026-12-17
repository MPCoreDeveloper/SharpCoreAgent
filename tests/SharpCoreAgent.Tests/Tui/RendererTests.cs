using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// A whole frame, asserted as text: the header names the session, the composer holds its row, the status bar
/// carries the numbers, and a frame that changed nothing paints nothing.
/// </summary>
public sealed class RendererTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");

    [Fact]
    public void AFrameDrawsEveryRegion()
    {
        var screen = new Screen(80, 24, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([]));

        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("App", screen.SnapshotText()[0], StringComparison.Ordinal);
        Assert.Contains("demo:demo-scripted", text, StringComparison.Ordinal);
        Assert.Contains("Ask, /command or @file", text, StringComparison.Ordinal);
        Assert.Contains("Ctrl+K", screen.SnapshotText()[^1], StringComparison.Ordinal);
        Assert.Contains("1,234", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrameThatChangedNothingPaintsNothing()
    {
        var screen = new Screen(80, 24, Theme.Text, Theme.Background);
        var renderer = new Renderer();
        var request = Request([]);

        renderer.Render(screen, request);
        Assert.NotEqual(string.Empty, screen.Frame());

        renderer.Render(screen, request);
        Assert.Equal(string.Empty, screen.Frame());
    }

    [Fact]
    public void AConversationShowsTheToolAndTheSummary()
    {
        var screen = new Screen(80, 24, Theme.Text, Theme.Background);
        var items = new TranscriptItem[]
        {
            new UserMessageItem { Text = "fix the failing test" },
            new AssistantTextItem { Text = "I will read the test first." },
            new ToolCallItem
            {
                CallId = "call-1",
                ToolName = "read_file",
                ArgumentsJson = "{\"path\":\"CartTests.cs\"}",
                Status = ToolStatus.Ok,
                Summary = "1.2 KB",
                Duration = TimeSpan.FromMilliseconds(12),
            },
            new SummaryItem
            {
                Report = new AgentReport
                {
                    Outcome = AgentOutcome.Completed,
                    ModelId = "demo:demo-scripted",
                    Iterations = 2,
                },
            },
        };

        new Renderer().Render(screen, Request(items) with { Version = 2 });

        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("read_file", text, StringComparison.Ordinal);
        Assert.Contains("ok", text, StringComparison.Ordinal);
        Assert.Contains("completed", text, StringComparison.Ordinal);
        Assert.Contains("fix the failing test", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAsciiTerminalGetsAsciiGlyphsAndRules()
    {
        var screen = new Screen(40, 12, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([]) with { Glyphs = Glyphs.Ascii });

        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("> ", text, StringComparison.Ordinal);
        Assert.Contains("-", text, StringComparison.Ordinal);
        Assert.DoesNotContain("❯", text, StringComparison.Ordinal);
        Assert.DoesNotContain("─", text, StringComparison.Ordinal);
    }

    [Fact]
    public void APlanSessionMarksPlanAsTheActiveRadio()
    {
        var screen = new Screen(80, 24, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([]) with { Status = Status(AgentMode.Plan) });

        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("● Plan", text, StringComparison.Ordinal);
        Assert.Contains("○ Act", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ANarrowWindowStillDrawsWithoutThrowing()
    {
        var screen = new Screen(30, 8, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([new AssistantTextItem { Text = "a narrow window" }]));

        Assert.Contains("narrow", string.Join('\n', screen.SnapshotText()), StringComparison.Ordinal);
    }

    [Fact]
    public void ScrollingShowsOlderLinesWhenTheTailIsNotFollowed()
    {
        var items = Enumerable.Range(0, 40)
            .Select(index => (TranscriptItem)new AssistantTextItem { Text = $"line {index}" })
            .ToArray();

        var tail = new Screen(40, 12, Theme.Text, Theme.Background);
        new Renderer().Render(tail, Request(items) with { FollowTail = true });

        var top = new Screen(40, 12, Theme.Text, Theme.Background);
        new Renderer().Render(top, Request(items) with { FollowTail = false, ScrollOffset = 0 });

        Assert.Contains("line 0", string.Join('\n', top.SnapshotText()), StringComparison.Ordinal);
        Assert.DoesNotContain("line 0\n", string.Join('\n', tail.SnapshotText()), StringComparison.Ordinal);
    }

    private static SessionStatus Status(AgentMode mode = AgentMode.Act) => new()
    {
        Workspace = "D:\\repos\\App",
        ModelId = "demo:demo-scripted",
        Mode = mode,
        Approval = ApprovalMode.Ask,
        Branch = "main",
        TokensSpent = 1234,
        TokenCeiling = 100_000,
    };

    private static RenderRequest Request(IReadOnlyList<TranscriptItem> items) => new()
    {
        Theme = Theme,
        Glyphs = Glyphs.Unicode,
        Status = Status(),
        Items = items,
        Version = 1,
    };
}
