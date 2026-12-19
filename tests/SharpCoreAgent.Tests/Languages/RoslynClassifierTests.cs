using SharpCoreAgent.Languages.CSharp;
using Xunit;

namespace SharpCoreAgent.Tests.Languages;

/// <summary>
/// The Roslyn lexer's answer, as the palette reads it: what a keyword, a literal, a comment and a call are,
/// with every character of the line accounted for.
/// </summary>
public sealed class RoslynClassifierTests
{
    [Fact]
    public void TheLexerIsReachableInThisBuild()
    {
        Assert.True(RoslynClassifier.IsAvailable);
    }

    [Fact]
    public void ADeclarationIsAKeywordAnIdentifierAStringAndPunctuation()
    {
        const string Line = """var name = "hi";""";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));

        Assert.Equal(RoslynTokenKind.Keyword, KindOf(spans, Line, "var"));
        Assert.Equal(RoslynTokenKind.StringLiteral, KindOf(spans, Line, "\"hi\""));
        Assert.Equal(RoslynTokenKind.Punctuation, KindOf(spans, Line, "="));
        Assert.Equal(RoslynTokenKind.Punctuation, KindOf(spans, Line, ";"));
    }

    [Fact]
    public void ANumericLiteralIsANumberAndAnIdentifierIsNotAColourOfItsOwn()
    {
        const string Line = "count = 42";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));

        Assert.Equal(RoslynTokenKind.Number, KindOf(spans, Line, "42"));
        Assert.Equal(RoslynTokenKind.Other, KindOf(spans, Line, "count"));
    }

    [Fact]
    public void ACommentIsAComment()
    {
        const string Line = "// nothing to see";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));

        Assert.Equal(RoslynTokenKind.Comment, KindOf(spans, Line, "// nothing to see"));
    }

    [Fact]
    public void AnIdentifierBeingCalledIsAFunction()
    {
        const string Line = "Run(1);";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));

        Assert.Equal(RoslynTokenKind.Function, KindOf(spans, Line, "Run"));
    }

    [Fact]
    public void TheSpansCoverEveryCharacterOfTheLine()
    {
        const string Line = """  if (x) { return "a"; } // done""";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));

        Assert.Equal(Line.Length, spans.Sum(span => span.Length));
        Assert.Equal(0, spans[0].Start);
    }

    [Fact]
    public void AnEmptyLineIsClassifiedAsNothing()
    {
        Assert.True(RoslynClassifier.TryClassify(string.Empty, out var spans));
        Assert.Empty(spans);
    }

    [Fact]
    public void TextTheLexerCannotTokeniseIsStillCoveredByTheLine()
    {
        // An unterminated block comment produces no token at all, which is the case the tail branch exists for:
        // the renderer gets the whole line in the body colour rather than nothing.
        const string Line = "/* unterminated";

        Assert.True(RoslynClassifier.TryClassify(Line, out var spans));
        Assert.Equal(Line.Length, spans.Sum(span => span.Length));
    }

    private static RoslynTokenKind KindOf(IReadOnlyList<ClassifiedSpan> spans, string line, string text)
    {
        var start = line.IndexOf(text, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{text}' is not in '{line}'");

        var span = spans.Single(candidate => candidate.Start == start && candidate.Length == text.Length);
        return span.Kind;
    }
}
