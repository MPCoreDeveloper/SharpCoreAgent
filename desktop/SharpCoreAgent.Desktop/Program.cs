using System.IO;
using Avalonia;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// Entry point: <c>sharpcoreagent-desktop [workspace] [--agent &lt;path&gt;]</c>.
/// </summary>
/// <remarks>
/// One window, one workspace, one child process. The window draws the transcript itself; the agent publishes it
/// as server-sent events over loopback, which is the same contract the browser page reads. There is deliberately
/// no tray icon and no scheduler yet: those are phases B and C of <c>specs/069-desktop-shell/spec.md</c>, and
/// shipping the window without them is what makes the first phase reviewable.
/// </remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // A window that vanishes without a word is worse than one that writes down why. Nothing else catches what
        // Avalonia's dispatcher throws, and an unhandled exception on the UI thread ends the process with no message
        // when stdout is a file: this is the line that turns that into a file somebody can read.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("unhandled", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log("unobserved", e.Exception);
            e.SetObserved();
        };

        var (workspace, agent, error) = ReadArguments(args);

        // A refusal is shown where the message is read - in the window - rather than in a modal box that blocks
        // anything scripted. Exit code 2 says a launch was refused; 0 says a window was shown and closed.
        Startup.Workspace = workspace;
        Startup.Binary = agent;
        Startup.Refusal = error;

        if (error is null)
        {
            WorkspaceStore.Remember(WorkspaceStore.DefaultPath, workspace);
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return error is null ? 0 : 2;
    }

    /// <summary>The Avalonia builder: platform detection only, no backend is chosen by hand.</summary>
    /// <returns>The builder the host starts.</returns>
    internal static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    /// <summary>Where a crashed window leaves its last words, so a silence can be read afterwards.</summary>
    internal static string LogPath { get; } =
        Path.Combine(Path.GetTempPath(), "sharpcoreagent-desktop.log");

    /// <summary>Appends one failure to <see cref="LogPath"/>; never throws, since it runs while something is wrong.</summary>
    /// <param name="kind">What kind of failure it was.</param>
    /// <param name="exception">The exception, if there is one.</param>
    internal static void Log(string kind, Exception? exception) => Log(kind, exception, LogPath);

    /// <summary>Appends one failure to a named file; never throws, since it runs while something is wrong.</summary>
    /// <param name="kind">What kind of failure it was.</param>
    /// <param name="exception">The exception, if there is one.</param>
    /// <param name="path">Where to append it.</param>
    internal static void Log(string kind, Exception? exception, string path)
    {
        try
        {
            File.AppendAllText(
                path,
                $"{DateTime.Now:O} {kind}: {exception?.GetType().Name}: {exception?.Message}{Environment.NewLine}{exception?.StackTrace}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Reads the two arguments this host has: where to run, and which executable to run.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>The workspace, the optional executable, and what is wrong with the line when something is.</returns>
    private static (string Workspace, string? Agent, string? Error) ReadArguments(string[] args)
    {
        string? workspace = null;
        string? agent = null;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            if (argument is "--agent" or "--workspace")
            {
                if (index + 1 >= args.Length)
                {
                    return (string.Empty, null, $"{argument} needs a path.");
                }

                if (argument == "--agent")
                {
                    agent = args[++index];
                }
                else
                {
                    workspace = args[++index];
                }

                continue;
            }

            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                return (string.Empty, null, $"unknown option '{argument}'. Usage: sharpcoreagent-desktop [workspace] [--agent <path>]");
            }

            if (workspace is not null)
            {
                return (string.Empty, null, $"one workspace per window: '{workspace}' and '{argument}' were both given.");
            }

            workspace = argument;
        }

        workspace ??= WorkspaceStore.Recent(WorkspaceStore.DefaultPath).FirstOrDefault()
            ?? Directory.GetCurrentDirectory();

        if (!Directory.Exists(workspace))
        {
            return (string.Empty, null, $"there is no directory '{workspace}'.");
        }

        if (agent is not null && !File.Exists(agent))
        {
            return (string.Empty, null, $"there is no executable '{agent}'.");
        }

        return (Path.GetFullPath(workspace), agent is null ? null : Path.GetFullPath(agent), null);
    }
}
