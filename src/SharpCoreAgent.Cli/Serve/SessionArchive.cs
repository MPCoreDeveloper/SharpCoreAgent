using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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
