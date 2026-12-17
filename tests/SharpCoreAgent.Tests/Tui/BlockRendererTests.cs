using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The registry is the open/closed seam: a new block is a new renderer, a missing one is a test failure, and a
/// duplicate is refused rather than silently winning.
/// </summary>
public sealed class BlockRendererTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");
    private static readonly BlockContext Context = new(60, Theme, Glyphs.Unicode);

    [Fact]
    public void EveryTranscriptItemTypeHasExactlyOneRenderer()
    {
        var itemTypes = typeof(TranscriptItem).Assembly
            .GetTypes()
            .Where(type => type.IsSubclassOf(typeof(TranscriptItem)) && !type.IsAbstract)
            .ToArray();

        Assert.NotEmpty(itemTypes);
        BlockRenderers.Default.Validate(itemTypes);
        Assert.Equal(itemTypes.Length, BlockRenderers.Default.Renderers.Count);
    }

    [Fact]
    public void ADuplicateRendererIsRefusedAtConstruction()
    {
        var error = Assert.Throws<ArgumentException>(() => new BlockRendererRegistry(
            [new UserMessageRenderer(), new UserMessageRenderer()]));

        Assert.Contains("already renders", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARendererForSomethingThatIsNotAnItemIsRefused()
    {
        var error = Assert.Throws<ArgumentException>(
            () => new BlockRendererRegistry([new NotAnItemRenderer()]));

        Assert.Contains("not a transcript item", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingRendererIsNamedWhenTheRegistryIsValidated()
    {
        var registry = new BlockRendererRegistry([new UserMessageRenderer()]);

        var error = Assert.Throws<InvalidOperationException>(() => registry.Validate([typeof(SummaryItem)]));

        Assert.Contains("SummaryItem", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemWithoutARendererBecomesAVisiblePlaceholderRatherThanNothing()
    {
        var registry = new BlockRendererRegistry([new UserMessageRenderer()]);
        var summary = new SummaryItem
        {
            Report = new AgentReport { Outcome = AgentOutcome.Completed, ModelId = "demo:demo-scripted" },
        };

        var lines = registry.Render(summary, Context);

        Assert.Contains("SummaryItem", Assert.Single(lines).Text, StringComparison.Ordinal);
    }

    private sealed class NotAnItemRenderer : IBlockRenderer
    {
        public Type ItemType => typeof(string);

        public IReadOnlyList<StyledLine> Render(TranscriptItem item, BlockContext context) => [];
    }

    [Fact]
    public void AUserPromptStartsWithTheGlyphAndIndentsItsWrappedLines()
    {
        var lines = new UserMessageRenderer().Render(
            new UserMessageItem { Text = "fix the failing test in src/services and report what changed" },
            new BlockContext(30, Theme, Glyphs.Unicode));

        Assert.StartsWith("❯ ", lines[0].Text, StringComparison.Ordinal);
        foreach (var line in lines.Skip(1).TakeWhile(line => line.Width > 0))
        {
            Assert.StartsWith("  ", line.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AToolBlockShowsTheNameTheStatusAndTheMeasuredDuration()
    {
        var item = new ToolCallItem
        {
            CallId = "call-1",
            ToolName = "read_file",
            ArgumentsJson = "{\"path\": \"src/Cart.cs\"}",
            Output = "line 1\nline 2\n",
            Status = ToolStatus.Ok,
            Summary = "1.2 KB",
            Duration = TimeSpan.FromMilliseconds(12),
        };

        var text = string.Join('\n', new ToolCallRenderer().Render(item, Context).Select(line => line.Text));

        Assert.Contains("⏺ read_file", text, StringComparison.Ordinal);
        Assert.Contains("⎿ ok", text, StringComparison.Ordinal);
        Assert.Contains("12 ms", text, StringComparison.Ordinal);
        Assert.Contains("line 1", text, StringComparison.Ordinal);
        Assert.Contains("src/Cart.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedToolWearsTheErrorColourOnItsStatusWord()
    {
        var item = new ToolCallItem
        {
            CallId = "call-1",
            ToolName = "dotnet_verify",
            ArgumentsJson = "{}",
            Status = ToolStatus.Failed,
            Summary = "1 error",
        };

        var line = new ToolCallRenderer().Render(item, Context)[^2];
        var status = Assert.Single(line.Spans, span => span.Text == "error");

        Assert.Equal(Theme.Accents.Error, status.Foreground);
    }

    [Fact]
    public void ASummarySaysWhenTheTurnEndedUnverified()
    {
        var report = new AgentReport
        {
            Outcome = AgentOutcome.Completed,
            ModelId = "demo:demo-scripted",
            Iterations = 3,
            IsUnverified = true,
            Usage = new TokenUsage(120, 40),
        };

        var text = string.Join(
            '\n',
            new SummaryRenderer().Render(new SummaryItem { Report = report }, Context).Select(line => line.Text));

        Assert.Contains("completed", text, StringComparison.Ordinal);
        Assert.Contains("3 iteration(s)", text, StringComparison.Ordinal);
        Assert.Contains("dotnet_verify", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnApprovalListsTheKeysAndTheDecision()
    {
        var item = new ApprovalItem
        {
            Id = "approval-1",
            ToolName = "write_file",
            Summary = "write src/Cart.cs",
            ArgumentsJson = "{}",
            Preview = "@@ -1 +1 @@",
            Outcome = ApprovalOutcome.Denied,
        };

        var text = string.Join('\n', new ApprovalRenderer().Render(item, Context).Select(line => line.Text));

        Assert.Contains("[y] once", text, StringComparison.Ordinal);
        Assert.Contains("[n] no", text, StringComparison.Ordinal);
        Assert.Contains("denied", text, StringComparison.Ordinal);
        Assert.Contains("@@ -1 +1 @@", text, StringComparison.Ordinal);
    }
}

