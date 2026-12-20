using System.Globalization;
using System.Text.Json;

namespace SharpCoreAgent.Desktop;

/// <summary>What one transcript row is, so the window never parses JSON itself.</summary>
internal enum RowKind
{
    /// <summary>A turn is starting; the model is the row's text.</summary>
    TurnStarted,

    /// <summary>A thinking delta, to be appended to the current thinking block.</summary>
    Thinking,

    /// <summary>An answer delta, to be appended to the current answer block.</summary>
    Assistant,

    /// <summary>A tool call has started.</summary>
    Tool,

    /// <summary>Output from a running tool, appended to that call's block.</summary>
    ToolOutput,

    /// <summary>A tool call finished well.</summary>
    ToolSucceeded,

    /// <summary>A tool call failed or was refused.</summary>
    ToolFailed,

    /// <summary>The turn's closing report.</summary>
    Report,

    /// <summary>A note from the agent.</summary>
    Notice,

    /// <summary>An error.</summary>
    Error,

    /// <summary>A move to the fallback model, or another warning.</summary>
    Warning,

    /// <summary>A destructive tool is waiting for an answer.</summary>
    ApprovalRequested,

    /// <summary>That question was answered.</summary>
    ApprovalResolved,
}

/// <summary>One row the window draws, and the parts of it a dialog needs.</summary>
/// <param name="Kind">What the row is.</param>
/// <param name="Text">What it says.</param>
/// <param name="CallId">The tool call it belongs to, when it belongs to one.</param>
/// <param name="ApprovalId">The approval it names, when it names one.</param>
/// <param name="Preview">The change an approval would make, when the tool offered one.</param>
internal sealed record FrameRow(
    RowKind Kind,
    string Text,
    string? CallId = null,
    long? ApprovalId = null,
    string? Preview = null,
    Change? Change = null);


/// <summary>
/// Turns one server-sent-event frame into the rows the window draws.
/// </summary>
/// <remarks>
/// This is the whole JSON-to-text decision, kept out of the window so it can be tested without a display: both
/// defects phase A found at runtime - <c>JsonElement.TryGetInt64</c> throwing on <c>"files":[]</c>, and an
/// unknown frame ending the stream - live here, and both have a case in <c>SharpCoreAgent.Desktop.Tests</c>. A
/// frame that is not JSON, and a frame whose type this build does not know, are shown as they arrived rather
/// than dropped.
/// </remarks>
internal static class TranscriptFrames
{
    /// <summary>Reads a frame into zero or more rows, in the order they should appear.</summary>
    /// <param name="frame">The JSON line <c>GET /api/events</c> sent, without the SSE envelope.</param>
    /// <returns>The rows; never empty, and never an exception.</returns>
    public static IReadOnlyList<FrameRow> Read(string frame)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(frame);
        }
        catch (JsonException)
        {
            return [new FrameRow(RowKind.Notice, frame)];
        }

        using (document)
        {
            var root = document.RootElement;
            return Text(root, "type") switch
            {
                "turn_started" => [new FrameRow(RowKind.TurnStarted, Text(root, "model") ?? "?")],
                "thinking_delta" => [new FrameRow(RowKind.Thinking, Text(root, "text") ?? string.Empty)],
                "text_delta" => [new FrameRow(RowKind.Assistant, Text(root, "text") ?? string.Empty)],
                "tool_started" => [Started(root)],
                "tool_output" => [new FrameRow(RowKind.ToolOutput, Text(root, "text") ?? string.Empty, Text(root, "callId"))],
                "tool_finished" => [Finished(root)],
                "notice" => [new FrameRow(RowKind.Notice, Text(root, "message") ?? string.Empty)],
                "error" => [new FrameRow(RowKind.Error, Text(root, "message") ?? "error")],
                "report" => [new FrameRow(RowKind.Report, Report(root))],
                "approval_requested" => [Approval(root)],
                "approval_resolved" => [new FrameRow(RowKind.ApprovalResolved, Text(root, "decision") ?? "answered")],
                "fallback" => [new FrameRow(RowKind.Warning, $"fallback: {Text(root, "from")} -> {Text(root, "to")} ({Text(root, "reason")})")],
                "context_compacted" => [Compacted(root)],
                _ => [new FrameRow(RowKind.Notice, frame)],
            };
        }
    }

    private static FrameRow Started(JsonElement root)
    {
        var tool = Text(root, "tool");
        var arguments = root.TryGetProperty("arguments", out var value) ? value : default;

        return new FrameRow(
            RowKind.Tool,
            $"* {tool} {Arguments(root)}",
            Text(root, "callId"),
            Change: Changes.Read(tool, arguments));
    }

    private static FrameRow Finished(JsonElement root)
    {
        var ok = IsTrue(root, "ok");
        return new FrameRow(
            ok ? RowKind.ToolSucceeded : RowKind.ToolFailed,
            $"  {(ok ? "ok" : "failed")} - {Text(root, "summary")}",
            Text(root, "callId"));
    }

    private static FrameRow Approval(JsonElement root) =>
        new(
            RowKind.ApprovalRequested,
            $"allow {Text(root, "tool")}?   {Text(root, "summary")}",
            Text(root, "callId"),
            root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value)
                ? value
                : null,
            Text(root, "preview"));

    private static FrameRow Compacted(JsonElement root) =>
        new(RowKind.Notice, $"context compacted: {Number(root, "dropped")} dropped, {Number(root, "kept")} kept");

    /// <summary>The one-line closing report: outcome, iterations, tokens, files and commands.</summary>
    /// <param name="root">The <c>report</c> frame.</param>
    /// <returns>The line the transcript shows.</returns>
    private static string Report(JsonElement root) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"done: {Text(root, "outcome") ?? "?"} - {Number(root, "iterations")} iteration(s), {Number(root, "inputTokens"):N0} in / {Number(root, "outputTokens"):N0} out, {Number(root, "files")} file(s), {Number(root, "commands")} command(s)");


    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Reads a number, a count of array elements, or a numeric string.
    /// </summary>
    /// <remarks>
    /// <c>JsonElement.TryGetInt64</c> throws when the element is not a number - a <c>report</c> frame sends
    /// <c>files</c> and <c>commands</c> as arrays - so the kind is checked first. Getting this wrong once ended
    /// the event stream on every finished turn.
    /// </remarks>
    /// <param name="root">The frame.</param>
    /// <param name="name">The property.</param>
    /// <returns>The number, the array length, or zero.</returns>
    private static long Number(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return 0;
        }

                return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var number) ? number : 0,
            JsonValueKind.Array => value.GetArrayLength(),
            JsonValueKind.String => long.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0,
        };
    }

    private static string Arguments(JsonElement root) =>
        root.TryGetProperty("arguments", out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText()
            : string.Empty;
}
