using System.Text;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The two pieces lifted out of <c>ChatCommand</c>: a key map file, and the agent's outcome translated into the
/// loop's vocabulary.
/// </summary>
public sealed class TuiWiringTests
{
    [Fact]
    public void NoKeyMapFileMeansTheShippedMap()
    {
        using var error = new StringWriter();

        var map = TuiKeyMapFile.Load(null, error);

        Assert.Equal(KeyMap.Default.Bindings.Count, map.Bindings.Count);
        Assert.Equal(string.Empty, error.ToString());
    }

    [Fact]
    public void AKeyMapFileOverridesAndABadLineWarnsWithoutLosingTheDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sca-keys-{Guid.NewGuid():N}.txt");
        File.WriteAllLines(path,
        [
            "# a comment",
            "palette = ctrl+p",
            "not-an-action = ctrl+j",
        ]);

        try
        {
            using var error = new StringWriter();
            var map = TuiKeyMapFile.Load(path, error);

            Assert.Equal(TuiCommand.Palette, map.Resolve(TerminalKey.FromCharacter(new Rune('p'), ConsoleModifiers.Control)));
            Assert.Contains("keymap", error.ToString(), StringComparison.Ordinal);
            Assert.Equal(KeyMap.Default.Bindings.Count, map.Bindings.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AFileThatCannotBeReadWarnsAndKeepsTheDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sca-keys-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "palette = ctrl+p");

        try
        {
            using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var error = new StringWriter();

            var map = TuiKeyMapFile.Load(path, error);

            Assert.Equal(KeyMap.Default.Bindings.Count, map.Bindings.Count);
            Assert.Contains("could not be read", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ABlankPathIsTheShippedMapToo()
    {
        using var error = new StringWriter();

        Assert.Equal(KeyMap.Default.Bindings.Count, TuiKeyMapFile.Load("   ", error).Bindings.Count);
        Assert.Equal(KeyMap.Default.Bindings.Count, TuiKeyMapFile.Load("no-such-file.txt", error).Bindings.Count);
    }

    [Theory]
    [InlineData(AgentOutcome.Completed, ChatTurnStatus.Completed)]
    [InlineData(AgentOutcome.BudgetExhausted, ChatTurnStatus.BudgetExhausted)]
    [InlineData(AgentOutcome.Cancelled, ChatTurnStatus.Aborted)]
    [InlineData(AgentOutcome.Failed, ChatTurnStatus.Failed)]
    public async Task TheAgentsOutcomeBecomesTheLoopsStatus(AgentOutcome outcome, ChatTurnStatus expected)
    {
        var report = new AgentReport { Outcome = outcome, ModelId = "deepseek:deepseek-chat", Detail = "why" };
        var runner = new TuiAgentTurnRunner(
            (_, _, _) => ValueTask.FromResult(report));

        var result = await runner.RunAsync("prompt", new TuiObserver(new TranscriptBuilder()), CancellationToken.None);

        Assert.Equal(expected, result.Status);
        if (expected == ChatTurnStatus.Failed)
        {
            Assert.Equal("why", result.Detail);
        }
    }

    [Fact]
    public async Task TheRunnerHandsTheReportToTheSessionSoFilesCanAnswer()
    {
        AgentReport? seen = null;
        var report = new AgentReport { Outcome = AgentOutcome.Completed, ModelId = "deepseek:deepseek-chat" };
        var runner = new TuiAgentTurnRunner((_, _, _) => ValueTask.FromResult(report), value => seen = value);

        await runner.RunAsync("prompt", new TuiObserver(new TranscriptBuilder()), CancellationToken.None);

        Assert.Same(report, seen);
    }
}
