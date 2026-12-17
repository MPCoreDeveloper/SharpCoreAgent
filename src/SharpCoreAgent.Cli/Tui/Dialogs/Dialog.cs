namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// How a dialog ended.
/// </summary>
public enum DialogResult
{
    /// <summary>Still open.</summary>
    None,

    /// <summary>Answered: something was chosen, approved or confirmed.</summary>
    Accepted,

    /// <summary>Dismissed. Never an approval.</summary>
    Cancelled,
}

/// <summary>
/// How a line in a dialog body should be painted.
/// </summary>
public enum DialogEmphasis
{
    /// <summary>Body text.</summary>
    Normal,

    /// <summary>A title or a value the reader is deciding about.</summary>
    Strong,

    /// <summary>Context, hints and counts.</summary>
    Muted,

    /// <summary>The selected row or the act accent.</summary>
    Accent,

    /// <summary>A change that adds, or an outcome that succeeded.</summary>
    Success,

    /// <summary>A change that removes, or an outcome that failed.</summary>
    Error,
}

/// <summary>
/// One body line: text plus how much it should stand out.
/// </summary>
/// <param name="Text">The line, already plain text; the renderer adds colour and gutters.</param>
/// <param name="Emphasis">How to paint it.</param>
public readonly record struct DialogLine(string Text, DialogEmphasis Emphasis = DialogEmphasis.Normal);

/// <summary>
/// A modal panel: it owns the keyboard while it is open, and it ends exactly once.
/// </summary>
/// <remarks>
/// <para>
/// A dialog is a model, not a painter. It answers three questions — what is my title, what are my lines at
/// this width, what does this key mean — and <see cref="DialogRenderer"/> turns the answers into cells.
/// The split is what lets every rule in this phase be tested by pressing keys instead of by comparing
/// screenshots: <c>Esc</c> cannot approve, a focused dialog consumes what the composer would have typed,
/// and a closed dialog is gone from the stack.
/// </para>
/// <para>
/// The default answer is the safe one. A dialog that receives <c>Enter</c> and has no explicit happy path
/// denies; the host never turns <c>Esc</c> into acceptance. That is the whole reason approval is a dialog
/// and not a <c>y/N</c> prompt: the failure mode of a misread keystroke has to be "nothing ran".
/// </para>
/// </remarks>
public abstract class Dialog
{
    /// <summary>Gets how the dialog ended.</summary>
    public DialogResult Result { get; private set; }

    /// <summary>Gets a value indicating whether the dialog has ended.</summary>
    public bool IsClosed => Result != DialogResult.None;

    /// <summary>Gets the title shown in the panel's header.</summary>
    public abstract string Title { get; }

    /// <summary>Gets a value indicating whether <c>Esc</c> may close it. A question that must be answered sets this false.</summary>
    public virtual bool Dismissible => true;

    /// <summary>Gets the key hints shown in the footer, each a short phrase such as <c>y approve</c>.</summary>
    public virtual IReadOnlyList<string> Hints => [];

    /// <summary>
    /// Builds the body at a width.
    /// </summary>
    /// <param name="width">The usable columns inside the panel.</param>
    /// <returns>The lines, top to bottom. The renderer clips; the dialog does not have to.</returns>
    public abstract IReadOnlyList<DialogLine> Body(int width);

    /// <summary>
    /// Handles a key other than <c>Esc</c>, which the host owns.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether the dialog used it. The host consumes everything either way, because focus is trapped.</returns>
    public abstract bool OnKey(TerminalKey key);

    /// <summary>
    /// Dismisses the dialog without an answer.
    /// </summary>
    /// <remarks>
    /// Virtual because "cancelled" has a meaning the dialog must record: an approval that is cancelled is a
    /// denial, and a picker that is cancelled has to restore the value it previewed.
    /// </remarks>
    public virtual void Cancel() => Result = DialogResult.Cancelled;

    /// <summary>Marks the dialog answered.</summary>
    protected void Accept() => Result = DialogResult.Accepted;

    /// <summary>Marks the dialog dismissed, for a subclass that answers and closes in one step.</summary>
    protected void Dismiss() => Result = DialogResult.Cancelled;
}

/// <summary>
/// The stack of open dialogs, and the one rule that makes a modal modal: while anything is open, no other
/// surface sees a key.
/// </summary>
public sealed class DialogHost
{
    private readonly List<Dialog> _open = [];

    /// <summary>Gets the open dialogs, bottom to top.</summary>
    public IReadOnlyList<Dialog> Dialogs => _open;

    /// <summary>Gets the dialog that has focus, or null when none is open.</summary>
    public Dialog? Focused => _open.Count == 0 ? null : _open[^1];

    /// <summary>Gets a value indicating whether any dialog is open.</summary>
    public bool IsOpen => _open.Count > 0;

    /// <summary>
    /// Opens a dialog on top of the stack.
    /// </summary>
    /// <param name="dialog">The dialog.</param>
    public void Open(Dialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        _open.Add(dialog);
    }

    /// <summary>
    /// Raised when a dialog leaves the stack, so a caller waiting on an answer can stop polling for one.
    /// </summary>
    /// <remarks>
    /// Approval is the caller: the loop's port is a <c>ValueTask</c>, and a loop that woke every twenty
    /// milliseconds to see whether a question had been answered would spend a frame's budget on asking. The
    /// event is raised from <see cref="Prune"/> — the one place a dialog stops being focused — so a dialog that
    /// closes itself, is cancelled by <c>Esc</c>, or is pruned from below all notify the same way.
    /// </remarks>
    public event Action<Dialog>? Closed;

    /// <summary>
    /// Routes a key to the focused dialog.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>
    /// Whether the key was consumed. Always true while a dialog is open: a dialog that ignored a key did not
    /// pass it to the composer behind the panel, because typing into a hidden prompt is how a session runs a
    /// command nobody saw.
    /// </returns>
    public bool Handle(TerminalKey key)
    {
        if (Focused is not { } dialog)
        {
            return false;
        }

        if (key.Kind == TerminalKeyKind.Escape)
        {
            // Esc closes; it never answers. A dialog that must be answered says so, and then Esc does nothing
            // rather than becoming the thing that let a tool run.
            if (dialog.Dismissible)
            {
                dialog.Cancel();
            }
        }
        else
        {
            dialog.OnKey(key);
        }

        Prune();
        return true;
    }

    /// <summary>
    /// Closes the focused dialog if it has ended, and any below it that ended while covered.
    /// </summary>
    public void Prune()
    {
        while (_open.Count > 0 && _open[^1].IsClosed)
        {
            var closed = _open[^1];
            _open.RemoveAt(_open.Count - 1);
            Closed?.Invoke(closed);
        }
    }
}
