using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Sessions;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// What the full-screen session is working on: the conversation, the store that saves it and the path it
/// lives at.
/// </summary>
/// <param name="Session">The conversation.</param>
/// <param name="Store">The session store, for the final save.</param>
/// <param name="Path">The transcript path.</param>
/// <remarks>
/// One record rather than three parameters because the three travel together through every step of the run,
/// and because a method that already takes a command line, a cancellation scope, a container, a broker, a
/// workspace, an agent and a terminal has enough to say without adding a trio to the list.
/// </remarks>
internal readonly record struct TuiSessionTarget(AgentSession Session, ISessionStore Store, string Path);

/// <summary>
/// The full-screen session, moved out of <c>ChatCommand</c> and behind an injectable terminal.
/// </summary>
/// <remarks>
/// The terminal is a parameter for one reason: with it, this whole entry point runs in a test against a
/// scripted screen, and that is what the coverage floor for the class it left behind was waiting for.
/// </remarks>
internal static class TuiChatSession
{
    /// <summary>
    /// Runs the full-screen session and returns the code the conversation ends with.
    /// </summary>
    /// <param name="cli">The parsed command line.</param>
    /// <param name="scope">Supplies the process token.</param>
    /// <param name="provider">The container the turns run in.</param>
    /// <param name="broker">The approver the container was built with.</param>
    /// <param name="workspaceRoot">The workspace, for the status bar.</param>
    /// <param name="target">The conversation, its store and its path.</param>
    /// <param name="agent">The agent that runs the turns.</param>
    /// <param name="terminal">The screen; the real console when the caller passes null.</param>
    /// <param name="output">Where the index refresh's own lines go.</param>
    /// <param name="error">Where a broken keymap file and the closing save notice go.</param>
    /// <returns><see cref="ExitCodes.Success"/>, or <see cref="ExitCodes.Budget"/> when the session was left paused.</returns>
    internal static async Task<int> RunAsync(
        CliOptions cli,
        CancellationScope scope,
        IServiceProvider provider,
        TuiApprovalBroker broker,
        string workspaceRoot,
        TuiSessionTarget target,
        CodingAgent agent,
        ITerminal? terminal,
        TextWriter output,
        TextWriter error)
    {
        var session = target.Session;
        var theme = ThemeCatalog.Resolve(cli.ThemeId);
        var keys = TuiKeyMapFile.Load(cli.KeyMapPath, error);
        var transcript = new TranscriptBuilder();
        var observer = new TuiObserver(transcript);
        AgentReport? lastReport = null;
        var runner = new TuiAgentTurnRunner(
            (prompt, observer2, token) => new ValueTask<AgentReport>(ConsoleLoop.RunTurnAsync(provider, cli, agent, session, prompt, observer2, scope, output)),
            report => lastReport = report);
        var actions = new TuiSessionActions(
            session,
            cli,
            target.Path,
            transcript,
            () => lastReport,
            checkpoints: provider.GetService(typeof(ITurnCheckpointJournal)) as ITurnCheckpointJournal,
            reviewer: new TuiReviewer(
                session,
                AgentRoles.For(cli, AgentRole.Reviewer),
                (prompt, obs, token) => new ValueTask<AgentReport>(ConsoleLoop.RunTurnAsync(provider, cli, agent, session, prompt, obs, scope, output))));
        var loop = new TuiChatLoop(observer, runner, registry: null, commands: actions);
        var status = TuiChatCommand.Status(workspaceRoot, session.ActiveModel, session.Mode, session.Approval);
        var shell = new TuiShell(loop, theme, status, keys);

        // Attaching is what turns the broker from "deny everything" into "ask the developer"; detaching in the
        // finally is what stops a late question from being drawn after the terminal has been restored.
        broker.Attach(shell.AskApprovalAsync);
        try
        {
            observer.Transcript.AddNotice(
                NoticeKind.Info,
                "Ctrl+K commands · Tab mode · Enter send · Ctrl+C stop · Ctrl+D leave");

            await TuiChatCommand.RunAsync(terminal ?? new ConsoleTerminal(), observer, shell, scope.ExitToken).ConfigureAwait(false);
        }
        finally
        {
            broker.Detach();
        }

        // The developer switch prints the fold as data and changes nothing else: it runs after the session so
        // the dump is the whole transcript, not the part that existed when the flag was parsed.
        if (cli.DumpTranscript)
        {
            TranscriptDump.Write(observer.Transcript.Snapshot(), output);
        }
        // A paused session is not a clean end: the transcript holds unfinished work, and a script that checks
        // the exit code has to be able to tell (the console loop makes the same distinction).
        var exit = await ConsoleLoop.FinishAsync(cli, scope, session, target.Store, target.Path, error).ConfigureAwait(false);
        return loop.PausedForBudget && exit == ExitCodes.Success ? ExitCodes.Budget : exit;
    }
}
