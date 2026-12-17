using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// <c>/review</c>: one read-only turn on the reviewer's model, inside the session's own transcript.
/// </summary>
/// <remarks>
/// The approval mode is read-only for the duration and put back afterwards, so a review cannot become an edit
/// even when the session it inspects is allowed to write; the model is restored for the same reason. The mode
/// itself is left alone — the reviewer has to be told what to look at, and a plan turn would hide every tool
/// that produces evidence.
/// </remarks>
internal sealed class TuiReviewer
{
    private readonly AgentSession _session;
    private readonly ModelDescriptor? _reviewer;
    private readonly Func<string, IAgentObserver, CancellationToken, ValueTask<AgentReport>> _runTurn;

    /// <summary>
    /// Creates the reviewer.
    /// </summary>
    /// <param name="session">The conversation to inspect.</param>
    /// <param name="reviewer">The model <c>--reviewer</c> named, or null to stay on the session model.</param>
    /// <param name="runTurn">Runs one turn; the same delegate the loop's runner uses.</param>
    public TuiReviewer(
        AgentSession session,
        ModelDescriptor? reviewer,
        Func<string, IAgentObserver, CancellationToken, ValueTask<AgentReport>> runTurn)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(runTurn);

        _session = session;
        _reviewer = reviewer;
        _runTurn = runTurn;
    }

    /// <summary>Gets the model the review will run on.</summary>
    public ModelDescriptor Model => _reviewer ?? _session.ActiveModel;

    /// <summary>
    /// Builds the instruction a review carries.
    /// </summary>
    /// <param name="focus">What the developer asked to concentrate on, or an empty string.</param>
    /// <returns>The shipped review rule, followed by the focus when one was given.</returns>
    public static string Prompt(string focus) => focus.Length == 0
        ? PromptLibrary.ReviewInstruction
        : string.Concat(PromptLibrary.ReviewInstruction, "\n\nFocus: ", focus);

    /// <summary>
    /// Runs the review turn.
    /// </summary>
    /// <param name="focus">What to concentrate on, or an empty string.</param>
    /// <param name="observer">Where the turn's events go.</param>
    /// <param name="cancellationToken">Cancels the review.</param>
    /// <returns>The report.</returns>
    public async ValueTask<AgentReport> RunAsync(
        string focus,
        IAgentObserver observer,
        CancellationToken cancellationToken)
    {
        var approval = _session.Approval;
        var active = _session.ActiveModel;

        try
        {
            _session.Approval = ApprovalMode.ReadOnly;
            if (_reviewer is not null)
            {
                _session.SwitchModel(_reviewer);
            }

            return await _runTurn(Prompt(focus), observer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Restored whatever happened: a review that failed, timed out or was cancelled is one look, not a
            // mode change, and the next prompt must come back on the model the developer chose.
            _session.Approval = approval;
            _session.SwitchModel(active);
        }
    }
}
