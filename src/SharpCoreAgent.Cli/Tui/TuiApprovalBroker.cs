using SharpCoreAgent.Cli.Tui.Dialogs;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The bridge that lets the full-screen session answer the loop's approval question.
/// </summary>
/// <remarks>
/// <para>
/// The container decides who the approver is before the shell exists: <c>CodingAgent</c> takes an
/// <see cref="IToolApprover"/> at construction, and the shell is built afterwards because it needs the agent.
/// This broker breaks that cycle — it is registered up front, the shell is attached when it exists, and until
/// then every question is denied. A dialog that cannot be shown is a refusal, never a pass.
/// </para>
/// <para>
/// The port is answered exactly once per request: the answer comes from the dialog's own outcome, and a
/// cancellation arrives as a denial for the same reason <see cref="TuiApprover"/> maps it that way.
/// </para>
/// </remarks>
public sealed class TuiApprovalBroker : IToolApprover
{
    private Func<ToolApprovalRequest, CancellationToken, ValueTask<ApprovalOutcome>>? _ask;

    /// <summary>Gets a value indicating whether a shell has attached itself.</summary>
    public bool IsAttached => Volatile.Read(ref _ask) is not null;

    /// <summary>
    /// Attaches the surface that shows the question.
    /// </summary>
    /// <param name="ask">Shows a dialog and completes when the developer answers.</param>
    public void Attach(Func<ToolApprovalRequest, CancellationToken, ValueTask<ApprovalOutcome>> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        Volatile.Write(ref _ask, ask);
    }

    /// <summary>
    /// Detaches the surface, so a question asked after the session ended is denied rather than drawn on a
    /// terminal that has already been restored.
    /// </summary>
    public void Detach() => Volatile.Write(ref _ask, null);

    /// <inheritdoc />
    public ValueTask<ApprovalOutcome> DecideAsync(
        ToolApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ask = Volatile.Read(ref _ask);
        if (ask is null)
        {
            // No surface, no approval. This is the state the container starts in and the state it returns to
            // when the shell tears down, and denying is the only safe answer in both.
            return ValueTask.FromResult(ApprovalOutcome.Denied);
        }

        return DecideAsync(ask, request, cancellationToken);
    }

    private static async ValueTask<ApprovalOutcome> DecideAsync(
        Func<ToolApprovalRequest, CancellationToken, ValueTask<ApprovalOutcome>> ask,
        ToolApprovalRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ask(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ApprovalOutcome.Denied;
        }
    }
}
