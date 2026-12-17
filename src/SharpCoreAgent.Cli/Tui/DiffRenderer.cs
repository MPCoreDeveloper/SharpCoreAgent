using System.Globalization;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Renders a unified diff as a tinted card with line numbers, and collapses a long one.
/// </summary>
/// <remarks>
/// The input is the unified diff this repository already produces (<c>Domain.Text.UnifiedDiff</c>); this type
/// does not compute a diff, it only draws one. A diff longer than 200 rows keeps its first 40 and last 20 with a
/// marker row that names how many were hidden, because the end of a diff is where a failure usually is.
/// </remarks>
public sealed class DiffRenderer
{
    /// <summary>The number of rows above which a diff is collapsed.</summary>
    public const int CollapseThreshold = 200;

    /// <summary>The number of leading rows a collapsed diff keeps.</summary>
    public const int HeadRows = 40;

    /// <summary>The number of trailing rows a collapsed diff keeps.</summary>
    public const int TailRows = 20;

    private enum RowKind
    {
        File,
        Hunk,
        Context,
        Added,
        Removed,
    }

    private readonly record struct Row(RowKind Kind, int? NewLine, char Sign, string Text);

    /// <summary>
    /// Renders a diff.
    /// </summary>
    /// <param name="diff">The unified diff text.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<StyledLine> Render(string diff, BlockContext context)
    {
        ArgumentNullException.ThrowIfNull(diff);
        ArgumentNullException.ThrowIfNull(context);

        var rows = Parse(diff);
        var lines = new List<StyledLine>(Math.Min(rows.Count, CollapseThreshold) + 1);

        if (rows.Count > CollapseThreshold)
        {
            foreach (var row in rows.Take(HeadRows))
            {
                lines.Add(Draw(row, context));
            }

            lines.Add(StyledLine.Of(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"  … {rows.Count - HeadRows - TailRows} line(s) hidden · Ctrl+O expands"),
                context.Theme.Accents.Muted));

            foreach (var row in rows.Skip(rows.Count - TailRows))
            {
                lines.Add(Draw(row, context));
            }

            return lines;
        }

        foreach (var row in rows)
        {
            lines.Add(Draw(row, context));
        }

        return lines;
    }

    private static List<Row> Parse(string diff)
    {
        var rows = new List<Row>();
        var newLine = 0;

        foreach (var raw in diff.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.Length == 0)
            {
                continue;
            }

            if (raw.StartsWith("@@", StringComparison.Ordinal))
            {
                newLine = HunkStart(raw);
                rows.Add(new Row(RowKind.Hunk, null, '@', raw));
                continue;
            }

            if (raw.StartsWith("+++", StringComparison.Ordinal) || raw.StartsWith("---", StringComparison.Ordinal))
            {
                rows.Add(new Row(RowKind.File, null, ' ', raw));
                continue;
            }

            var sign = raw[0];
            switch (sign)
            {
                case '+':
                    rows.Add(new Row(RowKind.Added, newLine, '+', raw[1..]));
                    newLine++;
                    break;

                case '-':
                    rows.Add(new Row(RowKind.Removed, null, '-', raw[1..]));
                    break;

                case ' ':
                    rows.Add(new Row(RowKind.Context, newLine, ' ', raw[1..]));
                    newLine++;
                    break;

                default:
                    rows.Add(new Row(RowKind.Context, null, ' ', raw));
                    break;
            }
        }

        return rows;
    }

    private static int HunkStart(string header)
    {
        var plus = header.IndexOf('+');
        if (plus < 0)
        {
            return 0;
        }

        var start = plus + 1;
        var end = start;
        while (end < header.Length && char.IsDigit(header[end]))
        {
            end++;
        }

        return end > start && int.TryParse(header.AsSpan(start, end - start), out var value) ? value : 0;
    }

    private static StyledLine Draw(Row row, BlockContext context)
    {
        var theme = context.Theme;
        var (foreground, background) = row.Kind switch
        {
            RowKind.Added => (theme.Accents.Success, theme.Diff.AddedBackground),
            RowKind.Removed => (theme.Accents.Error, theme.Diff.RemovedBackground),
            RowKind.Hunk => (theme.Syntax.Keyword, (Rgb?)null),
            RowKind.File => (theme.Syntax.Function, (Rgb?)null),
            _ => (theme.Text, (Rgb?)null),
        };

        if (row.Kind is RowKind.Hunk or RowKind.File)
        {
            return StyledLine.Of(TextWidth.Truncate(row.Text, context.Width), foreground, CellStyle.Bold);
        }

        var number = row.NewLine is { } value
            ? value.ToString("0000", CultureInfo.InvariantCulture)
            : "    ";
        var prefix = $"{number} {row.Sign} ";
        var room = Math.Max(1, context.Width - prefix.Length);

        return StyledLine.Of(
            new StyledSpan(prefix, theme.Accents.Muted, background),
            new StyledSpan(TextWidth.Truncate(row.Text, room), foreground, background));
    }
}
