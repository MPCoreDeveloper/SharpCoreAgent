using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Conversation;
using SharpCoreAgent.Domain.Errors;
using SharpCoreAgent.Domain.Sessions;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The three slash commands that need more than the conversation: <c>/review</c> runs a turn, <c>/undo</c>
/// restores the checkpoint journal, and the resume listing reads the session store.
/// </summary>
/// <remarks>
/// They stayed in <c>ChatCommand</c> longer than the rest because each one needs something the loop does not
/// own — an agent, a journal, a directory — and the easy move would have been to leave them. They take their
/// writers now, so the three answers can be asserted without a console, which is what made the rest of the
/// extraction worth doing.
/// </remarks>
internal static class ConsoleSubsystems
{
    /// <summary>
    /// Runs <c>/review</c>: one read-only turn on the reviewer's model, inside this transcript.
    /// </summary>
    /// <param name="provider">The container the turn runs in.</param>
    /// <param name="cli">The parsed command line, for the index budget and the reviewer's model.</param>
    /// <param name="agent">The agent that runs the turn.</param>
    /// <param name="session">The conversation the review reads and appends to.</param>
    /// <param name="line">The command as typed, with the optional focus after it.</param>
    /// <param name="observer">Where the turn's events go.</param>
    /// <param name="scope">Supplies the turn's token.</param>
    /// <param name="theme">The palette the header is rendered with.</param>
    /// <param name="output">Where the index refresh's own lines go.</param>
    /// <param name="error">Where the review header goes.</param>
    /// <returns>The review's report.</returns>
    /// <remarks>
    /// The approval mode is read-only for the duration and put back afterwards, so a review cannot become an
    /// edit even when the session it inspects is allowed to write; the model is restored for the same reason.
    /// The mode itself is left alone: the reviewer has to be told what to look at, and a plan turn would hide
    /// every tool that produces evidence for a <c>/review</c> of an edit.
    /// </remarks>
    internal static async Task<AgentReport> RunReviewAsync(
        IServiceProvider provider,
        CliOptions cli,
        CodingAgent agent,
        AgentSession session,
        string line,
        IAgentObserver observer,
        CancellationScope scope,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        var command = ConsoleCommands.CommandOf(line);
        var focus = line.Length > command.Length ? line[(command.Length + 1)..].Trim() : string.Empty;
        var reviewer = AgentRoles.For(cli, AgentRole.Reviewer);
        var model = reviewer ?? session.ActiveModel;
        var approval = session.Approval;
        var active = session.ActiveModel;

        await ConsoleLoop.WriteErrorLineAsync(
            error,
            $"{theme.Dim("review:")} {theme.Strong(model.QualifiedName)} {theme.Dim("(read-only, in this transcript)")}",
            scope.ExitToken).ConfigureAwait(false);

        try
        {
            session.Approval = ApprovalMode.ReadOnly;
            if (reviewer is not null)
            {
                session.SwitchModel(reviewer);
            }

            return await ConsoleLoop.RunTurnAsync(provider, cli, agent, session, ReviewPrompt(focus), observer, scope, output)
                .ConfigureAwait(false);
        }
        finally
        {
            // Restored whatever happened: a review that failed, timed out or was cancelled is one look, not a
            // mode change, and the next prompt must come back on the model the developer chose.
            session.Approval = approval;
            session.SwitchModel(active);
        }
    }

    /// <summary>
    /// Builds the instruction a <c>/review</c> turn carries.
    /// </summary>
    /// <param name="focus">What the developer asked to concentrate on, or an empty string.</param>
    /// <returns>The shipped review rule, followed by the focus when one was given.</returns>
    internal static string ReviewPrompt(string focus) => focus.Length == 0
        ? PromptLibrary.ReviewInstruction
        : string.Concat(PromptLibrary.ReviewInstruction, "\n\nFocus: ", focus);

    /// <summary>
    /// Lists the workspace's saved transcripts, newest first, without opening a model or asking for a credential.
    /// </summary>
    /// <param name="root">The workspace root.</param>
    /// <param name="store">The session store that validates and reads each document.</param>
    /// <param name="cancellationToken">Cancels a read.</param>
    /// <param name="output">Where the listing goes.</param>
    /// <param name="error">Where a directory that cannot be read is reported.</param>
    /// <returns>Zero for a listing, or the session-I/O code when the directory cannot be read.</returns>
    internal static async Task<int> ListSessionsAsync(
        string root,
        ISessionStore store,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(root, ".sharpcoreagent", "sessions");
        var display = Path.GetRelativePath(root, directory).Replace('\\', '/');
        if (!Directory.Exists(directory))
        {
            await output.WriteLineAsync($"no saved sessions in {display}".AsMemory(), cancellationToken)
                .ConfigureAwait(false);
            return ExitCodes.Success;
        }

        string[] files;
        try
        {
            files = [.. Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await error.WriteLineAsync(
                $"error: could not list '{directory}': {ex.Message}".AsMemory(),
                cancellationToken).ConfigureAwait(false);
            return ExitCodes.SessionIo;
        }

        if (files.Length == 0)
        {
            await output.WriteLineAsync($"no saved sessions in {display}".AsMemory(), cancellationToken)
                .ConfigureAwait(false);
            return ExitCodes.Success;
        }

        var listings = new List<(string Path, SessionSnapshot? Snapshot)>();
        foreach (var file in files)
        {
            try
            {
                listings.Add((file, await store.LoadAsync(file, cancellationToken).ConfigureAwait(false)));
            }
            catch (Exception ex) when (ex is SessionFormatException or IOException or UnauthorizedAccessException)
            {
                listings.Add((file, null));
            }
        }

        foreach (var (path, snapshot) in listings
            .OrderByDescending(entry => entry.Snapshot?.UpdatedAtUtc ?? DateTimeOffset.MinValue)
            .ThenBy(entry => entry.Path, StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (snapshot is null)
            {
                await output.WriteLineAsync($"  unreadable  {relative}".AsMemory(), cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            var updated = snapshot.UpdatedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            await output.WriteLineAsync(
                $"  {updated}  {snapshot.Messages.Count,3} message(s)  {snapshot.Provider}/{snapshot.ModelId}  {relative}"
                    .AsMemory(),
                cancellationToken).ConfigureAwait(false);
        }

        await output.WriteLineAsync(
            $"{listings.Count} saved session(s) in {display}".AsMemory(),
            cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(
            "resume one with: sharpcoreagent chat --resume <path>".AsMemory(),
            cancellationToken).ConfigureAwait(false);
        return ExitCodes.Success;
    }

    /// <summary>
    /// Runs <c>/undo</c>: restore the agent's file changes from the most recent turn.
    /// </summary>
    /// <param name="checkpoints">The journal that owns the snapshots.</param>
    /// <param name="session">The conversation; a successful or partial undo adds a note the next request carries.</param>
    /// <param name="theme">The palette the result is rendered with.</param>
    /// <param name="output">Where the summary and the restored paths go.</param>
    /// <param name="error">Where the files that were left alone are reported.</param>
    /// <remarks>
    /// A turn whose file changed after it ended is left untouched rather than overwritten. The checkpoint stays in the
    /// journal when any file fails, so the developer can resolve the reason and run <c>/undo</c> again; files that were
    /// already restored are remembered and skipped.
    /// </remarks>
    internal static void Undo(
        ITurnCheckpointJournal checkpoints,
        AgentSession session,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        var undo = checkpoints.UndoLast();
        if (!undo.HadCheckpoint)
        {
            output.WriteLine(theme.Dim("undo: nothing to undo; no completed turn in this process changed a file"));
            return;
        }

        var changed = undo.Restored.Count + undo.Removed.Count;
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"undo: restored {undo.Restored.Count} file(s), removed {undo.Removed.Count} created file(s)");
        output.WriteLine(undo.Failures.Count == 0
            ? summary
            : string.Concat(summary, theme.Dim($" · {undo.Failures.Count} file(s) left alone; the checkpoint is kept")));

        var shown = 0;
        foreach (var path in undo.Restored)
        {
            if (shown++ == 20)
            {
                output.WriteLine(theme.Dim("  … more files restored"));
                break;
            }

            output.WriteLine($"  {theme.Dim("restored")} {theme.Path(path)}");
        }

        foreach (var path in undo.Removed)
        {
            if (shown++ == 20)
            {
                output.WriteLine(theme.Dim("  … more files removed"));
                break;
            }

            output.WriteLine($"  {theme.Dim("removed ")} {theme.Path(path)}");
        }

        foreach (var failure in undo.Failures.Take(20))
        {
            error.WriteLine($"  {theme.Warning("!")} {theme.Path(failure.Path)}: {failure.Reason}");
        }

        if (undo.Failures.Count > 20)
        {
            error.WriteLine(theme.Dim($"  … {undo.Failures.Count - 20} more failure(s)"));
        }

        if (changed > 0)
        {
            session.Add(ChatMessage.User(
                "Developer note: /undo restored the file changes from the previous turn. Do not assume those edits still exist; re-read a file before changing it. Changes made by shell or MCP tools are not covered."));
        }
    }
}
