using SharpCoreAgent.Cli;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Conversation;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Sessions;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The <c>history</c> command: three verbs over the archive the tool already writes.
/// </summary>
/// <remarks>
/// Two halves, and the split matters. Parsing is a pure function and pins the refusals — no id, an unknown verb, a
/// second id. Running it is a temp workspace with one session in it, which pins what a developer reads: the id, the
/// title, and the exit code when the id is not there (2, with the folder named, because the usual mistake is the
/// wrong workspace).
/// </remarks>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class HistoryCommandTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void HistoryAloneLists()
    {
        var options = CliOptions.Parse(["history"], NoEnvironment);

        Assert.Equal(CliCommand.History, options.Command);
        Assert.Equal(HistoryAction.List, options.HistoryAction);
        Assert.Null(options.HistoryId);
    }

    [Fact]
    public void ShowAndExportTakeOneId()
    {
        var show = CliOptions.Parse(["history", "show", "20261220T070000Z"], NoEnvironment);
        var export = CliOptions.Parse(["history", "export", "20261220T070000Z"], NoEnvironment);

        Assert.Equal(HistoryAction.Show, show.HistoryAction);
        Assert.Equal("20261220T070000Z", show.HistoryId);
        Assert.Equal(HistoryAction.Export, export.HistoryAction);
        Assert.Equal("20261220T070000Z", export.HistoryId);
    }

    [Fact]
    public void ShowWithoutAnIdIsAUsageError()
    {
        var refusal = Assert.Throws<CliUsageException>(() => CliOptions.Parse(["history", "show"], NoEnvironment));

        Assert.Contains("needs a session id", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownVerbIsAUsageError()
    {
        var refusal = Assert.Throws<CliUsageException>(() => CliOptions.Parse(["history", "delete", "x"], NoEnvironment));

        Assert.Contains("history does not take 'delete'", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoIdsAreRefusedRatherThanIgnored()
    {
        var refusal = Assert.Throws<CliUsageException>(
            () => CliOptions.Parse(["history", "show", "a", "b"], NoEnvironment));

        Assert.Contains("takes one session id", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListingNamesTheSessionAndItsFirstPrompt()
    {
        using var workspace = TempWorkspace.Create();
        await SaveAsync(workspace.Path, "20261220T070000Z", "change the greeting");

        var options = CliOptions.Parse(["history", "--workspace", workspace.Path], NoEnvironment);
        var output = new StringWriter();
        var errors = new StringWriter();

        var exit = await HistoryCommand.ExecuteAsync(options, output, errors, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exit);
        var line = Assert.Single(output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("20261220T070000Z", line, StringComparison.Ordinal);
        Assert.Contains("change the greeting", line, StringComparison.Ordinal);
        Assert.Contains("deepseek:deepseek-chat", line, StringComparison.Ordinal);
        Assert.Equal(string.Empty, errors.ToString());
    }

    [Fact]
    public async Task ShowingATranscriptRendersItAsADocument()
    {
        using var workspace = TempWorkspace.Create();
        await SaveAsync(workspace.Path, "20261220T070000Z", "change the greeting");

        var options = CliOptions.Parse(
            ["history", "show", "20261220T070000Z", "--workspace", workspace.Path],
            NoEnvironment);

        var output = new StringWriter();
        var exit = await HistoryCommand.ExecuteAsync(
            options,
            output,
            new StringWriter(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exit);
        var text = output.ToString();
        Assert.StartsWith("# change the greeting", text, StringComparison.Ordinal);
        Assert.Contains("## you", text, StringComparison.Ordinal);
        Assert.Contains("## system (not shown)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnIdThatIsNotThereNamesTheFolderAndExitsTwo()
    {
        using var workspace = TempWorkspace.Create();
        var options = CliOptions.Parse(["history", "show", "nope", "--workspace", workspace.Path], NoEnvironment);
        var errors = new StringWriter();

        var exit = await HistoryCommand.ExecuteAsync(
            options,
            new StringWriter(),
            errors,
            TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("no session 'nope'", errors.ToString(), StringComparison.Ordinal);
        Assert.Contains(".sharpcoreagent", errors.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Both parsing and the command read no environment, so a developer's keys cannot change a result.</summary>
    private static string? NoEnvironment(string name) => null;

    private static Task SaveAsync(string workspace, string id, string prompt) =>
        new JsonFileSessionStore().SaveAsync(
            new SessionSnapshot(
                workspace,
                "deepseek",
                "deepseek-chat",
                ApprovalMode.Ask,
                Start,
                Start.AddMinutes(1),
                [
                    ChatMessage.System("rules"),
                    ChatMessage.User(prompt),
                    new ChatMessage { Role = ChatRole.Assistant, Content = "done" },
                ],
                []),
            Path.Combine(SessionArchive.Folder(workspace), id + ".json"),
            CancellationToken.None);

    /// <summary>A workspace that deletes itself.</summary>
    private sealed class TempWorkspace : IDisposable
    {
        private TempWorkspace(string path) => Path = path;

        public string Path { get; }

        public static TempWorkspace Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sca-history-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TempWorkspace(path);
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
                // A locked file is not worth failing a green test over.
            }
        }
    }
}
