using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The markdown subset is intentionally small: the constructs an answer actually uses render, and anything else
/// renders as its own text instead of disappearing.
/// </summary>
public sealed class MarkdownTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");
    private static readonly BlockContext Context = new(40, Theme, Glyphs.Unicode);

    [Fact]
    public void TheParserRecognisesTheBlocksAnAnswerUses()
    {
        var blocks = MarkdownParser.Parse(
            """
            # Title

            - one
            - two

            ```cs
            var x = 1;
            ```

            | a | b |
            |---|---|
            | 1 | 2 |

            > quoted

            ---
            """);

        Assert.Equal(
            [
                MarkdownBlockKind.Heading,
                MarkdownBlockKind.ListItem,
                MarkdownBlockKind.ListItem,
                MarkdownBlockKind.Code,
                MarkdownBlockKind.Table,
                MarkdownBlockKind.Quote,
                MarkdownBlockKind.Rule,
            ],
            blocks.Select(block => block.Kind));

        Assert.Equal("Title", blocks[0].Text);
        Assert.Equal("cs", blocks[3].Language);
        Assert.Equal(2, blocks[4].Rows!.Count);
    }

    [Fact]
    public void AnUnrecognisedConstructRendersAsItsOwnText()
    {
        var blocks = MarkdownParser.Parse("::: note\nsomething");

        Assert.Equal(MarkdownBlockKind.Paragraph, blocks[0].Kind);
        Assert.Contains("::: note", blocks[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ARenderedAnswerKeepsItsInlineStyles()
    {
        var lines = new MarkdownRenderer().Render(
            "**bold** and `code` and a [link](https://example.com)",
            Context);

        var spans = lines.SelectMany(line => line.Spans).ToArray();
        Assert.Contains(spans, span => span.Text == "bold" && span.Style.HasFlag(CellStyle.Bold));
        Assert.Contains(spans, span => span.Text == "code" && span.Background == Theme.Raised);
        Assert.Contains(spans, span => span.Text == "link" && span.Style.HasFlag(CellStyle.Underline));
        Assert.Contains("https://example.com", string.Join(string.Empty, spans.Select(span => span.Text)), StringComparison.Ordinal);
    }

    [Fact]
    public void AHeadingKeepsItsHashesAndIsBold()
    {
        var lines = new MarkdownRenderer().Render("## Plan", Context);

        Assert.StartsWith("## ", lines[0].Text, StringComparison.Ordinal);
        Assert.Contains(lines[0].Spans, span => span.Style.HasFlag(CellStyle.Bold));
    }

    [Fact]
    public void ACodeBlockIsHighlightedOnTheRaisedSurface()
    {
        var lines = new MarkdownRenderer().Render("```cs\nvar x = \"hi\";\n```", Context);

        var code = lines.First(line => line.Text.Contains("var x", StringComparison.Ordinal));
        Assert.All(code.Spans, span => Assert.Equal(Theme.Raised, span.Background));
        Assert.Contains(code.Spans, span => span.Foreground == Theme.Syntax.Keyword);
        Assert.Contains(code.Spans, span => span.Foreground == Theme.Syntax.StringLiteral);
    }

    [Fact]
    public void ATableFitsTheWidthAndUnderlinesItsHeader()
    {
        var lines = new MarkdownRenderer().Render("| name | value |\n|---|---|\n| a very long cell | 1 |", Context);

        Assert.All(lines, line => Assert.True(line.Width <= Context.Width, $"line '{line.Text}' is {line.Width} cells"));
        Assert.Contains(lines, line => line.Text.StartsWith('─') && line.Text.Contains('─', StringComparison.Ordinal));
    }

    [Fact]
    public void AListItemCarriesABulletAndAContinuationIndent()
    {
        var lines = new MarkdownRenderer().Render(
            "- a list item long enough to wrap onto a second line in a narrow region",
            Context);

        Assert.StartsWith("• ", lines[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("  ", lines[1].Text, StringComparison.Ordinal);
    }
}
