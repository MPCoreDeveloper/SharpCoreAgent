using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Conversation;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Sessions;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// Resuming a stored session from a window: the snapshot becomes the live conversation, or the caller is told why it
/// cannot.
/// </summary>
/// <remarks>
/// The cases that matter are the refusals, because the happy path is one call to code that already exists. A session
/// recorded in another workspace must not be continued in this one — the tools of this process are confined to the root
/// it was started on — and a session on a model this build cannot reach must say which model rather than fail on the
/// first turn. Both are the reason this type exists outside the command that wires it.
/// </remarks>
public sealed class SessionResumeTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AStoredSessionBecomesTheLiveOne()
    {
        using var directory = new TempDirectory();
        var workspace = Workspace.Create(directory.Path);
        var store = new JsonFileSessionStore();
        await SaveAsync(store, directory.Path, "20261220T090000Z");

        AgentSession? installed = null;
        var resume = new SessionResume(workspace, store, _ => null, session => installed = session, AgentMode.Plan);

        var outcome = await resume.ResumeAsync("20261220T090000Z", TestContext.Current.CancellationToken);

        Assert.False(outcome.IsMissing);
        Assert.Null(outcome.Error);
        Assert.NotNull(outcome.Detail);
        Assert.Equal("20261220T090000Z", outcome.Detail.Id);
        Assert.Equal(2, outcome.Detail.Messages.Count);

        // The window draws the answer; the server keeps talking to this session.
        Assert.NotNull(installed);
        Assert.Equal(2, installed.Messages.Count);
        Assert.Equal("deepseek:deepseek-chat", installed.ActiveModel.QualifiedName);
        Assert.True(installed.TokensSpent > 0);
        Assert.Equal(AgentMode.Plan, installed.Mode);
    }

    [Fact]
    public async Task AnIdThatIsNotInTheArchiveIsNotAnError()
    {
        using var directory = new TempDirectory();
        var resume = new SessionResume(
            Workspace.Create(directory.Path),
            new JsonFileSessionStore(),
            _ => null,
            _ => { },
            AgentMode.Act);

        var outcome = await resume.ResumeAsync("nope", TestContext.Current.CancellationToken);

        Assert.True(outcome.IsMissing);
        Assert.Null(outcome.Detail);
        Assert.Null(outcome.Error);
    }

    [Fact]
    public async Task ASessionFromAnotherWorkspaceIsRefusedByName()
    {
        using var recorded = new TempDirectory();
        using var served = new TempDirectory();
        var store = new JsonFileSessionStore();
        await SaveAsync(store, recorded.Path, "20261220T090000Z");

        // Copy the file into the served workspace's archive, so the id exists here while the root inside it does not.
        Directory.CreateDirectory(SessionArchive.Folder(served.Path));
        File.Copy(
            SessionArchive.PathOf(recorded.Path, "20261220T090000Z"),
            SessionArchive.PathOf(served.Path, "20261220T090000Z"));

        var installed = false;
        var resume = new SessionResume(
            Workspace.Create(served.Path),
            store,
            _ => null,
            _ => installed = true,
            AgentMode.Act);

        var outcome = await resume.ResumeAsync("20261220T090000Z", TestContext.Current.CancellationToken);

        Assert.False(outcome.IsMissing);
        Assert.Null(outcome.Detail);
        Assert.Contains("belongs to", outcome.Error, StringComparison.Ordinal);
        Assert.Contains(recorded.Path, outcome.Error, StringComparison.Ordinal);
        Assert.False(installed);
    }

    [Fact]
    public async Task AnUnreachableModelIsRefusedWithTheReason()
    {
        using var directory = new TempDirectory();
        var store = new JsonFileSessionStore();
        await SaveAsync(store, directory.Path, "20261220T090000Z");

        var installed = false;
        var resume = new SessionResume(
            Workspace.Create(directory.Path),
            store,
            model => $"DEEPSEEK_API_KEY is not set for {model.QualifiedName}",
            _ => installed = true,
            AgentMode.Act);

        var outcome = await resume.ResumeAsync("20261220T090000Z", TestContext.Current.CancellationToken);

        Assert.False(outcome.IsMissing);
        Assert.Null(outcome.Detail);
        Assert.Contains("DEEPSEEK_API_KEY", outcome.Error, StringComparison.Ordinal);
        Assert.False(installed);
    }

    [Fact]
    public async Task AFileThatWillNotParseIsRefusedRatherThanThrown()
    {
        using var directory = new TempDirectory();
        Directory.CreateDirectory(SessionArchive.Folder(directory.Path));
        await File.WriteAllTextAsync(
            SessionArchive.PathOf(directory.Path, "broken"),
            "{ not a session",
            TestContext.Current.CancellationToken);

        var resume = new SessionResume(
            Workspace.Create(directory.Path),
            new JsonFileSessionStore(),
            _ => null,
            _ => { },
            AgentMode.Act);

        var outcome = await resume.ResumeAsync("broken", TestContext.Current.CancellationToken);

        Assert.False(outcome.IsMissing);
        Assert.Null(outcome.Detail);
        Assert.Contains("cannot be read", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AResumedSessionKeepsTheApprovalModeThisProcessIsIn()
    {
        using var directory = new TempDirectory();
        var store = new JsonFileSessionStore();

        // Recorded while the developer had said "allow": resuming must not re-arm that, because the file is a
        // transcript and not a standing permission.
        await SaveAsync(store, directory.Path, "20261220T090000Z", ApprovalMode.AllowAll);

        AgentSession? installed = null;
        var resume = new SessionResume(
            Workspace.Create(directory.Path),
            store,
            _ => null,
            session => installed = session,
            AgentMode.Act,
            () => ApprovalMode.Ask);

        var outcome = await resume.ResumeAsync("20261220T090000Z", TestContext.Current.CancellationToken);

        Assert.NotNull(outcome.Detail);
        Assert.NotNull(installed);
        Assert.Equal(ApprovalMode.Ask, installed.Approval);

        // The tool-level approvals the file cannot carry stay empty for the same reason.
        Assert.Empty(installed.ApprovedTools);
    }

    /// <summary>Writes one session file, the way the tool does when it saves a conversation.</summary>
    private static async Task SaveAsync(
        ISessionStore store,
        string folder,
        string id,
        ApprovalMode approval = ApprovalMode.Ask)
    {
        var snapshot = new SessionSnapshot(
            folder,
            "deepseek",
            "deepseek-chat",
            approval,
            Start,
            Start.AddMinutes(3),
            [ChatMessage.User("read the file"), ChatMessage.Assistant("done")],
            [new ModelUsage("deepseek:deepseek-chat", 120, 30, 1)]);

        var path = SessionArchive.PathOf(folder, id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await store.SaveAsync(snapshot, path, TestContext.Current.CancellationToken);
    }

    /// <summary>A directory that deletes itself, so a failed assertion leaves no workspace behind.</summary>
    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sca-resume-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
            }
            catch (IOException)
            {
                // A locked file on a slow disk is not worth failing a green test over.
            }
        }
    }
}
