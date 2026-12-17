using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The default renderer table: every block type the presenter produces has exactly one renderer.
/// </summary>
public static class BlockRenderers
{
    /// <summary>Gets the registry a session uses.</summary>
    public static BlockRendererRegistry Default { get; } = new(
    [
        new UserMessageRenderer(),
        new AssistantTextRenderer(),
        new ThinkingRenderer(),
        new ToolCallRenderer(),
        new ApprovalRenderer(),
        new SummaryRenderer(),
        new NoticeRenderer(),
        new ErrorRenderer(),
    ]);
}

/// <summary>
/// Everything one frame needs: the palette, the glyphs, the session status and the transcript.
/// </summary>
public sealed record RenderRequest
{
    /// <summary>Gets the resolved palette.</summary>
    public required Theme Theme { get; init; }

    /// <summary>Gets the glyph set the terminal can render.</summary>
    public required Glyphs Glyphs { get; init; }

    /// <summary>Gets the status bar values.</summary>
    public required SessionStatus Status { get; init; }

    /// <summary>Gets the transcript items, in order.</summary>
    public IReadOnlyList<TranscriptItem> Items { get; init; } = [];

    /// <summary>Gets the presenter's version, which decides whether the lines are rebuilt.</summary>
    public long Version { get; init; }

    /// <summary>Gets the first visible line when the view is not following the tail.</summary>
    public int ScrollOffset { get; init; }

    /// <summary>Gets a value indicating whether the view sticks to the newest line.</summary>
    public bool FollowTail { get; init; } = true;

    /// <summary>Gets what the composer holds, when the surface draws text rather than a placeholder.</summary>
    public string? ComposerText { get; init; }

    /// <summary>Gets the composer's placeholder text.</summary>
    public string ComposerPlaceholder { get; init; } = "Ask, /command or @file";

}

/// <summary>
/// Paints a whole session into a <see cref="Screen"/>: header, transcript, composer, status and hints.
/// </summary>
/// <remarks>
/// The renderer owns no terminal and no loop. It reads a <see cref="RenderRequest"/>, writes cells, and leaves
/// the diff to <see cref="Screen"/>, which is what lets one frame be a golden file and the next be an update
/// of four characters.
/// </remarks>
public sealed class Renderer
{
    private readonly TranscriptView _view;

    /// <summary>
    /// Creates a renderer.
    /// </summary>
    /// <param name="registry">The block renderers; <see cref="BlockRenderers.Default"/> when null.</param>
    public Renderer(BlockRendererRegistry? registry = null)
    {
        _view = new TranscriptView(registry ?? BlockRenderers.Default);
    }

    /// <summary>
    /// Paints one frame.
    /// </summary>
    /// <param name="screen">The buffer to paint into; its size is the terminal's.</param>
    /// <param name="request">The palette, status and transcript.</param>
    public void Render(Screen screen, RenderRequest request)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(request);

        var composerRows = screen.Height >= 12 ? 3 : 1;
        var layout = TuiLayout.Compute(screen.Width, screen.Height, composerRows);
        screen.Clear(request.Theme.Text, request.Theme.Background);

        if (!layout.Header.IsEmpty)
        {
            PaintHeader(screen, layout.Header, request);
        }

        if (!layout.Transcript.IsEmpty)
        {
            var context = new BlockContext(Math.Max(1, layout.Transcript.Width), request.Theme, request.Glyphs);
            var lines = _view.Build(request.Items, context, request.Version);
            var (start, count) = TranscriptView.Viewport(
                lines.Count,
                layout.Transcript.Height,
                request.ScrollOffset,
                request.FollowTail);
            for (var row = 0; row < count; row++)
            {
                Paint(screen, layout.Transcript, row, lines[start + row]);
            }
        }

        if (!layout.Composer.IsEmpty)
        {
            PaintComposer(screen, layout.Composer, request);
        }

        if (!layout.Status.IsEmpty)
        {
            PaintStatus(screen, layout.Status, request);
        }

        if (!layout.Hints.IsEmpty)
        {
            PaintHints(screen, layout.Hints, request);
        }
    }

    private static void PaintHeader(Screen screen, Rect region, RenderRequest request)
    {
        var status = request.Status;
        var workspace = Shorten(status.Workspace);
        var branch = string.IsNullOrWhiteSpace(status.Branch) ? string.Empty : $" ({status.Branch})";
        var approved = status.AutoApproveAll ? " · auto-approve all" : string.Empty;
        var text = $"{workspace}{branch} · {status.ModelId} · {Name(status.Approval)}{approved}";

        Paint(screen, region, 0, StyledLine.Of(TextWidth.Truncate(text, region.Width), request.Theme.Accents.Muted));
    }

    private static void PaintComposer(Screen screen, Rect region, RenderRequest request)
    {
        var theme = request.Theme;
        var ruleCharacter = request.Glyphs.IsAscii ? '-' : '─';
        var promptColor = request.Status.Mode == SharpCoreAgent.Domain.Agents.AgentMode.Plan
            ? theme.Accents.Plan
            : theme.Accents.Act;

        if (region.Height >= 3)
        {
            Paint(screen, region, 0, StyledLine.Of(new string(ruleCharacter, region.Width), theme.Accents.Muted));
            Paint(screen, region, region.Height - 1, StyledLine.Of(new string(ruleCharacter, region.Width), theme.Accents.Muted));
        }

        var prompt = request.Glyphs.Prompt + " ";
        var row = region.Height >= 3 ? 1 : 0;
        var room = Math.Max(1, region.Width - TextWidth.Measure(prompt));
        var typed = request.ComposerText;
        var body = string.IsNullOrEmpty(typed)
            ? new StyledSpan(TextWidth.Truncate(request.ComposerPlaceholder, room), theme.Accents.Muted)
            : new StyledSpan(TextWidth.Truncate(typed.ReplaceLineEndings(" "), room), theme.Text);

        Paint(screen, region, row, StyledLine.Of(
            new StyledSpan(prompt, promptColor, null, CellStyle.Bold),
            body));
    }

    private static void PaintStatus(Screen screen, Rect region, RenderRequest request)
    {
        var theme = request.Theme;
        var status = request.Status;
        var ceiling = status.TokenCeiling == long.MaxValue
            ? "unlimited"
            : status.TokenCeiling.ToString("n0", System.Globalization.CultureInfo.InvariantCulture);
        var tokens = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{status.TokensSpent:n0} / {ceiling} tokens");
        var cost = status.CostUsd is { } usd
            ? $" · ${usd.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)}"
            : string.Empty;

        var planMark = status.Mode == SharpCoreAgent.Domain.Agents.AgentMode.Plan
            ? request.Glyphs.OnRadio
            : request.Glyphs.OffRadio;
        var actMark = status.Mode == SharpCoreAgent.Domain.Agents.AgentMode.Act
            ? request.Glyphs.OnRadio
            : request.Glyphs.OffRadio;

        var first = StyledLine.Of(
            new StyledSpan(TextWidth.Truncate(status.ModelId, Math.Max(8, region.Width / 3)), theme.Text),
            new StyledSpan("  " + tokens + cost, theme.Accents.Muted),
            new StyledSpan(
                $"   {planMark} {request.Glyphs.Plan}   {actMark} {request.Glyphs.Act}",
                status.Mode == SharpCoreAgent.Domain.Agents.AgentMode.Plan
                    ? theme.Accents.Plan
                    : theme.Accents.Act));
        Paint(screen, region, 0, first);

        if (region.Height > 1)
        {
            var workspace = Shorten(status.Workspace);
            var branch = string.IsNullOrWhiteSpace(status.Branch) ? string.Empty : $" ({status.Branch})";
            var changed = status.FilesChanged > 0
                ? $" | {status.FilesChanged} file(s) +{status.Additions} -{status.Deletions}"
                : string.Empty;
            var auto = status.AutoApproveAll ? "auto-approve all on" : "auto-approve all off";
            Paint(screen, region, 1, StyledLine.Of(
                new StyledSpan(TextWidth.Truncate(workspace + branch + changed, region.Width / 2), theme.Text),
                new StyledSpan($"   {auto}", theme.Accents.Muted)));
        }
    }

    private static void PaintHints(Screen screen, Rect region, RenderRequest request) =>
        Paint(screen, region, 0, StyledLine.Of(
            TextWidth.Truncate(
                "/ commands · @ files · Ctrl+K palette · Tab mode · Ctrl+C abort · Ctrl+D exit",
                region.Width),
            request.Theme.Accents.Muted));

    private static void Paint(Screen screen, Rect region, int row, StyledLine line)
    {
        if (row < 0 || row >= region.Height)
        {
            return;
        }

        var x = region.X;
        var y = region.Y + row;
        foreach (var span in line.Spans)
        {
            foreach (var rune in span.Text.EnumerateRunes())
            {
                if (x >= region.Right)
                {
                    return;
                }

                var width = TextWidth.RuneWidth(rune);
                if (width == 0)
                {
                    continue;
                }

                screen.Set(x, y, rune, span.Foreground, span.Background, span.Style);
                x += width;
            }
        }
    }

    private static string Shorten(string path)
    {
        if (path.Length == 0)
        {
            return ".";
        }

        var trimmed = path.TrimEnd('\\', '/');
        var separator = trimmed.LastIndexOfAny(['\\', '/']);
        return separator >= 0 && separator < trimmed.Length - 1
            ? trimmed[(separator + 1)..]
            : trimmed;
    }

    private static string Name(SharpCoreAgent.Domain.Agents.ApprovalMode mode) => mode switch
    {
        SharpCoreAgent.Domain.Agents.ApprovalMode.ReadOnly => "readonly",
        SharpCoreAgent.Domain.Agents.ApprovalMode.AllowAll => "allow all",
        _ => "ask",
    };
}

