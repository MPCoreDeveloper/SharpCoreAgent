using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Sessions;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The console loop's terminal-facing edges, moved out of <c>ChatCommand</c>: the prompt, the two error
/// writes and the closing save.
/// </summary>
/// <remarks>
/// These four are the smallest pieces of the loop and the ones a test can hold without an agent: a prompt is a
/// string plus a read, and a closing save is an exit code. The reader and the writer are parameters rather
/// than the process's own reader and writer, which is what lets <c>ConsoleLoopTests</c> feed an ending and a
/// cancellation without touching a process global.
/// </remarks>
internal static class ConsoleLoop
{
    /// <summary>
    /// Saves the conversation when the command line asked for it, and says where it went.
    /// </summary>
    /// <param name="cli">The parsed command line.</param>
    /// <param name="scope">Supplies the token the final writes run on.</param>
    /// <param name="session">The conversation to persist.</param>
    /// <param name="store">The session store.</param>
    /// <param name="path">The transcript path, already absolute.</param>
    /// <param name="error">Where the save notice and any failure go.</param>
    /// <returns><see cref="ExitCodes.SessionIo"/> when the transcript could not be written.</returns>
    internal static async Task<int> FinishAsync(
        CliOptions cli,
        CancellationScope scope,
        AgentSession session,
        ISessionStore store,
        string path,
        TextWriter error)
    {
        if (!cli.SaveSession)
        {
            return ExitCodes.Success;
        }

        if (!await CliHost.TrySaveSessionAsync(store, session, path, error).ConfigureAwait(false))
        {
            return ExitCodes.SessionIo;
        }

        if (!cli.Quiet)
        {
            await WriteErrorLineAsync(error, SessionMessages.SessionAt(path), scope.ExitToken).ConfigureAwait(false);
        }

        return ExitCodes.Success;
    }

    /// <summary>
    /// Paints the prompt and reads one line.
    /// </summary>
    /// <param name="session">The conversation, for the model name in the prompt.</param>
    /// <param name="scope">Cancelled by Ctrl+C, which ends the conversation.</param>
    /// <param name="theme">The palette for the prompt.</param>
    /// <param name="paused">Whether the last request stopped for budget and is waiting to be carried on.</param>
    /// <param name="input">Where the line is read from.</param>
    /// <param name="error">Where the prompt is painted.</param>
    /// <returns>The trimmed line, or <see langword="null"/> when the developer left.</returns>
    /// <remarks>
    /// The paused marker is what makes the stop visible at the cursor rather than three screenfuls up: a developer who
    /// scrolled past the refusal would otherwise read the ordinary prompt as "that request finished".
    /// </remarks>
    internal static async Task<string?> ReadLineAsync(
        AgentSession session,
        CancellationScope scope,
        AnsiTheme theme,
        bool paused,
        TextReader input,
        TextWriter error)
    {
        // The prompt is inside the try with the read: a Ctrl+C that lands between the two must leave the
        // loop with null, which is what "the developer left" means, rather than escaping as a cancellation
        // from a write the caller cannot see.
        try
        {
            await WriteErrorAsync(
                error,
                string.Concat(
                    theme.Dim(session.ActiveModel.Id),
                    theme.Dim(" · "),
                    theme.Dim(ConsoleCommands.Name(session.Mode)),
                    paused ? theme.Warning(" · paused") : string.Empty,
                    theme.Accent(" ❯ ")),
                scope.ExitToken).ConfigureAwait(false);
            await error.FlushAsync(scope.ExitToken).ConfigureAwait(false);

            return (await input.ReadLineAsync(scope.ExitToken).ConfigureAwait(false))?.Trim();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes one line to the error writer, on the conversation's token.
    /// </summary>
    /// <param name="error">Where the line goes.</param>
    /// <param name="text">The line to write.</param>
    /// <param name="cancellationToken">Cancelled when the developer leaves.</param>
    /// <returns>The pending write.</returns>
    internal static Task WriteErrorLineAsync(TextWriter error, string text, CancellationToken cancellationToken) =>
        error.WriteLineAsync(text.AsMemory(), cancellationToken);

    /// <summary>
    /// Writes a prompt to the error writer, on the conversation's token.
    /// </summary>
    /// <param name="error">Where the prompt goes.</param>
    /// <param name="text">The prompt, without its trailing space.</param>
    /// <param name="cancellationToken">Cancelled when the developer leaves.</param>
    /// <returns>The pending write.</returns>
    internal static Task WriteErrorAsync(TextWriter error, string text, CancellationToken cancellationToken) =>
        error.WriteAsync(text.AsMemory(), cancellationToken);

    /// <summary>The message sent after a continued budget, so the interrupted request carries on.</summary>
    internal const string ContinuePrompt = "Continue from where you stopped.";

    /// <summary>
    /// Runs one turn inside the cancellation scope's turn split.
    /// </summary>
    /// <param name="provider">The container the turn runs in.</param>
    /// <param name="cli">The parsed command line, for the index budget.</param>
    /// <param name="agent">The agent that runs the turn.</param>
    /// <param name="session">The conversation to append to.</param>
    /// <param name="prompt">What the developer typed.</param>
    /// <param name="observer">Where the turn's events go.</param>
    /// <param name="scope">Supplies the turn's token and restores the exit split afterwards.</param>
    /// <param name="output">Where the index refresh's own lines go.</param>
    /// <returns>The turn's report.</returns>
    /// <remarks>
    /// The refresh runs here rather than once at startup because a turn can change the workspace: a file written by
    /// <c>write_file</c> in one turn is stale evidence in the next, and this is the seam that notices. It is silent while
    /// nothing changed, so a steady session pays one metadata read per turn and prints nothing.
    /// </remarks>
    internal static async Task<AgentReport> RunTurnAsync(
        IServiceProvider provider,
        CliOptions cli,
        CodingAgent agent,
        AgentSession session,
        string prompt,
        IAgentObserver observer,
        CancellationScope scope,
        TextWriter output)
    {
        var turn = scope.BeginTurn();
        try
        {
            // A machine mode gets NDJSON and nothing else: the refresh line is chrome, so `--json` silences it
            // exactly as `--quiet` does. A human line in the stream is what makes a consumer parse-fail on line 1.
            // `--plain` is the same promise in text form: one line per item and no chrome, so it is silenced too.
            await IndexCommand.RefreshAsync(provider, cli, cli.Quiet || cli.Json || cli.Plain, output, turn).ConfigureAwait(false);

            return await agent.RunTurnAsync(session, prompt, observer, turn).ConfigureAwait(false);
        }
        finally
        {
            scope.EndTurn();
        }
    }

    /// <summary>
    /// Warns once when the session is close to spending its budget.
    /// </summary>
    /// <param name="session">The conversation, for its spend and ceiling.</param>
    /// <param name="cli">The command line, for the ceiling a session without one falls back to.</param>
    /// <param name="theme">The palette the warning is rendered with.</param>
    /// <param name="scope">Supplies the token the line is written on.</param>
    /// <param name="warned">Whether a warning has already been printed since the last raise.</param>
    /// <param name="error">Where the warning goes.</param>
    /// <returns>Whether a warning has now been printed.</returns>
    /// <remarks>
    /// A budget a developer cannot see is a budget that surprises them, which is exactly how "the session stopped for
    /// no reason" happens. One line at four fifths, with the command that raises it, is the cheapest fix.
    /// </remarks>
    internal static async Task<bool> WarnWhenCloseAsync(
        AgentSession session,
        CliOptions cli,
        AnsiTheme theme,
        CancellationScope scope,
        bool warned,
        TextWriter error)
    {
        var ceiling = session.MaxTotalTokens ?? cli.MaxTotalTokens;
        if (!ChatBudgetPolicy.ShouldWarn(session.TokensSpent, session.MaxTotalTokens, cli.MaxTotalTokens, warned, cli.Quiet))
        {
            return warned;
        }

        // Past the ceiling the warning would read as a rounding note, and the honest message is that the next request
        // will be refused — the answer in hand is still worth printing, which is why the turn was allowed to finish.
        var message = ChatBudgetPolicy.Warn(session.TokensSpent, ceiling, cli.MaxTotalTokens);

        await WriteErrorLineAsync(error, theme.Warning(message), scope.ExitToken).ConfigureAwait(false);

        return true;
    }

    /// <summary>
    /// Says which budget ended a turn that more tokens cannot rescue.
    /// </summary>
    /// <param name="report">The turn's report.</param>
    /// <param name="theme">The palette the line is rendered with.</param>
    /// <param name="scope">Supplies the token the line is written on.</param>
    /// <param name="error">Where the line goes.</param>
    /// <returns>The pending write.</returns>
    internal static Task ExplainOtherBudgetAsync(
        AgentReport report,
        AnsiTheme theme,
        CancellationScope scope,
        TextWriter error) =>
        WriteErrorLineAsync(
            error,
            theme.Dim(string.Create(
                CultureInfo.InvariantCulture,
                $"/budget does not apply here: {report.Detail} Try a smaller request, or /mode plan to split it up.")),
            scope.ExitToken);

    /// <summary>
    /// Offers more budget when a session spent the one it had.
    /// </summary>
    /// <param name="session">The conversation, whose ceiling is raised on a yes.</param>
    /// <param name="cli">The command line, for the amount to add.</param>
    /// <param name="theme">The palette the question is rendered with.</param>
    /// <param name="scope">Supplies the token the question is written on.</param>
    /// <param name="input">Where the answer is read from.</param>
    /// <param name="error">Where the question and its outcome go.</param>
    /// <returns>Whether to replay the request, keep the session open with it paused, or leave.</returns>
    /// <remarks>
    /// Enter answers yes: a developer whose request was interrupted mid-work meant to finish it, and the guard exists
    /// to stop a runaway spend rather than to make them retype. A no no longer ends the conversation — it pauses the
    /// request, because the same developer may simply want to raise the ceiling on their own terms with <c>/budget</c>,
    /// and an exit takes that decision away. A loop nobody can answer still leaves with the budget code, so a script
    /// reads the same thing it always did.
    /// </remarks>
    internal static async Task<BudgetAnswer> TryContinueAfterBudgetAsync(
        AgentSession session,
        CliOptions cli,
        AnsiTheme theme,
        CancellationScope scope,
        TextReader input,
        TextWriter error)
    {
        var step = Math.Max(cli.MaxTotalTokens, ChatBudgetPolicy.MinimumCeiling);

        if (!Terminal.Interactive())
        {
            await WriteErrorLineAsync(
                error,
                theme.Dim("raise it with --max-total-tokens, or start a new session"),
                scope.ExitToken).ConfigureAwait(false);
            return BudgetAnswer.Stop;
        }

        await WriteErrorAsync(
            error,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{theme.Warning("!")} Continue with {step:n0} more tokens? [Y/n] "),
            scope.ExitToken).ConfigureAwait(false);
        await error.FlushAsync(scope.ExitToken).ConfigureAwait(false);

        string? answer;
        try
        {
            answer = await input.ReadLineAsync(scope.ExitToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return BudgetAnswer.Stop;
        }

        if (answer is null)
        {
            return BudgetAnswer.Stop;
        }

        var trimmed = answer.Trim();
        if (trimmed.Length > 0 && !ChatBudgetPolicy.IsYes(trimmed))
        {
            // The hint names both doors: `/continue` for the same request, `/budget` for a ceiling the developer picks,
            // and neither is an exit.
            await WriteErrorLineAsync(
                error,
                theme.Dim("paused: the request is the last message in the transcript — /continue carries on, /budget raises the ceiling"),
                scope.ExitToken).ConfigureAwait(false);
            return BudgetAnswer.Paused;
        }

        var raised = session.RaiseBudget(step, cli.MaxTotalTokens);
        await WriteErrorLineAsync(
            error,
            theme.Dim(string.Create(CultureInfo.InvariantCulture, $"budget: raised to {raised:n0} tokens")),
            scope.ExitToken).ConfigureAwait(false);

        return BudgetAnswer.Resumed;
    }
}

/// <summary>What the loop does with a request that spent the session's budget.</summary>
internal enum BudgetAnswer
{
    /// <summary>Room was made; the same request runs again.</summary>
    Resumed,

    /// <summary>The developer said no; the request waits for <c>/continue</c> instead of ending the session.</summary>
    Paused,

    /// <summary>Nobody can answer, or the input closed; leave with <see cref="ExitCodes.Budget"/>.</summary>
    Stop,
}
