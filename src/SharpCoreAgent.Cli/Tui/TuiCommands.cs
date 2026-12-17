namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The commands the full-screen session can run, named once and dispatched to the loop.
/// </summary>
public enum TuiCommandKind
{
    /// <summary><c>/help</c>.</summary>
    Help,

    /// <summary><c>/mode plan|act</c>.</summary>
    Mode,

    /// <summary><c>/approval ask|all|read-only</c>.</summary>
    Approval,

    /// <summary><c>/model</c>.</summary>
    Model,

    /// <summary><c>/roles</c>.</summary>
    Roles,

    /// <summary><c>/review</c>.</summary>
    Review,

    /// <summary><c>/compact</c>.</summary>
    Compact,

    /// <summary><c>/budget</c>.</summary>
    Budget,

    /// <summary><c>/continue</c>.</summary>
    Continue,

    /// <summary><c>/usage</c>.</summary>
    Usage,

    /// <summary><c>/cost</c>.</summary>
    Cost,

    /// <summary><c>/files</c>.</summary>
    Files,

    /// <summary><c>/undo</c>.</summary>
    Undo,

    /// <summary><c>/session</c>.</summary>
    Session,

    /// <summary><c>/roots</c>.</summary>
    Roots,

    /// <summary><c>/theme</c>.</summary>
    Theme,

    /// <summary><c>/exit</c>.</summary>
    Exit,
}

/// <summary>
/// One entry in the registry: what to type, what it does, and which key also reaches it.
/// </summary>
/// <param name="Name">The command, slash included.</param>
/// <param name="Kind">The action it dispatches to.</param>
/// <param name="Description">One line, shown by the palette and by <c>/help</c>.</param>
/// <param name="Keys">A binding that reaches the same action, if any.</param>
public sealed record TuiCommandEntry(string Name, TuiCommandKind Kind, string Description, string? Keys = null);

/// <summary>
/// What a command does when it runs. One method, because the loop is the only implementation that matters and
/// a seventeen-method interface would be seventeen places for a surface to disagree with itself.
/// </summary>
public interface ITuiActions
{
    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="kind">Which command.</param>
    /// <param name="argument">What followed it, trimmed; empty when nothing did.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <returns>A task that completes when the command has done its work.</returns>
    ValueTask RunAsync(TuiCommandKind kind, string argument, CancellationToken cancellationToken);
}

/// <summary>
/// The command list: one source for the palette, for <c>/help</c> and for dispatch.
/// </summary>
/// <remarks>
/// The requirement that <c>/help</c> is generated rather than written twice is why this type exists. A second
/// copy of the list is a copy that drifts the day a command is added — and the failure is silent, because the
/// missing line still looks like help.
/// </remarks>
public sealed class TuiCommandRegistry
{
    private readonly Dictionary<string, TuiCommandEntry> _byName;

    /// <summary>
    /// Creates a registry.
    /// </summary>
    /// <param name="commands">The commands, in display order.</param>
    public TuiCommandRegistry(IReadOnlyList<TuiCommandEntry> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Commands = [.. commands];
        _byName = Commands.ToDictionary(command => command.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets the commands, in the order the palette shows them.</summary>
    public IReadOnlyList<TuiCommandEntry> Commands { get; }

    /// <summary>
    /// Gets the registry the session ships with.
    /// </summary>
    public static TuiCommandRegistry Default { get; } = new(
    [
        new("/help", TuiCommandKind.Help, "show the commands and their keys", "F1"),
        new("/model", TuiCommandKind.Model, "switch provider and model"),
        new("/roles", TuiCommandKind.Roles, "list the agent roles"),
        new("/review", TuiCommandKind.Review, "review the working tree changes"),
        new("/approval", TuiCommandKind.Approval, "ask, allow all, or read-only"),
        new("/mode", TuiCommandKind.Mode, "switch between plan and act", "Tab"),
        new("/compact", TuiCommandKind.Compact, "compress the conversation"),
        new("/budget", TuiCommandKind.Budget, "show or raise the token budget"),
        new("/continue", TuiCommandKind.Continue, "resume after a budget pause"),
        new("/usage", TuiCommandKind.Usage, "tokens spent this session"),
        new("/cost", TuiCommandKind.Cost, "price the tokens spent"),
        new("/files", TuiCommandKind.Files, "what the session has read"),
        new("/undo", TuiCommandKind.Undo, "restore the last checkpoint"),
        new("/session", TuiCommandKind.Session, "save, list or resume a transcript"),
        new("/roots", TuiCommandKind.Roots, "the workspace and its attachments"),
        new("/theme", TuiCommandKind.Theme, "pick a palette"),
        new("/exit", TuiCommandKind.Exit, "leave the session", "Ctrl+D"),
    ]);

    /// <summary>
    /// Splits a line into a command and its argument.
    /// </summary>
    /// <param name="line">The typed line.</param>
    /// <param name="command">The command, when found.</param>
    /// <param name="argument">What followed, trimmed.</param>
    /// <returns>Whether the line starts with a known command.</returns>
    public bool TryParse(string line, out TuiCommandEntry? command, out string argument)
    {
        ArgumentNullException.ThrowIfNull(line);
        command = null;
        argument = string.Empty;
        var text = line.Trim();
        if (text.Length == 0 || text[0] != '/')
        {
            return false;
        }

        var space = text.IndexOf(' ');
        var name = space < 0 ? text : text[..space];
        argument = space < 0 ? string.Empty : text[(space + 1)..].Trim();
        return _byName.TryGetValue(name, out command);
    }

    /// <summary>
    /// Runs a line that starts with a command.
    /// </summary>
    /// <param name="line">The typed line.</param>
    /// <param name="actions">What runs it.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <returns>Whether the line was a command that was dispatched.</returns>
    public async ValueTask<bool> TryExecuteAsync(
        string line,
        ITuiActions actions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (!TryParse(line, out var command, out var argument) || command is null)
        {
            return false;
        }

        await actions.RunAsync(command.Kind, argument, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Builds the palette entries, so <c>Ctrl+K</c> and <c>/help</c> cannot disagree.
    /// </summary>
    /// <param name="available">Whether a command can run now; null means all of them.</param>
    /// <returns>The entries.</returns>
    public IReadOnlyList<Dialogs.PaletteEntry> Palette(Func<TuiCommandEntry, bool>? available = null) =>
        [.. Commands.Select(command => new Dialogs.PaletteEntry(
            command.Name,
            command.Description,
            command.Keys,
            available?.Invoke(command) ?? true))];

    /// <summary>
    /// Renders <c>/help</c> from the registry.
    /// </summary>
    /// <returns>The text, one command per line, aligned.</returns>
    public string HelpText()
    {
        var width = Commands.Max(command => command.Name.Length);
        var lines = Commands.Select(command =>
        {
            var keys = command.Keys is null ? string.Empty : $"  [{command.Keys}]";
            return $"  {command.Name.PadRight(width)}  {command.Description}{keys}";
        });

        return string.Join(Environment.NewLine, lines);
    }
}
