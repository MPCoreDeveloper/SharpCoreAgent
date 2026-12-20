using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Sessions;

namespace SharpCoreAgent.Cli;

/// <summary>
/// <c>sharpcoreagent history</c>: the sessions this workspace already stores, listed, shown or exported.
/// </summary>
/// <remarks>
/// The archive is the one the tool has been writing since the first round, so this command adds a reader rather than a
/// store: <see cref="SessionArchive"/> owns the folder and the projection, and everything here is presentation. A
/// missing session is exit 2 with the folder named, because the commonest mistake is asking about the wrong
/// workspace and the answer is in the path.
/// </remarks>
internal static class HistoryCommand
{
    /// <summary>Lists, shows or exports stored sessions.</summary>
    /// <param name="cli">The parsed command line.</param>
    /// <param name="output">Where the transcript or the table goes.</param>
    /// <param name="error">Where a refusal goes.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> ExecuteAsync(
        CliOptions cli,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!CliHost.TryOpenWorkspace(cli, error, out var workspace))
        {
            return ExitCodes.Usage;
        }

        using var provider = CliHost.Build(cli);
        var store = provider.GetRequiredService<ISessionStore>();
        var root = workspace!.Root;

        if (cli.HistoryAction is HistoryAction.Show or HistoryAction.Export)
        {
            var path = Path.Combine(SessionArchive.Folder(root), cli.HistoryId + ".json");
            if (!File.Exists(path))
            {
                await error.WriteLineAsync(
                    string.Create(CultureInfo.InvariantCulture, $"error: no session '{cli.HistoryId}' in {SessionArchive.Folder(root)}.")
                        .AsMemory(),
                    cancellationToken)
                    .ConfigureAwait(false);
                return ExitCodes.Usage;
            }

            var snapshot = await store.LoadAsync(path, cancellationToken).ConfigureAwait(false);
            await output.WriteAsync(SessionArchive.Render(snapshot).AsMemory(), cancellationToken).ConfigureAwait(false);
            return ExitCodes.Success;
        }

        var sessions = await SessionArchive.ListAsync(store, root, cancellationToken).ConfigureAwait(false);
        if (sessions.Count == 0)
        {
            await output.WriteLineAsync(
                string.Create(CultureInfo.InvariantCulture, $"no sessions in {SessionArchive.Folder(root)}").AsMemory(),
                cancellationToken)
                .ConfigureAwait(false);
            return ExitCodes.Success;
        }

        foreach (var session in sessions)
        {
            await output.WriteLineAsync(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{session.Id}  {session.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {session.Model,-28}  {session.Messages,3} msg  {session.Title}")
                    .AsMemory(),
                cancellationToken)
                .ConfigureAwait(false);
        }

        return ExitCodes.Success;
    }
}
