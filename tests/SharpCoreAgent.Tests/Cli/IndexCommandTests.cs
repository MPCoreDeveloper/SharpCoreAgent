using System.Globalization;
using System.Text.Json;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The <c>index</c> command end to end: what it prints, what it writes and which exit code a script branches on.
/// </summary>
/// <remarks>
/// Each test drives the command the way <c>Program</c> does — parse, execute, read the report — against a throwaway
/// workspace, because the interesting failures here are all about the file system: an index that does not exist yet, a
/// file that changed behind its back, and a directory that cannot be created. The report goes to a buffer rather than
/// to <see cref="Console"/>, so the assertions read what a pipeline would.
/// </remarks>
public sealed class IndexCommandTests
{
    [Fact]
    public async Task StatusOnAWorkspaceWithoutAnIndexSaysSoAndWritesNothing()
    {
        using var sandbox = ToolTestWorkspace.Create();
        sandbox.Write("src/Circle.cs", "internal sealed class Circle { }");

        var (exitCode, output, error) = await RunAsync(sandbox, "index", "--status");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(error);
        Assert.Contains("state       missing", output, StringComparison.Ordinal);
        Assert.Contains("run `sharpcoreagent index` to build it", output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(sandbox.Root, ".sharpcoreagent")));
    }

    [Fact]
    public async Task ABareIndexBuildsAndReportsWhatItWrote()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("indexing ", output, StringComparison.Ordinal);
        Assert.Contains("2 added", output, StringComparison.Ordinal);
        Assert.Contains("state       fresh", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheReportPrintsTheWallClockBesideTheProcessorTime()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains(" wall · ", output, StringComparison.Ordinal);
        Assert.Contains(" cpu (", output, StringComparison.Ordinal);

        // Two files are not a nap: the diagnosis line only appears when the two clocks disagree.
        Assert.DoesNotContain("clock ", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildJsonCarriesTheProcessorTimeBesideTheWallClock()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (_, output, _) = await RunAsync(sandbox, "index", "--json");

        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;

        Assert.True(root.TryGetProperty("cpuMs", out var cpuMs), "missing key 'cpuMs'");
        Assert.True(cpuMs.GetInt64() >= 0);
        Assert.True(root.GetProperty("elapsedMs").GetInt64() >= 0);
    }


    [Fact]
    public async Task StatusJsonIsOneLineWithTheDocumentedKeys()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);
        await RunAsync(sandbox, "index");

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--status", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;

        Assert.Equal("index", root.GetProperty("command").GetString());
        Assert.Equal("status", root.GetProperty("action").GetString());
        Assert.Equal("fresh", root.GetProperty("state").GetString());
        Assert.Equal("lean", root.GetProperty("tier").GetString());
        Assert.Equal("hashed-local/512", root.GetProperty("embedder").GetString());
        Assert.Equal(512, root.GetProperty("dimensions").GetInt32());
        Assert.Equal(2, root.GetProperty("files").GetInt32());
        Assert.Equal(0, root.GetProperty("stale").GetInt32());
        Assert.False(root.GetProperty("incomplete").GetBoolean());
        Assert.True(root.GetProperty("passages").GetInt32() > 0);

        string[] keys =
        [
            "files", "orphans", "skipped", "stale", "symbols", "edges", "passages", "sizeBytes",
            "vectorSearch", "builtUtc", "notes",
        ];

        Assert.All(keys, key => Assert.True(root.TryGetProperty(key, out _), $"missing key '{key}'"));
    }

    [Fact]
    public async Task BuildJsonCarriesTheCountsAScriptBranchesOn()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);

        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;

        Assert.Equal("build", root.GetProperty("action").GetString());
        Assert.Equal(2, root.GetProperty("added").GetInt32());
        Assert.Equal(0, root.GetProperty("changed").GetInt32());
        Assert.Equal(0, root.GetProperty("removed").GetInt32());
        Assert.Equal(0, root.GetProperty("unchanged").GetInt32());
        Assert.False(root.GetProperty("incomplete").GetBoolean());
        Assert.Equal(2, root.GetProperty("files").GetInt32());
    }

    [Fact]
    public async Task VerifyOnADriftedIndexExitsOneAndRebuildRepairsIt()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);
        await RunAsync(sandbox, "index");

        // Edited behind the index's back: the hash in the row no longer matches the file.
        await File.AppendAllTextAsync(
            sandbox.FullPath("src/Circle.cs"),
            "// drift\n",
            TestContext.Current.CancellationToken);

        var (drifted, driftOutput, _) = await RunAsync(sandbox, "index", "--verify");

        Assert.Equal(ExitCodes.Failed, drifted);
        Assert.Contains("result      drift", driftOutput, StringComparison.Ordinal);
        Assert.Contains("--rebuild", driftOutput, StringComparison.Ordinal);

        var (rebuilt, _, _) = await RunAsync(sandbox, "index", "--rebuild");
        var (repaired, repairedOutput, _) = await RunAsync(sandbox, "index", "--verify");

        Assert.Equal(ExitCodes.Success, rebuilt);
        Assert.Equal(ExitCodes.Success, repaired);
        Assert.Contains("result      fresh", repairedOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PruneDropsTheRowsOfAFileThatWasDeleted()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);
        await RunAsync(sandbox, "index");

        File.Delete(sandbox.FullPath("src/Square.cs"));

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--prune");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("1 removed", output, StringComparison.Ordinal);

        // The report above is prose; the count a script reads comes from --status.
        var (_, statusJson, _) = await RunAsync(sandbox, "index", "--status", "--json");

        using var document = JsonDocument.Parse(statusJson);
        Assert.Equal(1, document.RootElement.GetProperty("files").GetInt32());
    }

    [Fact]
    public async Task CompactReportsTheFileBeforeAndAfter()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);
        await RunAsync(sandbox, "index");

        var (exitCode, output, error) = await RunAsync(sandbox, "index", "--compact");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(error);
        Assert.Contains("compacting ", output, StringComparison.Ordinal);
        Assert.Contains("MiB", output, StringComparison.Ordinal);
        Assert.Contains("passages", output, StringComparison.Ordinal);
        Assert.Contains("state       fresh", output, StringComparison.Ordinal);

        // The same answer a script reads: the size on disk after the rewrite, and whether it happened at all.
        var (jsonExit, json, _) = await RunAsync(sandbox, "index", "--compact", "--json");

        using var document = JsonDocument.Parse(json);
        Assert.Equal(ExitCodes.Success, jsonExit);
        Assert.Equal("compact", document.RootElement.GetProperty("action").GetString());
        Assert.True(document.RootElement.GetProperty("succeeded").GetBoolean());
        Assert.Equal(2, document.RootElement.GetProperty("files").GetInt32());
        Assert.Equal(
            new FileInfo(Path.Combine(sandbox.Root, ".sharpcoreagent", "index", "sharpcoreagent.scdb")).Length,
            document.RootElement.GetProperty("afterBytes").GetInt64());
    }

    [Fact]
    public async Task CompactOnAWorkspaceWithoutAnIndexWritesNothing()
    {
        using var sandbox = ToolTestWorkspace.Create();
        sandbox.Write("src/Circle.cs", "internal sealed class Circle { }");

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--compact");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("nothing to reclaim", output, StringComparison.Ordinal);
        Assert.Contains("there is no index to compact", output, StringComparison.Ordinal);

        // The writer lock is a file in the index directory, so the directory may exist; a database inside it may not:
        // a compaction of nothing must not leave an empty index behind for a later build to trust.
        Assert.False(File.Exists(Path.Combine(sandbox.Root, ".sharpcoreagent", "index", "sharpcoreagent.scdb")));
    }

    [Fact]
    public async Task AnIndexDirectoryThatCannotBeCreatedExitsSix()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        // A file where the directory must go: every later attempt to create .sharpcoreagent/index fails.
        await File.WriteAllTextAsync(
            Path.Combine(sandbox.Root, ".sharpcoreagent"),
            "not a directory",
            TestContext.Current.CancellationToken);

        var (exitCode, output, error) = await RunAsync(sandbox, "index");

        Assert.Equal(ExitCodes.IndexUnavailable, exitCode);
        Assert.Empty(output);
        Assert.StartsWith("error: ", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerboseListsWhatEachPhaseOfTheBuildCost()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--verbose");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("phases      scan", output, StringComparison.Ordinal);
        Assert.Contains("write", output, StringComparison.Ordinal);
        Assert.Contains("of which commit", output, StringComparison.Ordinal);
        Assert.Contains("of which nodes", output, StringComparison.Ordinal);
        Assert.Contains("%", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutVerboseTheReportSaysNothingAboutPhases()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.DoesNotContain("phases", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerboseSaysHowManyTimesTheBuildCommitted()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--verbose");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("commits", output, StringComparison.Ordinal);
        Assert.Contains("the store's batch commit", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheJsonDocumentSaysNothingAboutCommits()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);

        using var document = JsonDocument.Parse(output);

        // A commit count is a fact about the writer's strategy rather than about the index, so it stays on the terminal
        // and out of the contract a script branches on (spec 026, D7).
        Assert.False(document.RootElement.TryGetProperty("commits", out _));
    }

    [Fact]
    public async Task BuildJsonCarriesEveryPhaseWithBothClocks()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, output, _) = await RunAsync(sandbox, "index", "--json");

        Assert.Equal(ExitCodes.Success, exitCode);

        using var document = JsonDocument.Parse(output);
        var phases = document.RootElement.GetProperty("phases").EnumerateArray().ToArray();

        Assert.Equal(13, phases.Length);
        Assert.Equal("scan", phases[0].GetProperty("name").GetString());
        Assert.False(phases[0].GetProperty("nested").GetBoolean());
        Assert.True(phases[^1].GetProperty("nested").GetBoolean());
        Assert.True(phases.Single(phase => phase.GetProperty("name").GetString() == "write")
            .GetProperty("wallMs").GetInt64() >= 0);

        // The clusterer's steps travel with every report, nested and in build order, so a script sees the shape a
        // terminal does.
        var names = phases.Select(phase => phase.GetProperty("name").GetString()!).ToArray();
        string[] clusterer = ["nodes", "adjacency", "louvain", "degree", "assign"];

        Assert.Equal(
            clusterer,
            names.SkipWhile(static name => name != "communities").Skip(1).Take(clusterer.Length).ToArray());
        Assert.All(
            phases.Where(phase => clusterer.Contains(phase.GetProperty("name").GetString()!)),
            phase => Assert.True(phase.GetProperty("nested").GetBoolean()));
    }

    [Fact]
    public async Task ARebuildRepairsAnIndexItCannotRead()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (built, _, _) = await RunAsync(sandbox, "index");
        Assert.Equal(ExitCodes.Success, built);

        // The shape the repository saw in December 2026: a build was interrupted mid-write and the file's first byte
        // is no longer the header the engine expects.
        var database = Path.Combine(sandbox.Root, ".sharpcoreagent", "index", "sharpcoreagent.scdb");
        await File.WriteAllTextAsync(
            database,
            "{, and then the rest of the file was cut off",
            TestContext.Current.CancellationToken);

        var (exitCode, output, error) = await RunAsync(sandbox, "index", "--rebuild");

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Empty(error);
        Assert.Contains("state       fresh", output, StringComparison.Ordinal);
        Assert.Contains("the unreadable index was moved to", output, StringComparison.Ordinal);

        // Moved, not deleted: the damaged file is the only evidence of what went wrong, and the report named it.
        var quarantined = Directory.GetFiles(Path.GetDirectoryName(database)!, "sharpcoreagent.scdb.corrupt-*");
        var kept = Assert.Single(quarantined);
        Assert.Contains(
            "{, and then the rest of the file was cut off",
            await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlainIndexOnAnUnreadableFileSaysWhichCommandRepairsIt()
    {
        using var sandbox = ToolTestWorkspace.Create();
        var directory = Path.Combine(sandbox.Root, ".sharpcoreagent", "index");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            Path.Combine(directory, "sharpcoreagent.scdb"),
            "{, and then the rest of the file was cut off",
            TestContext.Current.CancellationToken);

        var (exitCode, _, error) = await RunAsync(sandbox, "index");

        Assert.Equal(ExitCodes.IndexUnavailable, exitCode);
        Assert.Contains("cannot be read", error, StringComparison.Ordinal);

        // The engine's own message is a JSON parser's: it says where, and nothing about what to do. The hint is the
        // sentence that turns a stack trace into the one command that repairs it.
        Assert.Contains("`sharpcoreagent index --rebuild`", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFreshIndexStartsWithTheMagicTheRecoveryPathReads()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (exitCode, _, _) = await RunAsync(sandbox, "index");
        Assert.Equal(ExitCodes.Success, exitCode);

        var database = Path.Combine(sandbox.Root, ".sharpcoreagent", "index", "sharpcoreagent.scdb");
        var header = new byte[4];
        await using (var stream = File.OpenRead(database))
        {
            Assert.Equal(4, await stream.ReadAsync(header, TestContext.Current.CancellationToken));
        }

        // The rebuild's recovery path decides "is this a database" from these four bytes instead of asking the
        // engine, because the engine leaks its handle when it refuses to open a file. If a future engine renames its
        // magic, this fails here - before a rebuild can mistake a good index for a damaged one.
        Assert.Equal("SCDB"u8.ToArray(), header);
    }

    [Fact]
    public async Task ARebuildNamesTheFileToDeleteWhenItCannotReleaseIt()
    {
        using var sandbox = ToolTestWorkspace.Create();
        WriteCorpus(sandbox);

        var (built, _, _) = await RunAsync(sandbox, "index");
        Assert.Equal(ExitCodes.Success, built);

        // Damage the inside of the file rather than its first byte: the engine opens it happily, trips over the
        // manifest, and keeps the handle it was using, so nothing in this process can rename the file. Run again would
        // leak a second handle and fail identically, so the honest answer is the file's path and the word "delete".
        var database = Path.Combine(sandbox.Root, ".sharpcoreagent", "index", "sharpcoreagent.scdb");
        var bytes = await File.ReadAllBytesAsync(database, TestContext.Current.CancellationToken);
        Array.Fill(bytes, (byte)'{', 64, 1024);
        await File.WriteAllBytesAsync(database, bytes, TestContext.Current.CancellationToken);

        var (exitCode, _, error) = await RunAsync(sandbox, "index", "--rebuild");

        Assert.Equal(ExitCodes.IndexUnavailable, exitCode);
        Assert.Contains("Delete that file", error, StringComparison.Ordinal);
        Assert.Contains("`sharpcoreagent index --rebuild`", error, StringComparison.Ordinal);
    }

    private static void WriteCorpus(ToolTestWorkspace sandbox)
    {
        sandbox.Write(
            "src/Circle.cs",
            """
            namespace Demo.Geometry;

            internal sealed class Circle
            {
                internal double Circumference() => 6.28;
            }
            """);

        sandbox.Write(
            "src/Square.cs",
            """
            namespace Demo.Geometry;

            internal sealed class Square
            {
                internal double Side { get; init; } = 2;
            }
            """);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(
        ToolTestWorkspace sandbox,
        params string[] arguments)
    {
        string[] line = [.. arguments, "--workspace", sandbox.Root];
        var options = CliOptions.Parse(line, _ => null);
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);

        var exitCode = await IndexCommand.ExecuteAsync(
            options,
            output,
            error,
            TestContext.Current.CancellationToken);

        return (exitCode, output.ToString(), error.ToString());
    }
}