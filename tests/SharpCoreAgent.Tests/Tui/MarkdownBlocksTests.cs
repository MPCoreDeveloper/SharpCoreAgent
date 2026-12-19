using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The markdown blocks a transcript actually contains: a quote, a rule and a fence long enough to be capped.
/// They were reachable but untested, which the coverage gate said out loud when a one-line change to this file
/// made it "changed" and put it under the 90 % bar.
/// </summary>
public sealed class MarkdownBlocksTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");

    [Fact]
    public void AQuoteIsRenderedBehindTheGutterInTheMutedColour()
    {
        var lines = Render("> one two three");

        Assert.Contains(lines, line => line.Spans[0].Text.StartsWith(Glyphs.Unicode.Gutter, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Spans.Any(span => span.Foreground == Theme.Accents.Muted));
    }

    [Fact]
    public void ARuleIsAFullWidthLineInTheMutedColour()
    {
        var lines = Render("---");

        var rule = Assert.Single(lines.Where(line => line.Spans.Count == 1 && line.Spans[0].Text.Length == 40));
        Assert.Equal(Theme.Accents.Muted, rule.Spans[0].Foreground);
    }

    [Fact]
    public void AFenceLongerThanTheCapSaysHowManyLinesItHid()
    {
        var markdown = "```cs\n" + string.Join('\n', Enumerable.Range(0, 205).Select(index => $"var x{index} = {index};")) + "\n```";

        var lines = Render(markdown);

        Assert.Contains(lines, line => line.Spans.Any(span => span.Text.Contains("more line(s)", StringComparison.Ordinal)));
    }

    [Fact]
    public void AFenceIsHighlightedRatherThanPrintedFlat()
    {
        var lines = Render("```cs\nvar x = 1;\n```");

        var code = lines.First(line => line.Spans.Any(span => span.Text.Contains("var", StringComparison.Ordinal)));
        Assert.Contains(code.Spans, span => span.Foreground == Theme.Syntax.Keyword);
    }

    private static IReadOnlyList<StyledLine> Render(string markdown) =>
        new MarkdownRenderer().Render(markdown, new BlockContext(40, Theme, Glyphs.Unicode));
}
