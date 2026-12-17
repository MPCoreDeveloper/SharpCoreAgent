using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The highlighter and the diff card are pure text-in, spans-out: they never need a terminal, and a line that
/// comes back differently shaped is a bug the tests can see.
/// </summary>
public sealed class SyntaxAndDiffTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");
    private static readonly BlockContext Context = new(50, Theme, Glyphs.Unicode);
    private static readonly RegexSyntaxHighlighter Highlighter = new();

    [Theory]
    [InlineData("cs", SyntaxLanguage.CSharp)]
    [InlineData("bash", SyntaxLanguage.Shell)]
    [InlineData("json", SyntaxLanguage.Json)]
    [InlineData("xaml", SyntaxLanguage.Xml)]
    [InlineData("diff", SyntaxLanguage.Diff)]
    [InlineData("brainfuck", SyntaxLanguage.None)]
    [InlineData(null, SyntaxLanguage.None)]
    public void AFenceTagMapsToALanguage(string? info, SyntaxLanguage expected)
    {
        Assert.Equal(expected, RegexSyntaxHighlighter.Detect(info));
    }

    [Fact]
    public void EveryLineComesBackWhole()
    {
        var lines = new[]
        {
            "var x = \"hi\"; // note",
            "{\"ok\": true}",
            "dotnet build # run it",
            "<a href=\"x\">text</a>",
            "+added",
        };

        foreach (var line in lines)
        {
            var spans = Highlighter.Highlight(line, RegexSyntaxHighlighter.Detect("cs"), Theme.Syntax, Theme.Text);
            Assert.Equal(line, string.Concat(spans.Select(span => span.Text)));
        }
    }

    [Fact]
    public void CSharpKeywordsStringsAndCommentsGetTheirColours()
    {
        var spans = Highlighter.Highlight("var x = \"hi\"; // note", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);

        Assert.Contains(spans, span => span.Text == "var" && span.Foreground == Theme.Syntax.Keyword);
        Assert.Contains(spans, span => span.Text == "\"hi\"" && span.Foreground == Theme.Syntax.StringLiteral);
        Assert.Contains(spans, span => span.Text == "// note" && span.Foreground == Theme.Syntax.Comment);
    }

    [Fact]
    public void AJsonLiteralAndAShellCommandAreKeywords()
    {
        Assert.Contains(
            Highlighter.Highlight("{\"ok\": true}", SyntaxLanguage.Json, Theme.Syntax, Theme.Text),
            span => span.Text == "true" && span.Foreground == Theme.Syntax.Keyword);

        Assert.Contains(
            Highlighter.Highlight("dotnet build # run", SyntaxLanguage.Shell, Theme.Syntax, Theme.Text),
            span => span.Text == "dotnet" && span.Foreground == Theme.Syntax.Keyword);
    }

    [Fact]
    public void AnXmlTagIsATypeAndItsAttributeIsAString()
    {
        var spans = Highlighter.Highlight("<a href=\"x\">text</a>", SyntaxLanguage.Xml, Theme.Syntax, Theme.Text);

        Assert.Contains(spans, span => span.Text == "a" && span.Foreground == Theme.Syntax.Type);
        Assert.Contains(spans, span => span.Text == "\"x\"" && span.Foreground == Theme.Syntax.StringLiteral);
    }

    [Fact]
    public void ADiffMarksAddedAndRemovedRowsWithTheirOwnSurfaces()
    {
        var lines = DiffRenderer.Render("@@ -1,2 +1,3 @@\n context\n-old\n+new\n+added", Context);

        var added = lines[3];
        Assert.Contains(added.Spans, span => span.Background == Theme.Diff.AddedBackground);
        Assert.Contains(added.Spans, span => span.Text.Contains("new", StringComparison.Ordinal));

        var removed = lines[2];
        Assert.Contains(removed.Spans, span => span.Background == Theme.Diff.RemovedBackground);
    }

    [Fact]
    public void TheLineNumbersFollowTheHunk()
    {
        var lines = DiffRenderer.Render("@@ -10,2 +40,3 @@\n context\n+added\n+more", Context);

        Assert.Contains("+40,3", lines[0].Text, StringComparison.Ordinal);
        Assert.Contains("0040", lines[1].Text, StringComparison.Ordinal);
        Assert.Contains("0041", lines[2].Text, StringComparison.Ordinal);
        Assert.Contains("0042", lines[3].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongDiffCollapsesToItsHeadAndTailWithTheCount()
    {
        var body = string.Join('\n', Enumerable.Range(0, 250).Select(index => $" line {index}"));
        var lines = DiffRenderer.Render("@@ -1,250 +1,250 @@\n" + body, Context);

        Assert.Equal(DiffRenderer.HeadRows + 1 + DiffRenderer.TailRows, lines.Count);
        Assert.Contains("hidden", lines[DiffRenderer.HeadRows].Text, StringComparison.Ordinal);
        Assert.Contains("Ctrl+O", lines[DiffRenderer.HeadRows].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ATextThatIsNotADiffStillRendersEveryLine()
    {
        var lines = DiffRenderer.Render("a plain line\nand another", Context);

        Assert.Equal(2, lines.Count);
        Assert.Contains("plain", lines[0].Text, StringComparison.Ordinal);
    }
}
