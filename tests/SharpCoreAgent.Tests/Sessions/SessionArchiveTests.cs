using SharpCoreAgent.Cli;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Conversation;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Sessions;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Sessions;

/// <summary>
/// The archive reader behind <c>GET /api/sessions</c>: the sessions are the files the tool already writes, so the
/// tests pin the three things a list can get wrong — the order, the title, and what a broken file does.
/// </summary>
public sealed class SessionArchiveTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnEmptyWorkspaceListsNothing()
    {
        using var directory = TempDirectory.Create();

        var sessions = await SessionArchive.ListAsync(
            new JsonFileSessionStore(),
            directory.Path,
            TestContext.Current.CancellationToken);

        Assert.Empty(sessions);
    }

    [Fact]
    public async Task TheNewestSessionComesFirstAndCarriesItsFirstPrompt()
    {
        using var directory = TempDirectory.Create();

        await SaveAsync(directory.Path, "older", Start, Start.AddMinutes(1), "the first thing I asked");
        await SaveAsync(directory.Path, "newer", Start.AddMinutes(5), Start.AddMinutes(6), "the second thing");

        var sessions = await SessionArchive.ListAsync(
            new JsonFileSessionStore(),
            directory.Path,
            TestContext.Current.CancellationToken);

        Assert.Equal(["newer", "older"], sessions.Select(session => session.Id));
        Assert.Equal("the second thing", sessions[0].Title);
        Assert.Equal("deepseek:deepseek-chat", sessions[0].Model);
        Assert.Equal(2, sessions[0].Messages);
    }

    [Fact]
    public async Task ALongPromptIsClippedAndFlattenedToOneLine()
    {
        using var directory = TempDirectory.Create();
        var prompt = "line one\nline two " + new string('x', 120);

        await SaveAsync(directory.Path, "long", Start, Start, prompt);

        var sessions = await SessionArchive.ListAsync(
            new JsonFileSessionStore(),
            directory.Path,
            TestContext.Current.CancellationToken);

        var title = Assert.Single(sessions).Title;
        Assert.DoesNotContain('\n', title);
        Assert.EndsWith("...", title, StringComparison.Ordinal);
        Assert.True(title.Length <= 83, title);
    }

    [Fact]
    public async Task AFileThatWillNotParseIsSkippedRatherThanHidingTheRest()
    {
        using var directory = TempDirectory.Create();
        await SaveAsync(directory.Path, "good", Start, Start, "a real prompt");

        var folder = SessionArchive.Folder(directory.Path);
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(folder, "broken.json"),
            "{ \"version\": 1, ",
            TestContext.Current.CancellationToken);

        var sessions = await SessionArchive.ListAsync(
            new JsonFileSessionStore(),
            directory.Path,
            TestContext.Current.CancellationToken);

        Assert.Equal("good", Assert.Single(sessions).Id);
    }

    [Fact]
    public async Task ASessionWithoutAUserMessageStillGetsATitle()
    {
        using var directory = TempDirectory.Create();
        var path = System.IO.Path.Combine(SessionArchive.Folder(directory.Path), "silent.json");
        var snapshot = new SessionSnapshot(
            directory.Path,
            "deepseek",
            "deepseek-chat",
            ApprovalMode.Ask,
            Start,
            Start,
            [ChatMessage.System("rules")],
            []);

        await new JsonFileSessionStore().SaveAsync(snapshot, path, TestContext.Current.CancellationToken);

        var sessions = await SessionArchive.ListAsync(
            new JsonFileSessionStore(),
            directory.Path,
            TestContext.Current.CancellationToken);

        Assert.Equal("(no prompt)", Assert.Single(sessions).Title);
    }

    private static Task SaveAsync(
        string workspace,
        string id,
        DateTimeOffset created,
        DateTimeOffset updated,
        string prompt) =>
        new JsonFileSessionStore().SaveAsync(
            new SessionSnapshot(
                workspace,
                "deepseek",
                "deepseek-chat",
                ApprovalMode.Ask,
                created,
                updated,
                [ChatMessage.System("rules"), ChatMessage.User(prompt)],
                []),
            System.IO.Path.Combine(SessionArchive.Folder(workspace), id + ".json"),
            CancellationToken.None);

    [Fact]
    public void TheWireNamesArePinnedSoAClientCannotGuessWrong()
    {
        var summary = new SessionSummary(
            "20261220T070000Z",
            "a prompt",
            "deepseek:deepseek-chat",
            2,
            Start,
            Start.AddMinutes(1));

        var json = System.Text.Json.JsonSerializer.Serialize(summary);

        Assert.Contains("\"id\"", json, StringComparison.Ordinal);
        Assert.Contains("\"title\"", json, StringComparison.Ordinal);
        Assert.Contains("\"messages\"", json, StringComparison.Ordinal);
        Assert.Contains("\"updatedAtUtc\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Id\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDetailKeepsTheRolesApartAndNamesTheTools()
    {
        var snapshot = new SessionSnapshot(
            "/ws",
            "deepseek",
            "deepseek-chat",
            ApprovalMode.Ask,
            Start,
            Start.AddMinutes(2),
            [
                ChatMessage.System("rules"),
                ChatMessage.User("read the file"),
                new ChatMessage
                {
                    Role = ChatRole.Assistant,
                    Content = "on it",
                    ToolCalls = [new ToolCall("c1", "read_file", """{"path":"a.cs"}""")],
                },
                new ChatMessage { Role = ChatRole.Tool, ToolName = "read_file", ToolCallId = "c1", Content = "contents" },
                new ChatMessage { Role = ChatRole.Tool, ToolName = "read_file", ToolCallId = "c2", Content = "missing", IsError = true },
            ],
            []);

        var detail = SessionArchive.ToDetail("20261220T070000Z", snapshot);

        Assert.Equal("20261220T070000Z", detail.Id);
        Assert.Equal("read the file", detail.Title);
        Assert.Equal("deepseek:deepseek-chat", detail.Model);
        Assert.Equal(5, detail.Messages.Count);
        Assert.Equal("system", detail.Messages[0].Role);
        Assert.Equal("user", detail.Messages[1].Role);
        Assert.Equal("assistant", detail.Messages[2].Role);
        Assert.Equal("read_file", detail.Messages[2].Tool);
        Assert.Equal("""{"path":"a.cs"}""", detail.Messages[2].Arguments);
        Assert.Equal("read_file", detail.Messages[3].Tool);
        Assert.Null(detail.Messages[3].Arguments);
        Assert.True(detail.Messages[4].IsError);
    }

    [Fact]
    public void TheDetailWireNamesArePinnedToo()
    {
        var detail = SessionArchive.ToDetail(
            "20261220T070000Z",
            new SessionSnapshot(
                "/ws",
                "deepseek",
                "deepseek-chat",
                ApprovalMode.Ask,
                Start,
                Start,
                [ChatMessage.User("hi")],
                []));

        var json = System.Text.Json.JsonSerializer.Serialize(detail);

        Assert.Contains("\"id\"", json, StringComparison.Ordinal);
        Assert.Contains("\"title\"", json, StringComparison.Ordinal);
        Assert.Contains("\"messages\"", json, StringComparison.Ordinal);
        Assert.Contains("\"role\"", json, StringComparison.Ordinal);
        Assert.Contains("\"isError\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Messages\"", json, StringComparison.Ordinal);
    }

    /// <summary>A directory that deletes itself, so a failed assertion leaves no workspace behind.</summary>
    private sealed class TempDirectory : IDisposable
    {
        private TempDirectory(string path) => Path = path;

        public string Path { get; }

        public static TempDirectory Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sca-archive-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TempDirectory(path);
        }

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
