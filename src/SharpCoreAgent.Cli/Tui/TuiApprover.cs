using SharpCoreAgent.Cli.Tui.Dialogs;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The <see cref="IToolApprover"/> the full-screen session plugs into the loop: it turns a request into a
/// dialog and an answer.
/// </summary>
/// <remarks>
/// <para>
/// The loop stays terminal-free because the decision arrives through a <see cref="Func{T1,T2,T3}"/>: the host
/// shows the dialog and completes when the developer answers, tests complete it from a script, and an
/// unattended run supplies a delegate that answers without asking. What this class adds is the one rule the
/// port demands — <b>a cancelled prompt is a denial</b>. A turn that is aborted while the question is on
/// screen must not leave the tool approved because the dialog was never answered.
/// </para>
/// <para>
/// It is here, not in <c>Application</c>, because it names a dialog: the loop's port knows about outcomes, and
/// only the surface knows how a question looks.
/// </para>
/// </remarks>
public sealed class TuiApprover : IToolApprover
{
    private readonly Func<ApprovalDialog, CancellationToken, ValueTask<ApprovalOutcome>> _ask;

    /// <summary>
    /// Creates an approver.
    /// </summary>
    /// <param name="ask">Shows the dialog and completes with the answer when the developer chooses.</param>
    public TuiApprover(Func<ApprovalDialog, CancellationToken, ValueTask<ApprovalOutcome>> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        _ask = ask;
    }

    /// <inheritdoc />
    public async ValueTask<ApprovalOutcome> DecideAsync(
        ToolApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var dialog = new ApprovalDialog(request);
        try
        {
            return await _ask(dialog, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            dialog.Cancel();
            return ApprovalOutcome.Denied;
        }
    }
}
