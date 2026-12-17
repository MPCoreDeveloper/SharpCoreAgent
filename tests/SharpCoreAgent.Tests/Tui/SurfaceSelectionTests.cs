using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The surface choice: explicit beats implicit, and a stream that cannot carry a screen beats both.
/// </summary>
public sealed class SurfaceSelectionTests
{
    private static CliOptions Options(string[] args)
    {
        CliOptions.Parse(args, _ => null);
        return CliOptions.Parse(args, _ => null);
    }

    [Fact]
    public void APlainOrJsonFlagOutranksTheScreen()
    {
        Assert.Equal(ChatSurface.Json, SurfaceSelection.Choose(Options(["--tui", "--json"]), false, false, null));
        Assert.Equal(ChatSurface.Plain, SurfaceSelection.Choose(Options(["--tui", "--plain"]), false, false, null));
    }

    [Fact]
    public void NoTuiBeatsTuiWhicheverCameFirst()
    {
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--tui", "--no-tui"]), false, false, null));
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--no-tui", "--tui"]), false, false, null));
    }

    [Fact]
    public void TheScreenIsOptInUntilThePortIsDone()
    {
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options([]), false, false, null));
    }

    [Fact]
    public void AScreenNeedsATerminalOnBothEnds()
    {
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--tui"]), isInputRedirected: true, false, null));
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--tui"]), false, isOutputRedirected: true, null));
        Assert.Equal(ChatSurface.Tui, SurfaceSelection.Choose(Options(["--tui"]), false, false, "xterm-256color"));
    }

    [Fact]
    public void ATerminalThatSaysItIsDumbIsBelieved()
    {
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--tui"]), false, false, "dumb"));
        Assert.Equal(ChatSurface.Console, SurfaceSelection.Choose(Options(["--tui"]), false, false, "DUMB"));
    }

    [Fact]
    public void AThemeFlagIsValidated()
    {
        Assert.Equal("nord", Options(["--theme", "nord"]).ThemeId);

        var error = Assert.Throws<CliUsageException>(() => Options(["--theme", "nope"]));
        Assert.Contains("nope", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOtherFlagsRememberWhatWasTyped()
    {
        var options = Options(["--plain", "--keymap", "keys.txt"]);

        Assert.True(options.Plain);
        Assert.Equal("keys.txt", options.KeyMapPath);
    }
}
