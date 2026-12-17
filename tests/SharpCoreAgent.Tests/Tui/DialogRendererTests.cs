using System.Text;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Cli.Tui.Dialogs;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The renderer's two rules are measurable: the panel stays inside the screen, and nothing outside its
/// rectangle loses a glyph. Both are asserted by reading the cell buffer rather than by comparing a picture.
/// </summary>
public sealed class DialogRendererTests
{
    private static readonly Theme Palette = ThemeCatalog.Resolve("dark");

    [Fact]
    public void ThePanelFitsTheScreenAndStaysUsable()
    {
        var rect = DialogRenderer.Measure(new HelpDialog("/help  show the commands"), 60, 20);

        Assert.InRange(rect.Width, 24, 58);
        Assert.InRange(rect.Height, 6, 18);
        Assert.InRange(rect.X, 0, 60 - rect.Width);
        Assert.InRange(rect.Y, 0, 20 - rect.Height);
    }

    [Fact]
    public void RenderingNeverChangesAGlyphOutsideThePanel()
    {
        var screen = Backdrop(out var before);
        var dialog = new HelpDialog("/help  show the commands\n/model  switch model");
        var rect = DialogRenderer.Measure(dialog, screen.Width, screen.Height);

        new DialogRenderer(Palette).Render(screen, dialog);

        for (var y = 0; y < screen.Height; y++)
        {
            for (var x = 0; x < screen.Width; x++)
            {
                if (rect.Contains(x, y))
                {
                    continue;
                }

                Assert.Equal(before[x, y].Glyph, screen[x, y].Glyph);
            }
        }
    }

    [Fact]
    public void TheBackdropIsDimmedRatherThanCleared()
    {
        var screen = Backdrop(out _);
        var original = screen[0, 0];

        new DialogRenderer(Palette).Render(screen, new HelpDialog("/help  show the commands"));

        var after = screen[0, 0];
        Assert.Equal(original.Glyph, after.Glyph);
        Assert.NotEqual(original.Foreground, after.Foreground);
        Assert.True(after.Style.HasFlag(CellStyle.Dim));
    }

    [Fact]
    public void BodyTextStopsBeforeTheRightBorder()
    {
        var screen = Backdrop(out _);
        var dialog = new ApprovalDialog(new SharpCoreAgent.Domain.Agents.ToolApprovalRequest(
            "run_shell_command",
            SharpCoreAgent.Domain.Tools.ToolSafety.Destructive,
            new string('x', 200),
            "{}"));
        var rect = DialogRenderer.Measure(dialog, screen.Width, screen.Height);

        new DialogRenderer(Palette).Render(screen, dialog);

        Assert.Equal("│", screen[rect.Right - 1, rect.Y + 1].Glyph.ToString());
        Assert.NotEqual("x", screen[rect.Right - 2, rect.Y + 1].Glyph.ToString());
    }

    [Fact]
    public void TheAsciiGlyphSetReplacesTheBoxDrawing()
    {
        var screen = Backdrop(out _);
        var dialog = new HelpDialog("/help");
        var rect = DialogRenderer.Measure(dialog, screen.Width, screen.Height);

        new DialogRenderer(Palette, Glyphs.Ascii).Render(screen, dialog);

        Assert.Equal("+", screen[rect.X, rect.Y].Glyph.ToString());
        Assert.Equal("|", screen[rect.X, rect.Y + 1].Glyph.ToString());

        var border = Enumerable.Range(rect.X + 1, rect.Width - 2)
            .Select(x => screen[x, rect.Y].Glyph.ToString())
            .ToArray();
        Assert.Contains("-", border);
        Assert.DoesNotContain("┌", border);
    }

    [Fact]
    public void HelpComesFromTheClisOwnText()
    {
        var dialog = HelpDialog.Create();

        Assert.True(dialog.LineCount > 5);
        Assert.Contains(dialog.Body(80), line => line.Text.Contains("/help", StringComparison.Ordinal));
        Assert.Contains(dialog.Body(80), line => line.Emphasis == DialogEmphasis.Accent);
    }

    [Fact]
    public void HelpScrollsAndClampsAtBothEnds()
    {
        var dialog = new HelpDialog("one\ntwo\nthree\nfour\nfive");

        dialog.OnKey(TerminalKey.Press(TerminalKeyKind.PageDown));
        Assert.Equal(4, dialog.Offset);

        dialog.OnKey(TerminalKey.Press(TerminalKeyKind.PageUp));
        Assert.InRange(dialog.Offset, 0, 4);

        dialog.OnKey(TerminalKey.Press(TerminalKeyKind.Home));
        Assert.Equal(0, dialog.Offset);

        dialog.OnKey(TerminalKey.Press(TerminalKeyKind.End));
        Assert.Equal(4, dialog.Offset);
    }

    [Fact]
    public void AHeadingIsBoldAndACommandIsAccented()
    {
        var dialog = new HelpDialog("Commands:\n/help  show this\nplain prose\n\nlast");

        var body = dialog.Body(60);

        Assert.Equal(DialogEmphasis.Strong, body[0].Emphasis);
        Assert.Equal(DialogEmphasis.Accent, body[1].Emphasis);
        Assert.Equal(DialogEmphasis.Normal, body[2].Emphasis);
        Assert.Equal(string.Empty, body[3].Text);
    }

    [Fact]
    public void ScrollingUpAtTheTopStaysAtTheTop()
    {
        var dialog = new HelpDialog("one\ntwo");

        dialog.OnKey(TerminalKey.Press(TerminalKeyKind.Up));

        Assert.Equal(0, dialog.Offset);
    }

    private static Screen Backdrop(out ScreenCell[,] glyphs)
    {
        var screen = new Screen(60, 20, Palette.Text, Palette.Background);
        for (var y = 0; y < screen.Height; y++)
        {
            screen.Write(0, y, $"backdrop row {y} ........................", Palette.Text);
        }

        glyphs = new ScreenCell[screen.Width, screen.Height];
        for (var y = 0; y < screen.Height; y++)
        {
            for (var x = 0; x < screen.Width; x++)
            {
                glyphs[x, y] = screen[x, y];
            }
        }

        return screen;
    }
}
