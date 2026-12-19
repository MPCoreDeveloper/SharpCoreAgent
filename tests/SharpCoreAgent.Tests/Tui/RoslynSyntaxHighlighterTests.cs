using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Languages.CSharp;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// T031a: Roslyn behind the same contract, the regex scanner as the fallback, and a registration decision that
/// can say no. The cases hold both halves — the colours Roslyn produces, and that a lexer which cannot answer
/// costs one degraded line rather than a failed frame.
/// </summary>
public sealed class RoslynSyntaxHighlighterTests
{
    private static readonly Theme Theme = ThemeCatalog.Resolve("dark");

    [Fact]
    public void CSharpIsColouredByTheLexer()
    {
        var highlighter = new RoslynSyntaxHighlighter();

        var spans = highlighter.Highlight("""var name = "hi";""", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);

        Assert.Contains(spans, span => span.Text == "var" && span.Foreground == Theme.Syntax.Keyword);
        Assert.Contains(spans, span => span.Text == "\"hi\"" && span.Foreground == Theme.Syntax.StringLiteral);
        Assert.Contains(spans, span => span.Text == ";" && span.Foreground == Theme.Syntax.Punctuation);
    }

    [Fact]
    public void TheLineIsRenderedWholeEvenWhenTheClassifierSkipsAGap()
    {
        var highlighter = new RoslynSyntaxHighlighter(
            classify: line => [new ClassifiedSpan(line.Length - 1, 1, RoslynTokenKind.Keyword)]);

        var spans = highlighter.Highlight("abc", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);

        Assert.Equal("abc", string.Concat(spans.Select(span => span.Text)));
        Assert.Equal(Theme.Syntax.Keyword, spans[^1].Foreground);
    }

    [Fact]
    public void ALanguageThatIsNotCSharpGoesStraightToTheScanner()
    {
        var regex = new RegexSyntaxHighlighter();
        var highlighter = new RoslynSyntaxHighlighter(regex, _ => throw new InvalidOperationException("must not be asked"));

        var spans = highlighter.Highlight("""{"a":1}""", SyntaxLanguage.Json, Theme.Syntax, Theme.Text);

        Assert.Equal(regex.Highlight("""{"a":1}""", SyntaxLanguage.Json, Theme.Syntax, Theme.Text), spans);
        Assert.False(highlighter.Degraded);
    }

    [Fact]
    public void AClassifierThatCannotAnswerDegradesOnceAndThenStaysThere()
    {
        var calls = 0;
        var highlighter = new RoslynSyntaxHighlighter(classify: _ =>
        {
            calls++;
            return null;
        });

        var first = highlighter.Highlight("var x = 1;", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);
        var second = highlighter.Highlight("var y = 2;", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);

        Assert.True(highlighter.Degraded);
        Assert.Equal(1, calls);
        Assert.NotEmpty(first);
        Assert.NotEmpty(second);
    }

    [Fact]
    public void AClassifierThatThrowsIsTheSameAsOneThatCannotAnswer()
    {
        var highlighter = new RoslynSyntaxHighlighter(
            classify: _ => throw new InvalidOperationException("the lexer is not here"));

        var spans = highlighter.Highlight("var x = 1;", SyntaxLanguage.CSharp, Theme.Syntax, Theme.Text);

        Assert.True(highlighter.Degraded);
        Assert.Equal("var x = 1;", string.Concat(spans.Select(span => span.Text)));
    }

    [Fact]
    public void TheRegressionIsTheDefaultWhenTheCSharpAdapterIsNotPresent()
    {
        Assert.IsType<RegexSyntaxHighlighter>(SyntaxHighlighters.Choose(csharpAdapterPresent: false));
    }

    [Fact]
    public void RoslynIsChosenWhenTheAdapterIsPresentAndTheLexerAnswers()
    {
        Assert.True(RoslynClassifier.IsAvailable);
        Assert.IsType<RoslynSyntaxHighlighter>(SyntaxHighlighters.Choose(csharpAdapterPresent: true));
    }

    [Fact]
    public void TheRendererDefaultsToWhateverTheBuildRegisters()
    {
        // The renderer cannot tell the two apart, which is the property that makes the swap safe.
        var renderer = new MarkdownRenderer();

        var lines = renderer.Render("```cs\nvar x = 1;\n```", new BlockContext(40, Theme, Glyphs.Unicode));

        Assert.NotEmpty(lines);
    }
}
