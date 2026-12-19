using System.Diagnostics;
using System.Text.Json;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The <c>sharpcoreagent serve</c> process the window is showing.
/// </summary>
/// <remarks>
/// The host starts it because the developer opened a window and stops it when that window closes - the one
/// place where a process is started on purpose, which is why this project lives outside <c>src/</c> and is
/// named in the constitution amendment's scope note (P8, decision A10). Nothing in the agent knows this type
/// exists: the contract between them is one JSON line on stdout and the loopback URL inside it.
/// </remarks>
internal sealed class AgentProcess : IDisposable
{
    private const int MaxRememberedErrors = 40;

    private readonly Process child;
    private readonly Action<string>? progress;
    private readonly List<string> errors = [];

    private AgentProcess(Process child, Action<string>? progress)
    {
        this.child = child;
        this.progress = progress;
    }

    /// <summary>Raised, on a thread-pool thread, when the child exits.</summary>
    public event EventHandler? Exited;

    /// <summary>
    /// Starts <c>serve --json --port 0</c> in <paramref name="workspace"/> and waits for the URL it prints.
    /// </summary>
    /// <param name="binary">The executable, or <c>null</c> to take <c>sharpcoreagent</c> from the PATH.</param>
    /// <param name="workspace">The directory the agent runs in.</param>
    /// <param name="cancellationToken">Stops the wait, not the child.</param>
    /// <param name="progress">Where the child's own stderr lines go, so a slow first start shows why.</param>
    /// <returns>An outcome that says which of the three things happened: serving, refused, or stopped.</returns>
    public static async Task<AgentStart> StartAsync(
        string? binary,
        string workspace,
        CancellationToken cancellationToken,
        Action<string>? progress = null)
    {
        var start = new ProcessStartInfo(binary ?? "sharpcoreagent")
        {
            WorkingDirectory = workspace,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("serve");
        start.ArgumentList.Add("--json");
        start.ArgumentList.Add("--port");
        start.ArgumentList.Add("0");

        Process? child;
        try
        {
            child = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return AgentStart.Refused(
                $"could not start '{start.FileName}' in {workspace}: {ex.Message}. " +
                "Pass --agent <path> or put sharpcoreagent on the PATH.");
        }

        if (child is null)
        {
            return AgentStart.Refused($"could not start '{start.FileName}' in {workspace}.");
        }

        var agent = new AgentProcess(child, progress);
        child.ErrorDataReceived += agent.Remember;
        child.BeginErrorReadLine();

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await child.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            if (TryReadUrl(line) is { } url)
            {
                child.EnableRaisingEvents = true;
                child.Exited += (_, _) => agent.Exited?.Invoke(agent, EventArgs.Empty);
                return AgentStart.Serving(agent, url);
            }
        }

        var said = agent.Errors();
        agent.Dispose();
        return AgentStart.Refused(said.Length > 0 ? said : $"{start.FileName} stopped before it served a page.");
    }

    /// <summary>The child's last words, bounded so a chatty failure cannot grow a message box without end.</summary>
    /// <returns>The remembered stderr lines, one per line.</returns>
    public string Errors()
    {
        lock (errors)
        {
            return string.Join(Environment.NewLine, errors);
        }
    }

    /// <summary>Stops the child and everything it started. Safe to call twice.</summary>
    public void Dispose()
    {
        try
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(5_000);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The window is closing. A child that already went away is not worth an exception here.
        }

        child.Dispose();
    }

    private static string? TryReadUrl(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.TryGetProperty("url", out var url) ? url.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Remember(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is not { Length: > 0 } line)
        {
            return;
        }

        lock (errors)
        {
            if (errors.Count < MaxRememberedErrors)
            {
                errors.Add(line);
            }
        }

        progress?.Invoke(line);
    }
}

/// <summary>What <see cref="AgentProcess.StartAsync"/> found: a live child, or why there is none.</summary>
/// <param name="Process">The child, when it is serving.</param>
/// <param name="Url">The loopback URL the page is on, when it is serving.</param>
/// <param name="Failure">Why there is no child, when there is none.</param>
internal sealed record AgentStart(AgentProcess? Process, string? Url, string? Failure)
{
    /// <summary>A child that is serving a page.</summary>
    /// <param name="process">The live child.</param>
    /// <param name="url">The URL it printed.</param>
    /// <returns>The outcome.</returns>
    public static AgentStart Serving(AgentProcess process, string url) => new(process, url, null);

    /// <summary>No child, and the reason a message box should show.</summary>
    /// <param name="failure">One sentence naming what went wrong.</param>
    /// <returns>The outcome.</returns>
    public static AgentStart Refused(string failure) => new(null, null, failure);
}

