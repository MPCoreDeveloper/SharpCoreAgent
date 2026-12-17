using System.Text;
using System.Text.Json;
using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// Prints the folded presenter items as one JSON object per line.
/// </summary>
/// <remarks>
/// A developer switch, not a feature: it exists so <c>TranscriptBuilder</c> can be read as data before a
/// renderer interprets it, and so a fixture can be taken from the fold rather than from a screenshot. It is
/// written by hand rather than by <c>JsonSerializer</c> because the items are a closed hierarchy and an
/// explicit writer says exactly which fields a reader may rely on — including that no colour, no width and no
/// layout leaks into the shape.
/// </remarks>
internal static class TranscriptDump
{
    /// <summary>
    /// Writes every item as a JSON line.
    /// </summary>
    /// <param name="items">The folded items, in order.</param>
    /// <param name="output">Where the lines go.</param>
    internal static void Write(IEnumerable<TranscriptItem> items, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(output);

        foreach (var item in items)
        {
            output.WriteLine(Line(item));
        }
    }

    /// <summary>
    /// Renders one item as a JSON object.
    /// </summary>
    /// <param name="item">The item to render.</param>
    /// <returns>The object, without its newline.</returns>
    internal static string Line(TranscriptItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();

            switch (item)
            {
                case UserMessageItem user:
                    writer.WriteString("type", "user_message");
                    writer.WriteString("text", user.Text);
                    WriteImages(writer, user.ImageNames);
                    break;

                case AssistantTextItem assistant:
                    writer.WriteString("type", "assistant_text");
                    writer.WriteString("text", assistant.Text);
                    break;

                case ThinkingItem thinking:
                    writer.WriteString("type", "thinking");
                    writer.WriteString("text", thinking.Text);
                    break;

                case ToolCallItem tool:
                    writer.WriteString("type", "tool_call");
                    writer.WriteString("callId", tool.CallId);
                    writer.WriteString("tool", tool.ToolName);
                    writer.WriteString("arguments", tool.ArgumentsJson);
                    writer.WriteString("output", tool.Output);
                    writer.WriteString("status", tool.Status.ToString());
                    if (tool.Summary is not null)
                    {
                        writer.WriteString("summary", tool.Summary);
                    }

                    if (tool.Duration is { } duration)
                    {
                        writer.WriteNumber("ms", (long)duration.TotalMilliseconds);
                    }

                    break;

                case ApprovalItem approval:
                    writer.WriteString("type", "approval");
                    writer.WriteString("id", approval.Id);
                    writer.WriteString("tool", approval.ToolName);
                    writer.WriteString("summary", approval.Summary);
                    writer.WriteString("outcome", approval.Outcome?.ToString() ?? "pending");
                    break;

                case NoticeItem notice:
                    writer.WriteString("type", "notice");
                    writer.WriteString("kind", notice.Kind.ToString());
                    writer.WriteString("text", notice.Text);
                    break;

                case SummaryItem summary:
                    writer.WriteString("type", "summary");
                    writer.WriteString("outcome", summary.Report.Outcome.ToString());
                    writer.WriteString("model", summary.Report.ModelId);
                    writer.WriteNumber("iterations", summary.Report.Iterations);
                    break;

                case ErrorItem error:
                    writer.WriteString("type", "error");
                    writer.WriteString("text", error.Text);
                    break;

                default:
                    // An item type added later still dumps: the point of the switch is to name the fields a
                    // reader may rely on, not to hide the ones nobody has taught it yet.
                    writer.WriteString("type", item.GetType().Name);
                    break;
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteImages(Utf8JsonWriter writer, IReadOnlyList<string> images)
    {
        if (images.Count == 0)
        {
            return;
        }

        writer.WriteStartArray("images");
        foreach (var image in images)
        {
            writer.WriteStringValue(image);
        }

        writer.WriteEndArray();
    }
}
