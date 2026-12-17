using System.Text;
using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The frame diff is what keeps a 60 fps session from flooding the terminal: a cell that did not change must
/// not be drawn again, and a cell that did must be drawn once.
/// </summary>
public sealed class ScreenTests
{
    private static readonly Rgb Pen = Rgb.FromHex("#e8eaed");

    [Fact]
    public void AnEmptyScreenPresentsNothing()
    {
        var screen = new Screen(4, 2, Pen);

        Assert.Equal(string.Empty, screen.Frame());
    }

    [Fact]
    public void OneCellCostsOneMoveOnePenAndOneGlyph()
    {
        var screen = new Screen(4, 2, Pen);
        screen.Set(0, 0, new Rune('A'), Pen);

        var frame = screen.Frame();

        Assert.Equal("\u001b[1;1H\u001b[0;38;2;232;234;237mA\u001b[0m", frame);
    }

    [Fact]
    public void APresentedFrameIsNotDrawnTwice()
    {
        var screen = new Screen(4, 2, Pen);
        screen.Set(0, 0, new Rune('A'), Pen);
        _ = screen.Frame();

        Assert.Equal(string.Empty, screen.Frame());
    }

    [Fact]
    public void OneChangedCellEmitsOnlyThatCell()
    {
        var screen = new Screen(3, 1, Pen);
        screen.Write(0, 0, "ABC", Pen);
        _ = screen.Frame();

        screen.Set(1, 0, new Rune('X'), Pen);
        var frame = screen.Frame();

        Assert.Contains("\u001b[1;2H", frame, StringComparison.Ordinal);
        Assert.Contains("X", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("A", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("C", frame, StringComparison.Ordinal);
    }

    [Fact]
    public void AWideGlyphOccupiesTwoCellsAndIsDrawnOnce()
    {
        var screen = new Screen(4, 1, Pen);

        var written = screen.Set(0, 0, new Rune('你'), Pen);

        Assert.Equal(2, written);
        Assert.Equal("你", screen.SnapshotText()[0]);
        Assert.Equal(1, CountOccurrences(screen.Frame(), "你"));
    }

    [Fact]
    public void AWideGlyphAtTheRightEdgeBecomesABlankRatherThanHalfACharacter()
    {
        var screen = new Screen(1, 1, Pen);

        var written = screen.Set(0, 0, new Rune('你'), Pen);

        Assert.Equal(1, written);
        Assert.Equal(string.Empty, screen.SnapshotText()[0]);
    }

    [Fact]
    public void WritingClipsAtTheRightEdge()
    {
        var screen = new Screen(3, 1, Pen);

        var written = screen.Write(0, 0, "abcdef", Pen);

        Assert.Equal(3, written);
        Assert.Equal("abc", screen.SnapshotText()[0]);
    }

    [Fact]
    public void WritingOutsideTheBufferIsIgnoredRatherThanThrowing()
    {
        var screen = new Screen(2, 2, Pen);

        Assert.Equal(0, screen.Set(5, 0, new Rune('x'), Pen));
        Assert.Equal(0, screen.Write(0, 9, "x", Pen));
        Assert.Equal(string.Empty, string.Join(string.Empty, screen.SnapshotText()));
    }

    [Fact]
    public void AttributesAreEmittedAndReset()
    {
        var screen = new Screen(1, 1, Pen);
        screen.Set(0, 0, new Rune('!'), Pen, background: null, CellStyle.Bold | CellStyle.Underline);

        var frame = screen.Frame();

        Assert.Contains(";1", frame, StringComparison.Ordinal);
        Assert.Contains(";4", frame, StringComparison.Ordinal);
        Assert.EndsWith("\u001b[0m", frame, StringComparison.Ordinal);
    }

    [Fact]
    public void ResizeRepaintsBecauseTheTerminalMayStillShowTheOldFrame()
    {
        var screen = new Screen(3, 1, Pen);
        screen.Write(0, 0, "ABC", Pen);
        _ = screen.Frame();

        screen.Resize(2, 1, Pen);

        Assert.NotEqual(string.Empty, screen.Frame());
    }

    [Fact]
    public void ClearRepaintsTheBlanks()
    {
        var screen = new Screen(2, 1, Pen);
        screen.Write(0, 0, "AB", Pen);
        _ = screen.Frame();

        screen.Clear(Pen);

        Assert.Contains(" ", screen.Frame(), StringComparison.Ordinal);
    }

    [Fact]
    public void SnapshotTextTrimsTrailingBlanksButKeepsTheRows()
    {
        var screen = new Screen(4, 2, Pen);
        screen.Write(0, 0, "ab", Pen);

        Assert.Equal(["ab", string.Empty], screen.SnapshotText());
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
