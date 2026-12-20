using System.IO;
using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The crash log: the one file that says why a window stopped existing.
/// </summary>
/// <remarks>
/// The window was seen to close on its own once with nothing on stderr and nothing in the event log, which is the
/// class of failure a screenshot cannot record. These cases hold the two properties that make the file worth having:
/// it names the failure it was handed, and it appends rather than replacing — a log that keeps only the last crash
/// hides the first one, which is usually the cause.
/// </remarks>
public sealed class FailureLogTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "sca-log-" + Guid.NewGuid().ToString("N"));

    private string Log => Path.Combine(folder, "sharpcoreagent-desktop.log");

    public FailureLogTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void OneLineNamesWhatWentWrong()
    {
        Program.Log("dispatcher", new InvalidOperationException("a control already has a parent"), Log);

        var text = File.ReadAllText(Log);

        Assert.Contains("dispatcher", text, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("a control already has a parent", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoFailuresBothSurvive()
    {
        Program.Log("first", new Exception("one"), Log);
        Program.Log("second", new Exception("two"), Log);

        var lines = File.ReadAllLines(Log);

        Assert.Contains(lines, line => line.Contains("first", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("second", StringComparison.Ordinal));
    }

    [Fact]
    public void AFailureWithoutAnExceptionStillWritesItsKind()
    {
        Program.Log("window-closing", null, Log);

        Assert.Contains("window-closing", File.ReadAllText(Log), StringComparison.Ordinal);
    }

    [Fact]
    public void APathThatCannotBeWrittenIsNotAReasonToCrash()
    {
        // Nothing was created here: the log must swallow the failure, since it runs while the window is already gone.
        var missing = Path.Combine(folder, "no-such-folder", "log.txt");

        Program.Log("unhandled", new Exception("boom"), missing);

        Assert.False(Directory.Exists(Path.GetDirectoryName(missing)));
    }
}