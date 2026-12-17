using System.Text.RegularExpressions;
using Xunit;

namespace SharpCoreAgent.Tests.Architecture;

/// <summary>
/// The C# house rules of <c>plan.md</c> §3.4, as a test rather than a review comment.
/// </summary>
/// <remarks>
/// The ban list is deliberately short and text-level: a handful of constructs that are always a mistake in
/// this codebase, plus the console-confinement rule that shrinks as the TUI takes over. A rule that needs
/// semantic analysis gets an analyzer; one that needs six regular expressions gets this file.
/// </remarks>
public sealed partial class LanguageConventionTests
{
    private static readonly string Root = FindRepositoryRoot();

    /// <summary>The files that already talk to the console, each for a reason the TUI round will remove.</summary>
    private static readonly HashSet<string> ConsoleOwners = new(StringComparer.OrdinalIgnoreCase)
    {
        "src/SharpCoreAgent.Cli/CliHost.cs",
        "src/SharpCoreAgent.Cli/CliOptions.cs",
        "src/SharpCoreAgent.Cli/ConsoleApprover.cs",
        "src/SharpCoreAgent.Cli/ConsoleObserver.cs",
        "src/SharpCoreAgent.Cli/CredentialPrompt.cs",
        "src/SharpCoreAgent.Cli/Program.cs",
        "src/SharpCoreAgent.Cli/SetupWizard.cs",
        "src/SharpCoreAgent.Cli/Terminal.cs",
        "src/SharpCoreAgent.Cli/Tui/ConsoleTerminal.cs",
        "src/SharpCoreAgent.Cli/Commands/ChatCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/IndexCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/ModelsCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/RunCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/ServeCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/SetupCommand.cs",
        "src/SharpCoreAgent.Cli/Commands/UiCommand.cs",
    };

    [Fact]
    public void TheRepositoryRootIsWhereTheScanThinksItIs()
    {
        Assert.True(Directory.Exists(Path.Combine(Root, "src")), $"no src/ under '{Root}'");
        Assert.True(File.Exists(Path.Combine(Root, "SharpCoreAgent.slnx")), $"no solution under '{Root}'");
    }

    [Fact]
    public void NoBannedConstructAppearsInProductCode()
    {
        var findings = new List<string>();
        foreach (var file in ProductFiles())
        {
            var text = File.ReadAllText(file);
            AddIfFound(findings, file, text, "async void", AsyncVoid());
            AddIfFound(findings, file, text, "Task.Result", TaskResult());
            AddIfFound(findings, file, text, "Task.Wait()", TaskWait());
            AddIfFound(findings, file, text, "Thread.Sleep", ThreadSleep());
            AddIfFound(findings, file, text, "#if WINDOWS", ConditionalWindows());
            AddIfFound(findings, file, text, "dynamic", DynamicType());
            AddIfFound(findings, file, text, "GC.Collect", GarbageCollection());
            AddIfFound(findings, file, text, "NotImplementedException", NotImplemented());
        }

        Assert.Empty(findings);
    }

    [Fact]
    public void TheConsoleIsConfinedToTheFilesThatAlreadyOwnIt()
    {
        var scopes = new[]
        {
            Path.Combine(Root, "src", "SharpCoreAgent.Domain"),
            Path.Combine(Root, "src", "SharpCoreAgent.Application"),
            Path.Combine(Root, "src", "SharpCoreAgent.Cli"),
        };

        var offenders = scopes
            .Where(Directory.Exists)
            .SelectMany(scope => Directory.EnumerateFiles(scope, "*.cs", SearchOption.AllDirectories))
            .Where(IsProductFile)
            .Where(file => ConsoleUse().IsMatch(File.ReadAllText(file)))
            .Select(Relative)
            .Where(path => !ConsoleOwners.Contains(path))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(offenders);
    }

    private static void AddIfFound(List<string> findings, string file, string text, string name, Regex pattern)
    {
        foreach (var match in pattern.EnumerateMatches(text))
        {
            findings.Add($"{Relative(file)}:{Line(text, match.Index)} uses {name}");
        }
    }

    private static IEnumerable<string> ProductFiles() =>
        Directory
            .EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(IsProductFile);

    private static bool IsProductFile(string file) =>
        !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static string Relative(string file) => Path.GetRelativePath(Root, file).Replace('\\', '/');

    private static int Line(string text, int index)
    {
        var line = 1;
        for (var position = 0; position < index && position < text.Length; position++)
        {
            if (text[position] == '\n')
            {
                line++;
            }
        }

        return line;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SharpCoreAgent.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return AppContext.BaseDirectory;
    }

    [GeneratedRegex(@"\basync\s+void\b")]
    private static partial Regex AsyncVoid();

    [GeneratedRegex(@"\.Result\b")]
    private static partial Regex TaskResult();

    [GeneratedRegex(@"\.Wait\(\)")]
    private static partial Regex TaskWait();

    [GeneratedRegex(@"\bThread\.Sleep\s*\(")]
    private static partial Regex ThreadSleep();

    [GeneratedRegex(@"^\s*#if\s+WINDOWS\b", RegexOptions.Multiline)]
    private static partial Regex ConditionalWindows();

    [GeneratedRegex(@"\b(?:public|private|protected|internal|static|readonly|var|new)\s+dynamic\b|\(dynamic\)|<dynamic>")]
    private static partial Regex DynamicType();

    [GeneratedRegex(@"\bGC\.Collect\s*\(")]
    private static partial Regex GarbageCollection();

    [GeneratedRegex(@"\bNotImplementedException\b")]
    private static partial Regex NotImplemented();

    [GeneratedRegex(@"\bConsole\.")]
    private static partial Regex ConsoleUse();
}

