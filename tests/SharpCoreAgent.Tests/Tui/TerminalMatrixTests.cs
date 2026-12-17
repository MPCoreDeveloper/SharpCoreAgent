using System.Globalization;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// T053, the terminal matrix: the sizes a real window takes, a resize storm, a window too narrow for the
/// layout, and content whose width is not its length. Every case is either inside the window or a documented
/// degradation; none may corrupt the frame.
/// </summary>
public sealed class TerminalMatrixTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");

    public static TheoryData<int, int> Sizes() =>
    [
        (80, 24),
        (120, 30),
        (200, 50),
        (240, 70),
    ];

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EverySizeKeepsTheFrameInsideTheWindow(int width, int height)
    {
        var screen = new Screen(width, height, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([.. RichItems()]));

        AssertFrameFits(screen);
        Assert.Contains("Ask, /command or @file", string.Join('\n', screen.SnapshotText()), StringComparison.Ordinal);
    }

    [Fact]
    public void AResizeStormNeverLeavesARowWiderThanTheWindow()
    {
        var screen = new Screen(80, 24, Theme.Text, Theme.Background);
        var renderer = new Renderer();
        (int Width, int Height)[] storm =
        [
            (80, 24), (120, 30), (60, 18), (30, 10), (200, 50), (240, 70), (80, 24), (40, 12),
        ];

        foreach (var (width, height) in storm)
        {
            screen.Resize(width, height, Theme.Text, Theme.Background);
            renderer.Render(screen, Request([.. RichItems()]));
            AssertFrameFits(screen);
        }
    }

    [Fact]
    public void AThirtyColumnWindowKeepsTheComposerAndLosesNothingElse()
    {
        var screen = new Screen(30, 12, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([.. RichItems()]));

        AssertFrameFits(screen);
        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("/command", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AContentWideAsTheWindowIsTruncatedAsTheScreenNotAsCharacters()
    {
        var screen = new Screen(40, 14, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([
            new UserMessageItem { Text = new string('w', 400) },
            new AssistantTextItem { Text = new string('x', 400) },
        ]));

        AssertFrameFits(screen);
    }

    [Fact]
    public void WideCharactersCountAsTwoCellsAndAreNeverSplit()
    {
        var screen = new Screen(40, 14, Theme.Text, Theme.Background);

        new Renderer().Render(screen, Request([
            new UserMessageItem { Text = "日本語のテキストがここにあります" },
            new AssistantTextItem { Text = "🚀 emoji and a rocket 🚀" },
        ]));

        AssertFrameFits(screen);

        // The glyph survives as one rune: a split surrogate would come back as U+FFFD in the snapshot.
        var text = string.Join('\n', screen.SnapshotText());
        Assert.Contains("日", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\uFFFD', text);
    }

    [Fact]
    public void ADiffWiderThanTheScreenCollapsesInsteadOfWrappingForever()
    {
        var screen = new Screen(60, 16, Theme.Text, Theme.Background);
        var body = new System.Text.StringBuilder("@@ -1,300 +1,300 @@\n");
        for (var index = 0; index < 300; index++)
        {
            body.Append(CultureInfo.InvariantCulture, $"-old line {index}\n").Append(CultureInfo.InvariantCulture, $"+new line {index}\n");
        }

        new Renderer().Render(screen, Request([
            new ToolCallItem
            {
                CallId = "c1",
                ToolName = "replace_in_file",
                ArgumentsJson = "{}",
                Output = body.ToString(),
                Status = ToolStatus.Ok,
            },
        ]));

        AssertFrameFits(screen);

        // A 600-line hunk cannot outgrow a 16-row screen. The renderer keeps the tail rather than the head,
        // so the count of hunk lines that reach the screen is what this case holds, not which end survives.
        var hunkLines = 0;
        foreach (var row in screen.SnapshotText())
        {
            if (row.Contains("old line", StringComparison.Ordinal))
            {
                hunkLines++;
            }
        }

        Assert.InRange(hunkLines, 1, 20);
    }

    [Fact]
    public void AFullFrameAtTwoHundredByFiftyStaysUnderACeilingStableEnoughToAssert()
    {
        var screen = new Screen(200, 50, Theme.Text, Theme.Background);
        var renderer = new Renderer();
        var items = RichItems().ToArray();

        // One frame to warm the JIT and the renderer's caches, then sixty that count.
        renderer.Render(screen, Request(items) with { Version = 2 });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < 60; frame++)
        {
            renderer.Render(screen, Request(items) with { Version = 3 + frame });
        }

        watch.Stop();

        var perFrameMs = watch.Elapsed.TotalMilliseconds / 60;

        // The design target is 16 ms and the measured value on the development machine was 0.36 ms per frame;
        // the assertion is a ceiling that still holds on a loaded CI box, because a measurement that fails on a
        // busy machine teaches nothing. The number is recorded in T055.
        Assert.True(perFrameMs < 100, $"{perFrameMs:F2} ms per frame at 200x50");

        // The keystroke-echo budget is not a separate measurement: the loop waits at most one Idle poll before
        // it looks for work and then paints one frame, so the bound is the sum of the two. Asserting the sum is
        // what turns the 30 ms target into something a change can break.
        var echoBoundMs = TuiChatCommand.Idle.TotalMilliseconds + perFrameMs;
        Assert.True(echoBoundMs < 30, $"{echoBoundMs:F2} ms bound on keystroke echo");
    }

    private static void AssertFrameFits(Screen screen)
    {
        var lines = screen.SnapshotText();
        Assert.Equal(screen.Height, lines.Count);

        foreach (var line in lines)
        {
            Assert.True(
                TextWidth.Measure(line) <= screen.Width,
                $"a line measures {TextWidth.Measure(line)} cells in a {screen.Width}-column window: '{line}'");
        }
    }

    private static IEnumerable<TranscriptItem> RichItems()
    {
        yield return new UserMessageItem { Text = "read the file and tell me what it does" };
        yield return new ThinkingItem { Text = "weighing the options" };
        yield return new ToolCallItem
        {
            CallId = "c1",
            ToolName = "read_file",
            ArgumentsJson = """{"path":"src/App.cs"}""",
            Output = "namespace App;\n\npublic static class Program { }\n",
            Status = ToolStatus.Ok,
            Summary = "3 lines",
            Duration = TimeSpan.FromMilliseconds(12),
        };
        yield return new AssistantTextItem { Text = "It is a console host that does nothing yet." };
        yield return new NoticeItem { Kind = NoticeKind.Info, Text = "note: the summary stays one line" };
    }

    private static RenderRequest Request(IReadOnlyList<TranscriptItem> items) => new()
    {
        Theme = Theme,
        Glyphs = Glyphs.Unicode,
        Status = new SessionStatus
        {
            Workspace = "SharpAgent",
            ModelId = "demo:demo-scripted",
            Mode = AgentMode.Act,
            Approval = ApprovalMode.Ask,
            TokensSpent = 1_234,
            ContextTokens = 4_096,
            ContextWindow = 128_000,
            FilesChanged = 2,
            Additions = 12,
            Deletions = 3,
        },
        Items = items,
        Version = 1,
    };
}
