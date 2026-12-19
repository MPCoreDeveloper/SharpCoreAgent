using System.Text.RegularExpressions;
using SharpCoreAgent.Cli;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// T002: three demo turns recorded as fixtures, in both shapes the surfaces produce — the console text and
/// the <c>--json</c> NDJSON. They exist so a later change to the presenter, the observer or a renderer is
/// measured against what the CLI printed on the day the fixtures were taken, rather than against memory.
/// </summary>
/// <remarks>
/// Regenerate with <c>SHARPCOREAGENT_UPDATE_FIXTURES=1</c> and read the diff before committing it: a fixture
/// that updates itself silently is a test that agrees with whatever the code does.
/// </remarks>
[Collection(CliConsole.Name)]
public sealed class DemoTranscriptFixturesTests
{
    public static TheoryData<string, string, string> Scenarios() =>
        new()
        {
            { "read-tool", "read README.md\n/exit\n", "" },
            // An edit needs an approval the script can give: without `allow` the write is refused, which is a
            // different fixture (a refusal) and not the change-and-diff case this one is for.
            { "write-tool", "write to notes.txt\n/exit\n", "--approval allow" },
            { "failing-tool", "read missing.txt\n/exit\n", "" },
        };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task TheConsoleTextMatchesItsFixture(string name, string input, string extra) =>
        await AssertMatchesFixture(name, input, extra, json: false);

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task TheJsonStreamMatchesItsFixture(string name, string input, string extra) =>
        await AssertMatchesFixture(name, input, extra, json: true);

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task ThePlainSurfaceMatchesItsFixture(string name, string input, string extra) =>
        await AssertMatchesFixture(name, input, extra, json: false, moreArguments: ["--plain"], suffix: "plain.");

    private static async Task AssertMatchesFixture(
        string name,
        string input,
        string extra,
        bool json,
        string[]? moreArguments = null,
        string suffix = "")
    {
        using var workspace = TempDirectory.Create();
        await File.WriteAllTextAsync(
            Path.Combine(workspace.Path, "README.md"),
            "# Demo\n\nA file the scripted model can read.\n",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(workspace.Path, "notes.txt"),
            "the file exists, so writing to it is a change rather than a creation\n",
            TestContext.Current.CancellationToken);

        using var console = new ConsoleScope(input);
        using var scope = new CancellationScope();
        var arguments = new List<string>
        {
            "--workspace", workspace.Path,
            "--provider", "demo",
            "--no-session",
            "--color", "never",
        };
        if (json)
        {
            arguments.Add("--json");
        }

        if (extra.Length > 0)
        {
            arguments.AddRange(extra.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        if (moreArguments is not null)
        {
            arguments.AddRange(moreArguments);
        }

        var exit = await ChatCommand.ExecuteAsync(CliOptions.Parse([.. arguments], _ => null), scope);

        Assert.Equal(ExitCodes.Success, exit);

        // stdout is the transcript; the banner, the prompt and the closing summary are chrome on stderr and
        // deliberately not part of the fixture.
        var recorded = Normalize(console.Out.ToString(), workspace.Path);
        var file = Path.Combine(FixturesDirectory(), $"{name}.{suffix}{(json ? "json" : "txt")}");

        if (Environment.GetEnvironmentVariable("SHARPCOREAGENT_UPDATE_FIXTURES") == "1")
        {
            await File.WriteAllTextAsync(file, recorded, TestContext.Current.CancellationToken);
            return;
        }

        Assert.True(File.Exists(file), $"no fixture at {file}; regenerate with SHARPCOREAGENT_UPDATE_FIXTURES=1");
        var expected = (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(expected, recorded);
    }

    /// <summary>
    /// Removes the two things that legitimately differ between runs: where the temporary workspace is, and how
    /// long a tool took. Everything else — the model name, the tool line, the answer, the summary — is the
    /// behaviour the fixture is holding.
    /// </summary>
    private static string Normalize(string text, string workspace)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        normalized = normalized.Replace(workspace.Replace('\\', '/'), "{workspace}", StringComparison.Ordinal)
            .Replace(workspace, "{workspace}", StringComparison.Ordinal);
        normalized = Regex.Replace(normalized, @"\b\d+(?:[.,]\d+)? ?ms\b", "{duration}");
        normalized = Regex.Replace(normalized, "\"ms\":\\d+", "\"ms\":{duration}");
        normalized = Regex.Replace(normalized, @"\b\d+(?:[.,]\d+)? ?s\b(?!\w)", "{duration}");
        return normalized;
    }

    private static string FixturesDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SharpCoreAgent.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var fixtures = Path.Combine(directory.FullName, "tests", "SharpCoreAgent.Tests", "Fixtures", "tui");
        Directory.CreateDirectory(fixtures);
        return fixtures;
    }
}
