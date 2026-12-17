using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// Cell arithmetic is the foundation the layout stands on: a column that is one cell wrong moves every
/// border on the screen.
/// </summary>
public sealed class TextWidthTests
{
    [Theory]
    [InlineData("abc", 3)]
    [InlineData("", 0)]
    [InlineData("a\tb", 5)]
    [InlineData("\t", 4)]
    public void AsciiAndTabsAreMeasuredInCells(string text, int expected)
    {
        Assert.Equal(expected, TextWidth.Measure(text));
    }

    [Fact]
    public void ACjkIdeographIsTwoCellsAndNotOne()
    {
        Assert.Equal(2, TextWidth.Measure("你"));
        Assert.Equal(4, TextWidth.Measure("你好"));
    }

    [Fact]
    public void ACombiningAccentCostsNothing()
    {
        // 'e' + U+0301 COMBINING ACUTE ACCENT renders as one cell.
        Assert.Equal(1, TextWidth.Measure("e\u0301"));
    }

    [Fact]
    public void AnEmojiOccupiesTwoCells()
    {
        Assert.Equal(2, TextWidth.Measure("😀"));
    }

    [Fact]
    public void ANewlineMeasuresAsNothingSoCallersPassLines()
    {
        Assert.Equal(3, TextWidth.Measure("abc\n"));
    }

    [Fact]
    public void TruncationCountsTheEllipsisInsideTheBudget()
    {
        var truncated = TextWidth.Truncate("abcdefghij", 5);

        Assert.Equal(5, TextWidth.Measure(truncated));
        Assert.EndsWith("…", truncated, StringComparison.Ordinal);
        Assert.StartsWith("abcd", truncated, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineThatFitsIsReturnedUntouched()
    {
        Assert.Equal("abc", TextWidth.Truncate("abc", 3));
    }

    [Fact]
    public void TruncationNeverSplitsACjkCharacter()
    {
        var truncated = TextWidth.Truncate("你好世界", 5);

        Assert.True(TextWidth.Measure(truncated) <= 5);
        Assert.DoesNotContain('\uFFFD', truncated);
    }

    [Fact]
    public void WrappingKeepsWordsWholeWhenTheyFit()
    {
        var lines = TextWidth.Wrap("the quick brown fox", 10);

        Assert.Equal(["the quick", "brown fox"], lines);
    }

    [Fact]
    public void WrappingBreaksAWordThatCannotFit()
    {
        var lines = TextWidth.Wrap("abcdefghij", 4);

        Assert.Equal(["abcd", "efgh", "ij"], lines);
    }

    [Fact]
    public void WrappingKeepsParagraphsApart()
    {
        var lines = TextWidth.Wrap("one\n\ntwo", 10);

        Assert.Equal(["one", string.Empty, "two"], lines);
    }

    [Fact]
    public void WrappingMeasuresWideCharactersRatherThanCountingThem()
    {
        var lines = TextWidth.Wrap("你好世界", 4);

        Assert.Equal(["你好", "世界"], lines);
    }
}
