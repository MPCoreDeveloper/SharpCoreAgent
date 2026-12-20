using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpCoreAgent.Domain.Conversation;
using SharpCoreAgent.Domain.Errors;
using SharpCoreAgent.Domain.Sessions;

namespace SharpCoreAgent.Cli;

/// <summary>One stored session, as a list shows it: enough to recognise the task without loading its transcript.</summary>
/// <param name="Id">The file's name without its extension, which is the session's timestamp.</param>
/// <param name="Title">The first thing the developer asked, on one line and clipped.</param>
/// <param name="Model">The <c>provider:model</c> that served it.</param>
/// <param name="Messages">How many messages the transcript holds.</param>
/// <param name="CreatedAtUtc">When the session started.</param>
/// <param name="UpdatedAtUtc">When it was last written.</param>
/// <remarks>
/// The names are pinned with attributes rather than left to a serializer option: this record is the wire shape of
/// <c>GET /api/sessions</c>, and a client that has to guess whether the field is <c>Id</c> or <c>id</c> is a client
/// that breaks on a refactor nobody thought was breaking.
/// </remarks>
internal sealed record SessionSummary(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] int Messages,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc);

/// <summary>One message of a stored session, as a viewer needs it.</summary>
/// <param name="Role">The role, as the word the transcript shows: user, assistant, tool or system.</param>
/// <param name="Text">The message body.</param>
/// <param name="Tool">The tool a tool message answers, or a comma-separated list of the tools an assistant asked for.</param>
/// <param name="Arguments">The raw arguments of the assistant's tool calls, when it made them.</param>
/// <param name="IsError">Whether a tool message reports a failure or refusal.</param>
internal sealed record SessionMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("tool")] string? Tool,
    [property: JsonPropertyName("arguments")] string? Arguments,
    [property: JsonPropertyName("isError")] bool IsError);

/// <summary>One stored session, whole: what a viewer renders when a task is opened.</summary>
/// <param name="Id">The file's name without its extension.</param>
/// <param name="Title">The session's title.</param>
/// <param name="Model">The <c>provider:model</c> that served it.</param>
/// <param name="CreatedAtUtc">When the session started.</param>
/// <param name="UpdatedAtUtc">When it was last written.</param>
/// <param name="Messages">The transcript, in order, with the system prompt still first.</param>
internal sealed record SessionDetail(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc,
    [property: JsonPropertyName("messages")] IReadOnlyList<SessionMessage> Messages);

/// <summary>
/// Reads the session archive the CLI already writes, so a list of tasks is a fact rather than a new store.
/// </summary>
/// <remarks>
/// <c>chat</c>, <c>run</c> and <c>serve</c> have saved a snapshot per session to
/// <c>.sharpcoreagent/sessions</c> since the first round; there is nothing to add to the format, only a reader. This
/// type is that reader, and it is the only place that knows the folder and the projection, so the panel endpoint and
/// a later <c>history</c> command cannot disagree about either. A file that will not parse is skipped rather than
/// failing the list: a corrupt session must not hide the other forty.
/// </remarks>
internal static class SessionArchive
{
    private const int TitleLength = 80;

    /// <summary>The path of one session file.</summary>
    /// <param name="workspaceRoot">The workspace root.</param>
    /// <param name="id">The session id, which is the file's name without its extension.</param>
    /// <returns>The absolute path, whether or not the file exists.</returns>
    public static string PathOf(string workspaceRoot, string id) =>
        Path.Combine(Folder(workspaceRoot), id + ".json");

    /// <summary>Projects a stored session into what a viewer needs: roles, text and the tools that ran.</summary>
    /// <param name="id">The session id.</param>
    /// <param name="snapshot">The stored session.</param>
    /// <returns>The detail, with the system prompt as its first message.</returns>
    /// <remarks>
    /// The projection keeps the roles apart rather than flattening to text, because a viewer draws a tool result
    /// differently from an answer and losing that here would force it to re-parse the Markdown the command prints.
    /// An assistant message with tool calls becomes one message whose <c>tool</c> is the names and whose
    /// <c>arguments</c> is the raw JSON: several calls in one message are one turn of the model, and splitting them
    /// would invent a message the session does not have.
    /// </remarks>
    public static SessionDetail ToDetail(string id, SessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var messages = new List<SessionMessage>(snapshot.Messages.Count);
        foreach (var message in snapshot.Messages)
        {
            messages.Add(new SessionMessage(
                message.Role.ToString().ToLowerInvariant(),
                message.Content,
                message.HasToolCalls
                    ? string.Join(", ", message.ToolCalls.Select(call => call.Name))
                    : message.ToolName,
                message.HasToolCalls
                    ? string.Join(Environment.NewLine, message.ToolCalls.Select(call => call.ArgumentsJson))
                    : null,
                message.IsError));
        }

        return new SessionDetail(
            id,
            Title(snapshot),
            string.Create(CultureInfo.InvariantCulture, $"{snapshot.Provider}:{snapshot.ModelId}"),
            snapshot.CreatedAtUtc,
            snapshot.UpdatedAtUtc,
            messages);
    }

    /// <summary>The folder a workspace's sessions live in.</summary>
    /// <param name="workspaceRoot">The workspace root.</param>
    /// <returns>The absolute path of the sessions folder.</returns>
    public static string Folder(string workspaceRoot) =>
        Path.Combine(workspaceRoot, ".sharpcoreagent", "sessions");

    /// <summary>Lists the stored sessions, most recently written first.</summary>
    /// <param name="store">The store that reads one session file.</param>
    /// <param name="workspaceRoot">The workspace root.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The summaries, newest first; empty when nothing is stored.</returns>
    public static async Task<IReadOnlyList<SessionSummary>> ListAsync(
        ISessionStore store,
        string workspaceRoot,
        CancellationToken cancellationToken)
    {
        var folder = Folder(workspaceRoot);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var summaries = new List<SessionSummary>();
        foreach (var path in Directory.EnumerateFiles(folder, "*.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var snapshot = await store.LoadAsync(path, cancellationToken).ConfigureAwait(false);
                summaries.Add(new SessionSummary(
                    Path.GetFileNameWithoutExtension(path),
                    Title(snapshot),
                    string.Create(CultureInfo.InvariantCulture, $"{snapshot.Provider}:{snapshot.ModelId}"),
                    snapshot.Messages.Count,
                    snapshot.CreatedAtUtc,
                    snapshot.UpdatedAtUtc));
            }
            catch (Exception ex) when (ex is IOException or JsonException or SessionFormatException)
            {
                // Another tool wrote it, or a killed process left it half written. The store wraps a broken file in
                // SessionFormatException, which is the one this catch exists for: one unreadable session is not a
                // reason to hide the rest of the archive.
            }
        }

        return [.. summaries.OrderByDescending(summary => summary.UpdatedAtUtc)];
    }

    /// <summary>Renders one stored transcript as a Markdown document.</summary>
    /// <param name="snapshot">The session.</param>
    /// <returns>The transcript, one heading per message and a bullet per tool call.</returns>
    /// <remarks>
    /// Markdown rather than the terminal's styling because this output is for a file, an issue or a review: the
    /// system prompt is named and skipped — it is the agent's operating rules, not the session — and every tool
    /// result keeps the name that produced it, so a reader can follow what was asked and what came back.
    /// </remarks>
    public static string Render(SessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var text = new StringBuilder();
        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"# {Title(snapshot)}"))
            .AppendLine()
            .AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{snapshot.Provider}:{snapshot.ModelId} - started {snapshot.CreatedAtUtc:u} - {snapshot.Messages.Count} message(s)"))
            .AppendLine();

        foreach (var message in snapshot.Messages)
        {
            switch (message.Role)
            {
                case ChatRole.System:
                    text.AppendLine("## system (not shown)");
                    break;

                case ChatRole.User:
                    text.AppendLine("## you").AppendLine().AppendLine(message.Content);
                    break;

                case ChatRole.Assistant:
                    text.AppendLine("## agent").AppendLine().AppendLine(message.Content);

                    foreach (var call in message.ToolCalls)
                    {
                        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- tool: `{call.Name}` {call.ArgumentsJson}"));
                    }

                    break;

                case ChatRole.Tool:
                    text.AppendLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"## {message.ToolName ?? "tool"}{(message.IsError ? " (failed)" : string.Empty)}"))
                        .AppendLine()
                        .AppendLine(message.Content);
                    break;

                default:
                    break;
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    /// <summary>The session's title: the developer's first instruction, on one line.</summary>
    /// <param name="snapshot">The session.</param>
    /// <returns>The title, or a placeholder when the session holds no user message.</returns>
    private static string Title(SessionSnapshot snapshot)
    {
        foreach (var message in snapshot.Messages)
        {
            if (message.Role != SharpCoreAgent.Domain.Conversation.ChatRole.User || message.Content.Length == 0)
            {
                continue;
            }

            var line = message.Content.ReplaceLineEndings(" ").Trim();
            return line.Length <= TitleLength ? line : line[..TitleLength] + "...";
        }

        return "(no prompt)";
    }
}
