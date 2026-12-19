using System.Text;
using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Renders folded transcript items as one linear line each: no colour, no width, no cursor movement.
/// </summary>
/// <remarks>
/// This is the plain surface's whole vocabulary. The rule that makes it useful — to a pipe, a log or a
/// screen reader — is that <em>one item is one line</em>: a reader can grep it, a diff can be taken of it, and
/// no frame is ever redrawn. Text that carried newlines is flattened, because a line that is secretly five
/// lines is exactly what breaks the rule.
/// </remarks>
internal static class PlainRenderer
{
    /// <summary>
    /// Renders every settled item as a line.
    /// </summary>
    /// <param name="items">The folded items, in order.</param>
    /// <returns>One line per item; an unsettled item contributes nothing yet.</returns>
    internal static IReadOnlyList<string> Render(IEnumerable<TranscriptItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var lines = new List<string>();
        foreach (var item in items)
        {
            if (Line(item) is { } line)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>
    /// Renders one item as a line, or nothing when the item is still running.
    /// </summary>
    /// <param name="item">The item to render.</param>
    /// <returns>The line, or null when the item has not settled yet.</returns>
    /// <remarks>
    /// A tool call and an approval are the two items that change after they appear. Printing them while they
    /// run would mean printing them twice — which is a frame, and this surface does not have frames.
    /// </remarks>
    internal static string? Line(TranscriptItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item switch
        {
            UserMessageItem user => $"{Label("user")} {Flatten(user.Text)}",
            AssistantTextItem assistant => $"{Label("assistant")} {Flatten(assistant.Text)}",
            ThinkingItem thinking => $"{Label("thinking")} {Flatten(thinking.Text)}",
            ToolCallItem tool when tool.Status != ToolStatus.Running => Tool(tool),
            ApprovalItem approval when approval.Outcome is not null => Approve(approval),
            ApprovalItem approval => $"{Label("approval")} {approval.ToolName} · {Flatten(approval.Summary)} · pending",
            NoticeItem notice => $"{Label("note")} {Flatten(notice.Text)}",
            SummaryItem summary => Summary(summary),
            ErrorItem error => $"{Label("error")} {Flatten(error.Text)}",
            _ => null,
        };
    }

    private static string Tool(ToolCallItem tool)
    {
        var status = tool.Status == ToolStatus.Ok ? "ok" : "failed";
        var summary = tool.Summary is { Length: > 0 } text ? $" · {Flatten(text)}" : string.Empty;
        var duration = tool.Duration is { } elapsed ? $" · {(long)elapsed.TotalMilliseconds} ms" : string.Empty;
        return $"{Label("tool")} {tool.ToolName} · {status}{summary}{duration}";
    }

    private static string Approve(ApprovalItem approval) =>
        $"{Label("approval")} {approval.ToolName} · {Flatten(approval.Summary)} · {approval.Outcome!.Value.ToString().ToLowerInvariant()}";

    private static string Summary(SummaryItem summary)
    {
        var report = summary.Report;
        var tokens = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $" · {report.Usage.InputTokens?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"} in / {report.Usage.OutputTokens?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"} out");
        return $"{Label("turn")} {report.Outcome.ToString().ToLowerInvariant()} · {report.Iterations} iteration(s){tokens}";
    }

    private static string Label(string name) => $"{name}:";

    /// <summary>
    /// Collapses every whitespace run, newlines included, so one item stays one line.
    /// </summary>
    /// <param name="text">The item's text.</param>
    /// <returns>The text on one line.</returns>
    private static string Flatten(string text)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text)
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
