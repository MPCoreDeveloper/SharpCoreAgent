namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Owns the terminal's modes and paints frames into it.
/// </summary>
/// <remarks>
/// <para>
/// The host is deliberately small: it enters the alternate screen, hides the cursor, turns paste markers on,
/// and guarantees that every one of those is undone — on <see cref="Leave"/>, on <see cref="Dispose"/>, on
/// process exit and on an unhandled exception. A terminal left in the alternate screen with a hidden cursor
/// is a shell that looks broken, which is the one failure this type exists to prevent.
/// </para>
/// <para>
/// It does not lay anything out and does not read time: the renderer owns the frame and the loop owns the
/// key handling, so the host can be tested with a scripted terminal.
/// </para>
/// </remarks>
public sealed class TuiHost : IDisposable
{
    private readonly ITerminal _terminal;
    private readonly KeyMap _keyMap;
    private readonly bool _forcePlain;
    private bool _active;
    private bool _restoreHooked;

    /// <summary>
    /// Creates a host.
    /// </summary>
    /// <param name="terminal">The terminal to drive.</param>
    /// <param name="keyMap">The bindings; the defaults when null.</param>
    /// <param name="forcePlain">Whether <c>--no-tui</c> asked for the line renderer regardless of the terminal.</param>
    public TuiHost(ITerminal terminal, KeyMap? keyMap = null, bool forcePlain = false)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        _terminal = terminal;
        _keyMap = keyMap ?? KeyMap.Default;
        _forcePlain = forcePlain;
    }

    /// <summary>Gets a value indicating whether the alternate screen is currently in use.</summary>
    public bool IsActive => _active;

    /// <summary>Gets the terminal, for a caller that needs its size or capabilities.</summary>
    public ITerminal Terminal => _terminal;

    /// <summary>
    /// Enters the alternate screen and the modes the TUI needs.
    /// </summary>
    /// <returns><see langword="false"/> when this process must use the plain renderer instead.</returns>
    public bool TryEnter()
    {
        if (_active)
        {
            return true;
        }

        if (_forcePlain || !_terminal.IsInteractive)
        {
            return false;
        }

        _terminal.EnterAlternateScreen();
        _terminal.HideCursor();
        _terminal.EnableBracketedPaste();
        _terminal.Flush();
        _active = true;
        HookRestore();
        return true;
    }

    /// <summary>
    /// Restores every mode the host changed. Safe to call when nothing was entered.
    /// </summary>
    public void Leave()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        _terminal.DisableBracketedPaste();
        _terminal.ShowCursor();
        _terminal.LeaveAlternateScreen();
        _terminal.Flush();
    }

    /// <summary>
    /// Paints the cells that changed since the previous frame.
    /// </summary>
    /// <param name="screen">The frame buffer.</param>
    public void Present(Screen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        var frame = screen.Frame();
        if (frame.Length == 0)
        {
            return;
        }

        _terminal.Write(frame);
        _terminal.Flush();
    }

    /// <summary>Blocks for the next key.</summary>
    /// <returns>The key.</returns>
    public TerminalKey ReadKey() => _terminal.ReadKey();

    /// <summary>
    /// Resolves a key with this host's bindings.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The command, or null when nothing is bound.</returns>
    public TuiCommand? Resolve(TerminalKey key) => _keyMap.Resolve(key);

    /// <inheritdoc />
    public void Dispose()
    {
        Leave();
        if (_restoreHooked)
        {
            AppDomain.CurrentDomain.ProcessExit -= OnExit;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
            _restoreHooked = false;
        }
    }

    private void HookRestore()
    {
        if (_restoreHooked)
        {
            return;
        }

        _restoreHooked = true;
        AppDomain.CurrentDomain.ProcessExit += OnExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
    }

    private void OnExit(object? sender, EventArgs e) => Leave();

    private void OnUnhandled(object? sender, UnhandledExceptionEventArgs e) => Leave();
}
