using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The layout is the promise that the composer and the status bar never move: every region adds up to the
/// window, and the transcript is the one that gives.
/// </summary>
public sealed class LayoutTests
{
    [Fact]
    public void AnEightyByTwentyFourKeepsEveryRegionAndAddsUp()
    {
        var layout = TuiLayout.Compute(80, 24, composerRows: 3);

        Assert.Equal(new Rect(0, 0, 80, 1), layout.Header);
        Assert.Equal(new Rect(0, 1, 80, 17), layout.Transcript);
        Assert.Equal(new Rect(0, 18, 80, 3), layout.Composer);
        Assert.Equal(new Rect(0, 21, 80, 2), layout.Status);
        Assert.Equal(new Rect(0, 23, 80, 1), layout.Hints);
        Assert.Equal(24, layout.Header.Height + layout.Transcript.Height + layout.Composer.Height
            + layout.Status.Height + layout.Hints.Height);
    }

    [Fact]
    public void AShortWindowDropsTheHintsFirstAndThenTheStatus()
    {
        var ten = TuiLayout.Compute(40, 10);
        Assert.Equal(1, ten.Header.Height);
        Assert.Equal(1, ten.Hints.Height);
        Assert.Equal(1, ten.Status.Height);
        Assert.Equal(6, ten.Transcript.Height);

        var six = TuiLayout.Compute(40, 6);
        Assert.Equal(0, six.Hints.Height);
        Assert.Equal(1, six.Status.Height);
        Assert.Equal(3, six.Transcript.Height);

        var three = TuiLayout.Compute(40, 3);
        Assert.Equal(1, three.Transcript.Height);
        Assert.Equal(0, three.Status.Height);
    }

    [Fact]
    public void AnExtremeShrinkGivesTheWindowToTheComposer()
    {
        var layout = TuiLayout.Compute(20, 2);

        Assert.True(layout.Header.IsEmpty);
        Assert.True(layout.Transcript.IsEmpty);
        Assert.Equal(new Rect(0, 0, 20, 2), layout.Composer);
    }

    [Fact]
    public void TheComposerIsClampedBetweenOneAndSevenRows()
    {
        Assert.Equal(1, TuiLayout.Compute(80, 24, composerRows: 0).Composer.Height);
        Assert.Equal(7, TuiLayout.Compute(80, 24, composerRows: 20).Composer.Height);
    }

    [Fact]
    public void AZeroWindowIsEmptyRatherThanNegative()
    {
        var layout = TuiLayout.Compute(0, 0);

        Assert.True(layout.Transcript.IsEmpty);
        Assert.True(layout.Composer.IsEmpty);
    }

    [Fact]
    public void EveryRegionStaysInsideTheWindow()
    {
        foreach (var (width, height) in new[] { (80, 24), (120, 30), (40, 12), (30, 8), (200, 50) })
        {
            var layout = TuiLayout.Compute(width, height, composerRows: 3);
            foreach (var region in new[] { layout.Header, layout.Transcript, layout.Composer, layout.Status, layout.Hints })
            {
                Assert.True(region.X >= 0 && region.Y >= 0, $"{width}x{height}: negative origin");
                Assert.True(region.Right <= width, $"{width}x{height}: wider than the window");
                Assert.True(region.Bottom <= height, $"{width}x{height}: taller than the window");
            }
        }
    }
}
