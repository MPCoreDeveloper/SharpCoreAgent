using SharpCoreAgent.Cli;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The entries of <c>ChatCommand</c> that end before a turn: a workspace that cannot be opened, and a
/// session the developer leaves immediately. They are cheap to drive and they are what is left of the class
/// after the reports, the commands, the loop and the banner moved out.
/// </summary>
public sealed class ChatCommandEntryTests
{
    [Fact]
    public async Task AWorkspaceThatDoesNotExistEndsWithTheUsageCode()
    {
        using var console = new ConsoleScope("/exit\n");
        using var scope = new CancellationScope();
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        var code = await ChatCommand.ExecuteAsync(
            CliOptions.Parse(["--workspace", missing], _ => null),
            scope);

        Assert.Equal(ExitCodes.Usage, code);
    }

    [Fact]
    public async Task ResumingATranscriptThatIsNotThereEndsWithItsOwnCode()
    {
        using var directory = TempDirectory.Create();
        using var console = new ConsoleScope("/exit\n");
        using var scope = new CancellationScope();

        var code = await ChatCommand.ExecuteAsync(
            CliOptions.Parse(
                [
                    "--workspace", directory.Path,
                    "--provider", "demo",
                    "--resume", Path.Combine(directory.Path, "nope.json"),
                ],
                _ => null),
            scope);

        Assert.NotEqual(ExitCodes.Success, code);
    }

    [Fact]
    public async Task LeavingAtOnceEndsWithSuccessAndWritesNoSession()
    {
        using var directory = TempDirectory.Create();
        using var console = new ConsoleScope("/exit\n");
        using var scope = new CancellationScope();

        var code = await ChatCommand.ExecuteAsync(
            CliOptions.Parse(["--workspace", directory.Path, "--provider", "demo", "--no-session"], _ => null),
            scope);

        Assert.Equal(ExitCodes.Success, code);
        Assert.False(Directory.Exists(Path.Combine(directory.Path, ".sharpcoreagent", "sessions")));
    }
}
