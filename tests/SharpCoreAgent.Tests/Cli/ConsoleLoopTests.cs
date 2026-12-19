using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The loop's terminal edges, moved out of <c>ChatCommand</c> in T049's seventh pass. Each case feeds its own
/// reader and writer, so a prompt, a cancellation and a failed save are readable without a process global.
/// </summary>
[Collection(CliConsole.Name)]
public sealed class ConsoleLoopTests
{
    [Fact]
    public async Task ReadLineTrimsWhatTheDeveloperTyped()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("  hello  \n");

        var line = await ConsoleLoop.ReadLineAsync(Session(workspace), scope, AnsiTheme.Plain, false, input, error);

        Assert.Equal("hello", line);
    }

    [Fact]
    public async Task ReadLineReturnsNullAtTheEndOfInput()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader(string.Empty);

        Assert.Null(await ConsoleLoop.ReadLineAsync(Session(workspace), scope, AnsiTheme.Plain, false, input, error));
    }

    [Fact]
    public async Task ReadLineReturnsNullWhenTheConversationIsCancelled()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("never read");
        scope.HandleCancelKeyPress();

        Assert.Null(await ConsoleLoop.ReadLineAsync(Session(workspace), scope, AnsiTheme.Plain, false, input, error));
    }

    [Fact]
    public async Task ReadLineNamesTheModelTheModeAndThePauseMarker()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("\n");

        await ConsoleLoop.ReadLineAsync(Session(workspace), scope, AnsiTheme.Plain, paused: true, input, error);

        var prompt = error.ToString();
        Assert.Contains("deepseek-chat", prompt, StringComparison.Ordinal);
        Assert.Contains("act", prompt, StringComparison.Ordinal);
        Assert.Contains("paused", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadLineLeavesThePauseMarkerOutOfAnUnpausedPrompt()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("\n");

        await ConsoleLoop.ReadLineAsync(Session(workspace), scope, AnsiTheme.Plain, paused: false, input, error);

        Assert.DoesNotContain("paused", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTwoWritesGoToTheWriterTheyWereGiven()
    {
        using var error = new StringWriter();
        using var cancellationToken = new CancellationTokenSource();

        await ConsoleLoop.WriteErrorAsync(error, "prompt", cancellationToken.Token);
        await ConsoleLoop.WriteErrorLineAsync(error, "line", cancellationToken.Token);

        Assert.Equal($"promptline{Environment.NewLine}", error.ToString());
    }

    // ---MORE---

    [Fact]
    public async Task FinishSaysNothingAndSucceedsWhenSavingIsOff()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();

        var code = await ConsoleLoop.FinishAsync(
            CliOptions.Parse(["--no-session"], _ => null),
            scope,
            Session(workspace),
            new RecordingStore(),
            "sessions/one.json",
            error);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task FinishNamesThePathItSavedTo()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        var store = new RecordingStore();

        var code = await ConsoleLoop.FinishAsync(
            CliOptions.Parse([], _ => null),
            scope,
            Session(workspace),
            store,
            "sessions/one.json",
            error);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(1, store.Saves);
        Assert.Contains("session: sessions/one.json", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FinishReportsSessionIoWhenTheStoreRefuses()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();

        var code = await ConsoleLoop.FinishAsync(
            CliOptions.Parse([], _ => null),
            scope,
            Session(workspace),
            new RecordingStore(throwing: true),
            "sessions/one.json",
            error);

        Assert.Equal(ExitCodes.SessionIo, code);
    }

    [Fact]
    public async Task WarnWhenCloseStaysSilentBelowTheThreshold()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        var session = Session(workspace);
        session.MaxTotalTokens = 1_000_000;
        session.RecordUsage("deepseek:deepseek-flash", new TokenUsage(10, 10));

        var warned = await ConsoleLoop.WarnWhenCloseAsync(
            session,
            CliOptions.Parse([], _ => null),
            AnsiTheme.Plain,
            scope,
            warned: false,
            error);

        Assert.False(warned);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task WarnWhenCloseWarnsOnceAndThenLeavesItAlone()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        var session = Session(workspace);
        session.MaxTotalTokens = 1_000;
        session.RecordUsage("deepseek:deepseek-flash", new TokenUsage(900, 100));
        var cli = CliOptions.Parse([], _ => null);

        var first = await ConsoleLoop.WarnWhenCloseAsync(session, cli, AnsiTheme.Plain, scope, false, error);
        var second = await ConsoleLoop.WarnWhenCloseAsync(session, cli, AnsiTheme.Plain, scope, first, error);

        Assert.True(first);
        Assert.True(second);
        Assert.Contains("session budget", error.ToString(), StringComparison.Ordinal);
        Assert.Single(error.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task ExplainOtherBudgetNamesTheBudgetThatMoreTokensCannotRescue()
    {
        using var scope = new CancellationScope();
        using var error = new StringWriter();

        await ConsoleLoop.ExplainOtherBudgetAsync(
            new AgentReport
            {
                Outcome = AgentOutcome.BudgetExhausted,
                ModelId = "deepseek:deepseek-chat",
                Detail = "the iteration budget ran out",
            },
            AnsiTheme.Plain,
            scope,
            error);

        Assert.Contains("the iteration budget ran out", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("/mode plan", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryContinueSaysHowToRaiseTheBudgetWhenNobodyCanAnswer()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("\n");
        var saved = Terminal.Interactive;
        try
        {
            Terminal.Interactive = () => false;

            var answer = await ConsoleLoop.TryContinueAfterBudgetAsync(
                Session(workspace), CliOptions.Parse([], _ => null), AnsiTheme.Plain, scope, input, error);

            Assert.Equal(BudgetAnswer.Stop, answer);
            Assert.Contains("--max-total-tokens", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Terminal.Interactive = saved;
        }
    }

    [Fact]
    public async Task TryContinueResumesWhenTheDeveloperPressesEnter()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("\n");
        var session = Session(workspace);
        session.MaxTotalTokens = 1_000;
        var saved = Terminal.Interactive;
        try
        {
            Terminal.Interactive = () => true;

            var answer = await ConsoleLoop.TryContinueAfterBudgetAsync(
                session, CliOptions.Parse([], _ => null), AnsiTheme.Plain, scope, input, error);

            Assert.Equal(BudgetAnswer.Resumed, answer);
            Assert.True(session.MaxTotalTokens > 1_000);
            Assert.Contains("budget: raised to", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Terminal.Interactive = saved;
        }
    }

    [Fact]
    public async Task TryContinuePausesWhenTheDeveloperSaysNo()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader("n\n");
        var saved = Terminal.Interactive;
        try
        {
            Terminal.Interactive = () => true;

            var answer = await ConsoleLoop.TryContinueAfterBudgetAsync(
                Session(workspace), CliOptions.Parse([], _ => null), AnsiTheme.Plain, scope, input, error);

            Assert.Equal(BudgetAnswer.Paused, answer);
            Assert.Contains("paused: the request is the last message", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Terminal.Interactive = saved;
        }
    }

    [Fact]
    public async Task TryContinueStopsWhenTheInputHasClosed()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var scope = new CancellationScope();
        using var error = new StringWriter();
        using var input = new StringReader(string.Empty);
        var saved = Terminal.Interactive;
        try
        {
            Terminal.Interactive = () => true;

            var answer = await ConsoleLoop.TryContinueAfterBudgetAsync(
                Session(workspace), CliOptions.Parse([], _ => null), AnsiTheme.Plain, scope, input, error);

            Assert.Equal(BudgetAnswer.Stop, answer);
        }
        finally
        {
            Terminal.Interactive = saved;
        }
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);

    /// <summary>A session store that counts its saves, and can refuse one.</summary>
    private sealed class RecordingStore(bool throwing = false) : ISessionStore
    {
        public int Saves { get; private set; }

        public Task SaveAsync(SessionSnapshot snapshot, string path, CancellationToken cancellationToken)
        {
            if (throwing)
            {
                throw new IOException("the disk said no");
            }

            Saves++;
            return Task.CompletedTask;
        }

        public Task<SessionSnapshot> LoadAsync(string path, CancellationToken cancellationToken) =>
            throw new NotSupportedException("this double only writes");
    }
}