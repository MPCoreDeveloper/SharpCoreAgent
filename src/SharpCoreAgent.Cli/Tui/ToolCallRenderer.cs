using System.Globalization;
using System.Text;
using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// A tool invocation: the request line, the output it streamed, and how it ended.
/// </summary>
/// <remarks>
/// The shape is Cline's: <c>⏺ name {args}</c>, then every output line under a gutter, then one
/// <c>⎿ ok · 12 ms</c> line. The result line is the one a reader scans, so the status word carries the colour
/// and the summary is truncated to the row rather than wrapped over four.
/// </remarks>
public sealed class ToolCallRenderer : BlockRenderer<ToolCallItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(ToolCallItem item, BlockContext context)
    {
        var options = context;
        var lines = new List<StyledLine>();
        var prefix = options.Glyphs.Tool + " ";
        var name = TextWidth.Truncate(item.ToolName, Math.Max(1, options.Width - prefix.Length));
        var arguments = Compact(item.ArgumentsJson);
        var argumentRoom = Math.Max(1, options.Width - prefix.Length - TextWidth.Measure(name) - 1);

        lines.Add(StyledLine.Of(
            new StyledSpan(prefix, options.Theme.Accents.Act),
            new StyledSpan(name, options.Theme.Text, null, CellStyle.Bold),
            new StyledSpan(" " + TextWidth.Truncate(arguments, argumentRoom), options.Theme.Accents.Muted)));

        if (!string.IsNullOrEmpty(item.Output))
        {
            var gutter = "  " + options.Glyphs.Gutter + " ";
            var indent = new string(' ', TextWidth.Measure(gutter));
            foreach (var raw in item.Output.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0)
                {
                    continue;
                }

                var wrapped = TextWidth.Wrap(line, Math.Max(1, options.Width - indent.Length));
                for (var index = 0; index < wrapped.Count; index++)
                {
                    lines.Add(StyledLine.Of(
                        new StyledSpan(index == 0 ? gutter : indent, options.Theme.Accents.Muted),
                        new StyledSpan(wrapped[index], options.Theme.Accents.Muted, null, CellStyle.Dim)));
                }
            }
        }

        lines.Add(Result(item, options));
        lines.Add(StyledLine.Empty);
        return lines;
    }

    private static StyledLine Result(ToolCallItem item, BlockContext context)
    {
        var (word, color) = item.Status switch
        {
            ToolStatus.Ok => ("ok", context.Theme.Accents.Success),
            ToolStatus.Failed => ("error", context.Theme.Accents.Error),
            ToolStatus.Refused => ("refused", context.Theme.Accents.Warning),
            _ => ("running", context.Theme.Accents.Muted),
        };

        var spans = new List<StyledSpan>
        {
            new("  " + context.Glyphs.ToolResult + " ", context.Theme.Accents.Muted),
            new(word, color),
        };

        if (item.Duration is { } duration)
        {
            spans.Add(new StyledSpan(
                string.Create(CultureInfo.InvariantCulture, $" · {duration.TotalMilliseconds:0} ms"),
                context.Theme.Accents.Muted));
        }

        if (!string.IsNullOrWhiteSpace(item.Summary))
        {
            var room = Math.Max(1, context.Width - 8 - TextWidth.Measure(string.Join(string.Empty, spans.Select(span => span.Text))));
            spans.Add(new StyledSpan(" · " + TextWidth.Truncate(item.Summary, room), context.Theme.Accents.Muted));
        }

        return new StyledLine(spans);
    }

    private static string Compact(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(json.Length);
        var space = false;
        foreach (var character in json)
        {
            if (char.IsWhiteSpace(character))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
