using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui.Dialogs;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// What a key did to the surface.
/// </summary>
public enum ShellAction
{
    /// <summary>Nothing to redraw.</summary>
    None,

    /// <summary>The frame is stale.</summary>
    Repaint,

    /// <summary>The developer asked to leave.</summary>
    Exit,
}

/// <summary>
/// The full-screen surface: one frame, one composer, one stack of dialogs, and the keys that reach them.
/// </summary>
/// <remarks>
/// <para>
/// This class is the wiring and nothing else. It does not fold events (<see cref="TuiObserver"/>), decide what
/// a prompt means (<see cref="TuiChatLoop"/>), draw a block (<see cref="Renderer"/>) or paint a panel
/// (<see cref="DialogRenderer"/>); it decides *which* of those a keystroke reaches, in the one order that
/// makes a modal modal — dialogs first, then the composer, then the loop.
/// </para>
/// <para>
/// The surface is synchronous in its decision and asynchronous only where the agent is: a key that types a
/// character returns immediately, and a key that sends returns when the turn ends. That is what lets a test
/// drive it with a key script and assert on the transcript, instead of comparing pictures.
/// </para>
/// </remarks>
public sealed class TuiShell
{
    private readonly TuiChatLoop _loop;
    private readonly KeyMap _keys;
    private readonly Renderer _renderer;
    private readonly Glyphs _glyphs;
    private bool _exit;

    /// <summary>
    /// Creates a shell.
    /// </summary>
    /// <param name="loop">The session's rules.</param>
    /// <param name="theme">The palette.</param>
    /// <param name="status">The status bar's first state.</param>
    /// <param name="keys">The key bindings, or the shipped ones.</param>
    /// <param name="glyphs">The glyph set, or the Unicode one.</param>
    public TuiShell(
        TuiChatLoop loop,
        Theme theme,
        SessionStatus status,
        KeyMap? keys = null,
        Glyphs? glyphs = null)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(status);

        _loop = loop;
        Theme = theme;
        Status = status;
        _keys = keys ?? KeyMap.Default;
        _glyphs = glyphs ?? Glyphs.Unicode;
        _renderer = new Renderer();
    }

    /// <summary>Gets the palette in force.</summary>
    public Theme Theme { get; private set; }

    /// <summary>Gets or sets the status bar's state.</summary>
    public SessionStatus Status { get; set; }

    /// <summary>Gets the prompt.</summary>
    public Composer Composer { get; } = new();

    /// <summary>Gets the prompts remembered for the arrows.</summary>
    public ComposerHistory History { get; } = new();

    /// <summary>Gets the open dialogs.</summary>
    public DialogHost Dialogs { get; } = new();

    /// <summary>Gets how far the transcript is scrolled from its end.</summary>
    public int ScrollOffset { get; private set; }

    /// <summary>Gets a value indicating whether the transcript follows new output.</summary>
    public bool FollowTail { get; private set; } = true;

    /// <summary>Gets a value indicating whether the developer asked to leave.</summary>
    public bool Exited => _exit || _loop.Exited;

    /// <summary>
    /// Routes one key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancels a turn the key starts.</param>
    /// <returns>What the surface should do next.</returns>
    public async ValueTask<ShellAction> HandleAsync(TerminalKey key, CancellationToken cancellationToken)
    {
        // Ctrl+C is the one key no dialog may swallow. An approval refuses Esc by design, so a modal that also
        // ate Ctrl+C would trap the developer in a dialog while a turn held the terminal; aborting it answers
        // every open dialog with "no" and stops the turn, which is what the key means everywhere else.
        if (_keys.Resolve(key) == TuiCommand.Abort)
        {
            foreach (var dialog in Dialogs.Dialogs.ToArray())
            {
                if (!dialog.IsClosed)
                {
                    dialog.Cancel();
                }
            }

            Dialogs.Prune();
            return Abort();
        }

        // A dialog owns the keyboard outright; the composer behind it must not see the character that
        // answers a question.
        if (Dialogs.Handle(key))
        {
            return ShellAction.Repaint;
        }

        switch (key.Kind)
        {
            case TerminalKeyKind.Escape:
                Composer.Clear();
                return ShellAction.Repaint;

            case TerminalKeyKind.Paste when key.Text is { } pasted:
                Composer.Paste(pasted);
                return ShellAction.Repaint;

            case TerminalKeyKind.Enter:
                return await SubmitAsync(cancellationToken).ConfigureAwait(false);

            case TerminalKeyKind.Backspace:
                Composer.Backspace();
                return ShellAction.Repaint;

            case TerminalKeyKind.Delete:
                Composer.Delete();
                return ShellAction.Repaint;

            case TerminalKeyKind.Left:
                Composer.MoveLeft(key.Shift);
                return ShellAction.Repaint;

            case TerminalKeyKind.Right:
                Composer.MoveRight(key.Shift);
                return ShellAction.Repaint;

            case TerminalKeyKind.Home:
                Composer.MoveHome(key.Shift);
                return ShellAction.Repaint;

            case TerminalKeyKind.End:
                Composer.MoveEnd(key.Shift);
                return ShellAction.Repaint;

            case TerminalKeyKind.Up:
                return HistoryStep(-1);

            case TerminalKeyKind.Down:
                return HistoryStep(1);

            case TerminalKeyKind.Character when key.Control:
                return Control((char)key.Character.Value);

            case TerminalKeyKind.Character when !key.Alt:
                Composer.Insert(((char)key.Character.Value).ToString());
                return ShellAction.Repaint;
        }

        return _keys.Resolve(key) switch
        {
            TuiCommand.ToggleMode => ToggleMode(),
            TuiCommand.ToggleAutoApprove => ToggleApproval(),
            TuiCommand.Abort => Abort(),
            TuiCommand.Palette => OpenPalette(),
            TuiCommand.Help => OpenHelp(),
            TuiCommand.Exit => ExitIfAllowed(),
            TuiCommand.ScrollUp => ScrollBy(1),
            TuiCommand.ScrollDown => ScrollBy(-1),
            TuiCommand.PageUp => ScrollBy(10),
            TuiCommand.PageDown => ScrollBy(-10),
            _ => ShellAction.None,
        };
    }

    /// <summary>
    /// Paints one frame, then any dialog on top of it.
    /// </summary>
    /// <param name="screen">The buffer to paint into.</param>
    public void Render(Screen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);

        _renderer.Render(screen, new RenderRequest
        {
            Theme = Theme,
            Glyphs = _glyphs,
            Status = Status,
            Items = _loop.Transcript.Snapshot(),
            Version = _loop.Transcript.Version,
            ScrollOffset = ScrollOffset,
            FollowTail = FollowTail,
            ComposerText = Composer.Text,
        });

        if (Dialogs.Focused is { } dialog)
        {
            new DialogRenderer(Theme, _glyphs).Render(screen, dialog);
        }
    }

    /// <summary>
    /// Shows an approval question and waits for the answer.
    /// </summary>
    /// <param name="request">What is about to run.</param>
    /// <param name="cancellationToken">Cancels the question, which denies.</param>
    /// <returns>The developer's answer; a cancellation is a denial.</returns>
    /// <remarks>
    /// The wait is event-driven: the host raises <see cref="DialogHost.Closed"/> when the dialog leaves the
    /// stack, and the answer is read from the dialog itself. A cancelled token closes the dialog the same way
    /// <c>Esc</c> does, so the loop sees one denial path rather than two.
    /// </remarks>
    public async ValueTask<ApprovalOutcome> AskApprovalAsync(
        ToolApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var dialog = new ApprovalDialog(request);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnClosed(Dialog closed)
        {
            if (ReferenceEquals(closed, dialog))
            {
                answered.TrySetResult();
            }
        }

        Dialogs.Closed += OnClosed;
        using var registration = cancellationToken.Register(() =>
        {
            dialog.Cancel();
            Dialogs.Prune();
        });

        try
        {
            Dialogs.Open(dialog);
            await answered.Task.ConfigureAwait(false);
            return dialog.Decision;
        }
        finally
        {
            Dialogs.Closed -= OnClosed;
        }
    }

    private async ValueTask<ShellAction> SubmitAsync(CancellationToken cancellationToken)
    {
        var text = Composer.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return ShellAction.None;
        }

        History.Add(text);
        Composer.Clear();
        await _loop.SubmitAsync(text, cancellationToken).ConfigureAwait(false);
        Status = Status with { Mode = _loop.Mode, Approval = _loop.Approval, Paused = _loop.PausedForBudget };
        return ShellAction.Repaint;
    }

    private ShellAction HistoryStep(int delta)
    {
        var entry = delta < 0 ? History.Previous(Composer.Text) : History.Next();
        if (entry is null)
        {
            return ShellAction.None;
        }

        Composer.SetText(entry);
        return ShellAction.Repaint;
    }

    private ShellAction Control(char key) => char.ToLowerInvariant(key) switch
    {
        'k' => OpenPalette(),
        'c' => Abort(),
        'd' => ExitIfAllowed(),
        _ => ShellAction.None,
    };

    private ShellAction ScrollBy(int delta)
    {
        // Scrolling up stops following the tail; scrolling back to the bottom resumes it. Anything else makes
        // a session that silently stops showing the answer the developer is waiting for.
        ScrollOffset = Math.Max(0, ScrollOffset + delta);
        FollowTail = ScrollOffset == 0;
        return ShellAction.Repaint;
    }

    private ShellAction ToggleMode()
    {
        _loop.ToggleMode();
        Status = Status with { Mode = _loop.Mode };
        return ShellAction.Repaint;
    }

    private ShellAction ToggleApproval()
    {
        _loop.ToggleApproval();
        Status = Status with { Approval = _loop.Approval };
        return ShellAction.Repaint;
    }

    private ShellAction Abort()
    {
        // Ctrl+C during a turn stops it; on an idle prompt it clears what was typed, which is the same verb.
        if (_loop.IsRunning)
        {
            _loop.Abort();
        }
        else
        {
            Composer.Clear();
        }

        return ShellAction.Repaint;
    }

    private ShellAction ExitIfAllowed()
    {
        if (!_loop.CanExitOnCtrlD(Composer.Length == 0))
        {
            return ShellAction.None;
        }

        _exit = true;
        return ShellAction.Exit;
    }

    private ShellAction OpenPalette()
    {
        Dialogs.Open(new CommandPaletteDialog(_loop.Registry.Palette()));
        return ShellAction.Repaint;
    }

    private ShellAction OpenHelp()
    {
        Dialogs.Open(new HelpDialog(_loop.Registry.HelpText()));
        return ShellAction.Repaint;
    }
}
