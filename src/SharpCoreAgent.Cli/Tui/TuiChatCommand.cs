using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Runs the full-screen session: it owns the terminal, the frame loop and the exit code, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// Everything with a decision in it lives below this class — the loop's rules, the shell's key routing, the
/// renderer's cells — so this file is the part that cannot be unit-tested pleasantly (it reads a console) and
/// therefore holds as little as possible. <see cref="RunAsync"/> is still driven by an <see cref="ITerminal"/>,
/// which is what lets a scripted terminal exercise the whole loop in the suite.
/// </para>
/// <para>
/// The loop is a poll with a frame budget: paint when the transcript changed, read a key when one is waiting,
/// sleep fifteen milliseconds otherwise. That is enough for a terminal — a keystroke latency of one poll is
/// below what a person can feel, and a stream that arrives during the sleep marks the frame dirty and is
/// painted on the next turn of the loop.
/// </para>
/// </remarks>
public static class TuiChatCommand
{
    /// <summary>How long the loop waits before looking for work again.</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(15);

    /// <summary>
    /// Runs the session until the developer leaves.
    /// </summary>
    /// <param name="terminal">The terminal to paint on and read from.</param>
    /// <param name="observer">The transcript, and the signal that it needs a frame.</param>
    /// <param name="shell">The surface that routes keys.</param>
    /// <param name="cancellationToken">Ends the session from outside, as <c>Ctrl+C</c> at the process level does.</param>
    /// <returns><c>0</c> when the developer left with an empty composer.</returns>
    public static async ValueTask<int> RunAsync(
        ITerminal terminal,
        TuiObserver observer,
        TuiShell shell,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(shell);

        terminal.EnterAlternateScreen();
        terminal.HideCursor();
        terminal.EnableBracketedPaste();
        terminal.SetTitle("SharpCoreAgent");

        var screen = CreateScreen(terminal, shell.Theme);
        try
        {
            Paint();

            while (!shell.Exited)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (terminal.KeyAvailable)
                {
                    var key = terminal.ReadKey();
                    var action = await shell.HandleAsync(key, cancellationToken).ConfigureAwait(false);
                    if (action == ShellAction.Exit)
                    {
                        break;
                    }

                    Paint();
                    continue;
                }

                if (observer.IsDirty)
                {
                    Paint();
                    continue;
                }

                await Task.Delay(Idle, cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }
        finally
        {
            terminal.DisableBracketedPaste();
            terminal.ShowCursor();
            terminal.LeaveAlternateScreen();
            terminal.Flush();
        }

        void Paint()
        {
            // A resize is a new buffer, not a redraw: the cell grid is the terminal's size, and painting sixty
            // columns into a thirty-column window truncates the answer rather than wrapping it.
            if (screen.Width != terminal.Width || screen.Height != terminal.Height)
            {
                screen = CreateScreen(terminal, shell.Theme);
            }

            shell.Render(screen);
            terminal.Write(screen.Frame());
            terminal.Flush();
            observer.MarkClean();
        }
    }

    /// <summary>
    /// Builds the status bar's first state from what the session already knows.
    /// </summary>
    /// <param name="workspace">The workspace root.</param>
    /// <param name="model">The model in force.</param>
    /// <param name="mode">Plan or act.</param>
    /// <param name="approval">How destructive tools are approved.</param>
    /// <param name="branch">The git branch, when the workspace is a repository.</param>
    /// <returns>The status.</returns>
    public static SessionStatus Status(
        string workspace,
        ModelDescriptor model,
        AgentMode mode,
        ApprovalMode approval,
        string? branch = null) => new()
        {
            Workspace = workspace,
            ModelId = model.QualifiedName,
            Mode = mode,
            Approval = approval,
            Branch = branch,
        };

    private static Screen CreateScreen(ITerminal terminal, Theme theme) =>
        new(terminal.Width, terminal.Height, theme.Text, theme.Background, terminal.Depth);
}
