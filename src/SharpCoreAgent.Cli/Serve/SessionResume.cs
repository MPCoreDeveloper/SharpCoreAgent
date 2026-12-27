using System.Text.Json;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Errors;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Providers;

namespace SharpCoreAgent.Cli;

/// <summary>
/// Turns a stored session into the live one: the half of <c>chat --resume</c> that a window needs, with the refusal
/// cases spelled out instead of exiting the process.
/// </summary>
/// <remarks>
/// The pieces that decide the answer live here rather than inside <see cref="ServeCommand"/> because they are the
/// interesting ones — which model the conversation was on, whether this build can reach it, whether the snapshot belongs
/// to the workspace being served — and a lambda inside a command cannot be tested without starting a server.
/// <para>
/// Resuming does not change the workspace: <c>serve</c> is pinned to one root and its tools are confined to it, so a
/// snapshot recorded elsewhere is refused by name rather than quietly continued in a root its tool calls were never
/// allowed to touch.
/// </para>
/// </remarks>
internal sealed class SessionResume
{
    private readonly Workspace _workspace;
    private readonly ISessionStore _store;
    private readonly Func<ModelDescriptor, string?> _cannotServe;
    private readonly Action<AgentSession> _install;
    private readonly Func<ApprovalMode> _approval;
    private readonly AgentMode _mode;

    /// <summary>Initializes a new instance of the <see cref="SessionResume"/> class.</summary>
    /// <param name="workspace">The workspace being served, which is also the archive's root.</param>
    /// <param name="store">The store that reads one session file.</param>
    /// <param name="cannotServe">Returns why a model cannot be used here, or <see langword="null"/> when it can.</param>
    /// <param name="install">Makes the resumed session the live one.</param>
    /// <param name="mode">The plan/act mode the resumed conversation starts in.</param>
    /// <param name="approval">The approval mode in force now, which the resumed conversation keeps.</param>
    public SessionResume(
        Workspace workspace,
        ISessionStore store,
        Func<ModelDescriptor, string?> cannotServe,
        Action<AgentSession> install,
        AgentMode mode,
        Func<ApprovalMode>? approval = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(cannotServe);
        ArgumentNullException.ThrowIfNull(install);

        _workspace = workspace;
        _store = store;
        _cannotServe = cannotServe;
        _install = install;
        _mode = mode;
        _approval = approval ?? (static () => ApprovalMode.Ask);
    }

    /// <summary>
    /// Reads one stored session and, when it can be continued here, makes it the live conversation.
    /// </summary>
    /// <param name="id">The session id: the file's name without its extension.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What to answer: the transcript, a refusal with a reason, or nothing at all.</returns>
    public async Task<ResumeOutcome> ResumeAsync(string id, CancellationToken cancellationToken)
    {
        var path = SessionArchive.PathOf(_workspace.Root, id);
        if (!File.Exists(path))
        {
            return ResumeOutcome.Missing;
        }

        SessionSnapshot snapshot;
        try
        {
            snapshot = await _store.LoadAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or JsonException or SessionFormatException)
        {
            // The file is there and cannot be read: a different answer from "there is no such session", because the
            // developer can see it in the list.
            return ResumeOutcome.Refused($"session '{id}' cannot be read: {ex.Message}");
        }

        if (!SameWorkspace(snapshot.WorkspaceRoot))
        {
            return ResumeOutcome.Refused(
                $"session '{id}' belongs to {snapshot.WorkspaceRoot}, and this window is serving {_workspace.Root}");
        }

        // The file is the authority on the model, not the command line that started the server: continuing a transcript
        // on another model would change what the earlier messages meant.
        var model = ModelCatalog.DescriptorFor(snapshot.Provider, snapshot.ModelId);
        if (_cannotServe(model) is { } why)
        {
            return ResumeOutcome.Refused(why);
        }

        var resumed = AgentSession.FromSnapshot(snapshot, _workspace, model);
        resumed.Mode = _mode;

        // The approval mode is the one this process is in, not the one the file was written under. A session recorded
        // in `allow` must not re-arm that permission because it was resumed: an approval is a decision about a
        // conversation in progress, and the transcript is the part that is being continued, not the trust it ran with.
        resumed.Approval = _approval();
        _install(resumed);

        return ResumeOutcome.Resumed(SessionArchive.ToDetail(id, snapshot));
    }

    /// <summary>Compares the snapshot's root with the served one with slashes and case set aside.</summary>
    /// <param name="root">The root the snapshot records.</param>
    /// <returns><see langword="true"/> when they name the same directory.</returns>
    private bool SameWorkspace(string root) =>
        string.Equals(
            root.Replace('\\', '/').TrimEnd('/'),
            _workspace.Root.Replace('\\', '/').TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase);
}
