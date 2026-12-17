using SharpCoreAgent.Domain.Model;

namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// The four "pick one" dialogs, built from what the session already knows.
/// </summary>
/// <remarks>
/// Each factory is thin on purpose: the list comes from the catalog the CLI already has, so the dialog never
/// owns a second copy of the themes, the models or the sessions. A picker that hard-coded its rows would be a
/// list that drifts the day a model or a palette is added.
/// </remarks>
public static class PickerDialogs
{
    /// <summary>
    /// The theme list, previewing each palette as the cursor moves.
    /// </summary>
    /// <param name="themes">The catalog.</param>
    /// <param name="currentId">The palette in force, restored on <c>Esc</c>.</param>
    /// <param name="preview">Applies a palette to the frame.</param>
    /// <returns>The picker.</returns>
    public static ListPickerDialog Theme(IReadOnlyList<Theme> themes, string currentId, Action<Theme> preview)
    {
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentOutOfRangeException.ThrowIfZero(themes.Count);

        var byId = new Dictionary<string, Theme>(StringComparer.Ordinal);
        foreach (var theme in themes)
        {
            byId[theme.Id] = theme;
        }

        var original = byId.TryGetValue(currentId, out var existing) ? existing : themes[0];
        var items = themes
            .Select(theme => new PickerItem(
                theme.Id,
                theme.Label,
                $"{theme.Variant.ToString().ToLowerInvariant()} · {theme.Background?.ToHex() ?? "terminal"}"))
            .ToArray();

        return new ListPickerDialog(
            "Theme",
            items,
            currentId,
            item => preview(byId[item.Id]),
            () => preview(original));
    }

    /// <summary>
    /// The model list, with the capabilities that decide whether a tool can run.
    /// </summary>
    /// <param name="models">The catalog.</param>
    /// <param name="currentQualified">The model in force, as <c>provider:model</c>.</param>
    /// <returns>The picker.</returns>
    public static ListPickerDialog Model(IReadOnlyList<ModelDescriptor> models, string? currentQualified)
    {
        ArgumentNullException.ThrowIfNull(models);

        var items = models
            .Select(model => new PickerItem(model.QualifiedName, model.DisplayName, Detail(model)))
            .ToArray();

        return new ListPickerDialog("Model", items, currentQualified);
    }

    /// <summary>
    /// The session list, as the store describes it.
    /// </summary>
    /// <param name="sessions">The rows: id, label and a timestamp or turn count.</param>
    /// <param name="currentId">The session in force.</param>
    /// <returns>The picker.</returns>
    public static ListPickerDialog Session(IReadOnlyList<PickerItem> sessions, string? currentId)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return new ListPickerDialog("Sessions", sessions, currentId);
    }

    private static string Detail(ModelDescriptor model)
    {
        var parts = new List<string>(4);
        if (model.ContextWindow is { } window)
        {
            parts.Add($"{window / 1000}k ctx");
        }

        if (!model.SupportsTools)
        {
            parts.Add("no tools");
        }

        if (model.EmitsThinking)
        {
            parts.Add("thinking");
        }

        if (model.SupportsImages)
        {
            parts.Add("images");
        }

        return string.Join(" · ", parts);
    }
}
