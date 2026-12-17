using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// How a turn ended, as the full-screen loop needs to know it.
/// </summary>
public enum ChatTurnStatus
{
    /// <summary>The model finished its answer.</summary>
    Completed,

    /// <summary>The session's token budget ran out with work left.</summary>
    BudgetExhausted,

    /// <summary>The developer aborted; the session can continue.</summary>
    Aborted,

    /// <summary>The turn failed; the detail says why.</summary>
    Failed,
}

/// <summary>
/// The end of a turn.
/// </summary>
/// <param name="Status">What happened.</param>
/// <param name="Detail">A line for the transcript when the status needs one.</param>
public readonly record struct ChatTurnResult(ChatTurnStatus Status, string? Detail = null);

/// <summary>
/// Runs one prompt through the agent.
/// </summary>
/// <remarks>
/// A port rather than a call into <c>CodingAgent</c>, because the loop's rules — one turn at a time, abort is
/// not exit, a budget pause is not a failure — are worth testing without a model, a workspace or a socket.
/// The adapter that runs the real agent is the CLI's, and the tests supply a script.
/// </remarks>
public interface IChatTurnRunner
{
    /// <summary>
    /// Runs a prompt to completion, streaming into an observer.
    /// </summary>
    /// <param name="prompt">What the developer typed, already expanded.</param>
    /// <param name="observer">Where the events go.</param>
    /// <param name="cancellationToken">Cancels the turn when the developer aborts.</param>
    /// <returns>How it ended.</returns>
    ValueTask<ChatTurnResult> RunAsync(string prompt, IAgentObserver observer, CancellationToken cancellationToken);
}

/// <summary>
/// The interactive loop's state and rules, without a screen.
/// </summary>
/// <remarks>
/// <para>
/// Everything the session decides lives here: whether a submitted line is a command or a prompt, that only one
/// turn runs at a time, that aborting leaves the session open, that a spent budget pauses rather than fails,
/// and that <c>Ctrl+D</c> exits only from an empty composer. The shell above it paints and reads keys; this is
/// what those keys mean, which is why it can be tested by typing instead of by looking.
/// </para>
/// <para>
/// <c>/help</c> is rendered from <see cref="TuiCommandRegistry"/>, the same list the palette shows, so the two
/// cannot disagree about a command that exists.
/// </para>
/// </remarks>
public sealed class TuiChatLoop : ITuiActions
{
    /// <summary>The prompt <c>/continue</c> sends after a budget pause.</summary>
    public const string ContinuePrompt = "Continue from where you stopped.";

    private const string NotWired = "is not wired to the full-screen session yet; it still works in the console surface";

    private readonly TuiObserver _observer;
    private readonly IChatTurnRunner _runner;
    private readonly ITuiActions? _commands;
    private CancellationTokenSource? _current;

    /// <summary>
    /// Creates a loop.
    /// </summary>
    /// <param name="observer">The transcript it fills.</param>
    /// <param name="runner">Runs a prompt through the agent.</param>
    /// <param name="registry">The command list, or the shipped one.</param>
    /// <param name="commands">
    /// Where a command the loop does not own is sent — the session-scoped answers such as <c>/usage</c> and
    /// <c>/model</c>. Null leaves them as a notice, which is what a test without a session wants.
    /// </param>
    public TuiChatLoop(
        TuiObserver observer,
        IChatTurnRunner runner,
        TuiCommandRegistry? registry = null,
        ITuiActions? commands = null)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(runner);

        _observer = observer;
        _runner = runner;
        _commands = commands;
        Registry = registry ?? TuiCommandRegistry.Default;
    }

    /// <summary>Gets the transcript.</summary>
    public TranscriptBuilder Transcript => _observer.Transcript;

    /// <summary>Gets the command list.</summary>
    public TuiCommandRegistry Registry { get; }

    /// <summary>Gets the mode a turn runs in.</summary>
    public AgentMode Mode { get; private set; } = AgentMode.Act;

    /// <summary>Gets how destructive tools are approved.</summary>
    public ApprovalMode Approval { get; private set; } = ApprovalMode.Ask;

    /// <summary>Gets a value indicating whether a turn is running.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Gets a value indicating whether the session stopped because its budget ran out.</summary>
    public bool PausedForBudget { get; private set; }

    /// <summary>Gets a value indicating whether the session is over.</summary>
    public bool Exited { get; private set; }

    /// <summary>
    /// Answers whether <c>Ctrl+D</c> may leave.
    /// </summary>
    /// <param name="composerEmpty">Whether the composer holds nothing.</param>
    /// <returns>Whether the key exits.</returns>
    /// <remarks>
    /// An empty composer is the developer saying "I am done"; a composer with text is them having typed
    /// something they have not sent, and leaving then loses it. A running turn also refuses: half an answer
    /// is worse than one more second of waiting.
    /// </remarks>
    public bool CanExitOnCtrlD(bool composerEmpty) => composerEmpty && !IsRunning;

    /// <summary>
    /// Submits a line.
    /// </summary>
    /// <param name="text">What the composer holds.</param>
    /// <param name="cancellationToken">Cancels the turn.</param>
    /// <returns>The turn's result, or null when the line was a command or empty.</returns>
    public async ValueTask<ChatTurnResult?> SubmitAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        var line = text.Trim();
        if (line.Length == 0 || IsRunning || Exited)
        {
            return null;
        }

        if (await Registry.TryExecuteAsync(line, this, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await RunTurnAsync(line, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Aborts the running turn.
    /// </summary>
    /// <remarks>
    /// Abort stops one turn, not the session: the transcript keeps what the model already said, and the next
    /// prompt runs as if nothing happened. That distinction is the difference between <c>Ctrl+C</c> and
    /// <c>Ctrl+D</c>, and getting it wrong makes an interrupted answer look like a crash.
    /// </remarks>
    public void Abort() => _current?.Cancel();

    /// <summary>
    /// Flips Plan/Act, which is what <c>Tab</c> does.
    /// </summary>
    public void ToggleMode() =>
        Mode = Mode == AgentMode.Act ? AgentMode.Plan : AgentMode.Act;

    /// <summary>
    /// Cycles the approval mode, which is what <c>Shift+Tab</c> does.
    /// </summary>
    public void ToggleApproval() =>
        Approval = Approval switch
        {
            ApprovalMode.Ask => ApprovalMode.AllowAll,
            ApprovalMode.AllowAll => ApprovalMode.ReadOnly,
            _ => ApprovalMode.Ask,
        };

    /// <inheritdoc />
    public async ValueTask RunAsync(TuiCommandKind kind, string argument, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case TuiCommandKind.Help:
                Transcript.AddNotice(NoticeKind.Info, Registry.HelpText());
                return;

            case TuiCommandKind.Mode:
                if (TryParseMode(argument) is { } mode)
                {
                    Mode = mode;
                    Transcript.AddNotice(NoticeKind.Info, $"mode: {Mode.ToString().ToLowerInvariant()}");
                }
                else
                {
                    ToggleMode();
                }

                return;

            case TuiCommandKind.Approval:
                if (TryParseApproval(argument) is { } approval)
                {
                    Approval = approval;
                    Transcript.AddNotice(NoticeKind.Info, $"approval: {approval}");
                }
                else
                {
                    ToggleApproval();
                }

                return;

            case TuiCommandKind.Continue:
                PausedForBudget = false;
                await RunTurnAsync(ContinuePrompt, cancellationToken).ConfigureAwait(false);
                return;

            case TuiCommandKind.Exit:
                Exited = true;
                return;

            default:
                if (_commands is not null)
                {
                    await _commands.RunAsync(kind, argument, cancellationToken).ConfigureAwait(false);
                    return;
                }

                Transcript.AddNotice(
                    NoticeKind.Info,
                    $"/{kind.ToString().ToLowerInvariant()} {NotWired}.");
                return;
        }
    }

    private static AgentMode? TryParseMode(string argument) =>
        argument.ToLowerInvariant() switch
        {
            "plan" => AgentMode.Plan,
            "act" => AgentMode.Act,
            _ => null,
        };

    private static ApprovalMode? TryParseApproval(string argument) =>
        argument.ToLowerInvariant() switch
        {
            "ask" => ApprovalMode.Ask,
            "all" or "allow-all" => ApprovalMode.AllowAll,
            "read-only" or "readonly" => ApprovalMode.ReadOnly,
            _ => null,
        };

    private async ValueTask<ChatTurnResult> RunTurnAsync(string prompt, CancellationToken cancellationToken)
    {
        Transcript.AddUserPrompt(prompt);
        IsRunning = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _current = linked;

        try
        {
            var result = await _runner.RunAsync(prompt, _observer, linked.Token).ConfigureAwait(false);
            switch (result.Status)
            {
                case ChatTurnStatus.BudgetExhausted:
                    PausedForBudget = true;
                    Transcript.AddNotice(
                        NoticeKind.Truncated,
                        "budget spent: the session is paused; /continue resumes when the budget is raised");
                    break;

                case ChatTurnStatus.Aborted:
                    // A refused turn is not a failed one: the session stays open and the next prompt starts
                    // from what the transcript already holds.
                    PausedForBudget = false;
                    Transcript.AddNotice(NoticeKind.Info, "turn aborted; the session is still open");
                    break;

                case ChatTurnStatus.Failed:
                    PausedForBudget = false;
                    Transcript.AddError(result.Detail ?? "the turn failed");
                    break;

                default:
                    PausedForBudget = false;
                    break;
            }

            return result;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            PausedForBudget = false;
            Transcript.AddNotice(NoticeKind.Info, "turn aborted; the session is still open");
            return new ChatTurnResult(ChatTurnStatus.Aborted);
        }
        finally
        {
            IsRunning = false;
            _current = null;
        }
    }
}
