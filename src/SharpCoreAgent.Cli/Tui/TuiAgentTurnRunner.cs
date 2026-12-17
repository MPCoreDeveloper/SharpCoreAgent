using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Runs a prompt through the agent on the full-screen session's behalf.
/// </summary>
/// <remarks>
/// The mapping from <see cref="AgentOutcome"/> to <see cref="ChatTurnStatus"/> is the content: the screen has to
/// tell "the budget ran out" (a pause the developer can resume) from "the provider failed" (an error) and from
/// "the developer stopped it" (neither). The turn itself arrives as a delegate so this class can be tested
/// without an agent, a workspace or a socket — and so <c>ChatCommand</c> keeps the one line that knows how to
/// start one.
/// </remarks>
internal sealed class TuiAgentTurnRunner(
    Func<string, IAgentObserver, CancellationToken, ValueTask<AgentReport>> runTurn,
    Action<AgentReport>? onReport = null) : IChatTurnRunner
{
    public async ValueTask<ChatTurnResult> RunAsync(
        string prompt,
        IAgentObserver observer,
        CancellationToken cancellationToken)
    {
        var report = await runTurn(prompt, observer, cancellationToken).ConfigureAwait(false);
        onReport?.Invoke(report);

        return report.Outcome switch
        {
            AgentOutcome.Completed => new ChatTurnResult(ChatTurnStatus.Completed),
            AgentOutcome.BudgetExhausted => new ChatTurnResult(ChatTurnStatus.BudgetExhausted),
            AgentOutcome.Cancelled => new ChatTurnResult(ChatTurnStatus.Aborted),
            _ => new ChatTurnResult(ChatTurnStatus.Failed, report.Detail),
        };
    }
}
