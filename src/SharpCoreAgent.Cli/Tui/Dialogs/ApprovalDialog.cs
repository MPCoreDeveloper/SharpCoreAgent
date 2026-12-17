using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui.Dialogs;

/// <summary>
/// The question that stands between a destructive tool and the disk: what it is, what it would change, and
/// four answers.
/// </summary>
/// <remarks>
/// <para>
/// The keys are Cline's, and the default is the refusal. <c>y</c> approves once, <c>t</c> approves that tool
/// for the rest of the session, <c>a</c> approves every destructive tool for the session, <c>n</c> denies —
/// and <c>Enter</c>, which is the key a hand lands on, denies. <c>Esc</c> denies through
/// <see cref="Cancel"/>, so no keystroke that means "make this go away" can mean "run it".
/// </para>
/// <para>
/// A preview is shown when the tool produced one, because a diff is the difference between reading a change
/// and trusting a JSON line. It is capped: a two-thousand-line patch would push the question off the panel,
/// and the question is the point.
/// </para>
/// </remarks>
public sealed class ApprovalDialog : Dialog
{
    /// <summary>How many preview lines the panel shows before it collapses the rest.</summary>
    public const int PreviewRows = 12;

    private readonly ToolApprovalRequest _request;

    /// <summary>
    /// Creates the dialog for a request.
    /// </summary>
    /// <param name="request">What is about to run.</param>
    public ApprovalDialog(ToolApprovalRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _request = request;
    }

    /// <summary>Gets the request being decided.</summary>
    public ToolApprovalRequest Request => _request;

    /// <summary>Gets the answer, or null while the dialog is open.</summary>
    public ApprovalOutcome? Outcome { get; private set; }

    /// <summary>Gets the decision: an unanswered dialog denies.</summary>
    public ApprovalOutcome Decision => Outcome ?? ApprovalOutcome.Denied;

    /// <inheritdoc />
    public override string Title => $"Approve {_request.ToolName}";

    /// <inheritdoc />
    public override IReadOnlyList<string> Hints =>
        ["y approve", "t allow tool", "a allow session", "n deny"];

    /// <inheritdoc />
    public override IReadOnlyList<DialogLine> Body(int width)
    {
        var lines = new List<DialogLine>
        {
            new(_request.Summary, DialogEmphasis.Strong),
            new($"{_request.Safety} · this is the only prompt for this call", DialogEmphasis.Muted),
            new(string.Empty),
        };

        var preview = _request.Preview;
        if (!string.IsNullOrWhiteSpace(preview))
        {
            var rows = Lines(preview);
            foreach (var row in rows.Take(PreviewRows))
            {
                lines.Add(new DialogLine(TextWidth.Truncate(row, Math.Max(1, width)), EmphasisOf(row)));
            }

            if (rows.Length > PreviewRows)
            {
                lines.Add(new DialogLine($"… {rows.Length - PreviewRows} more lines", DialogEmphasis.Muted));
            }

            return lines;
        }

        // No preview: the arguments are the detail. One wrapped line rather than the whole JSON blob, because
        // a panel that scrolls vertically hides the question it is asking.
        var arguments = _request.ArgumentsJson.ReplaceLineEndings(" ").Trim();
        foreach (var wrapped in TextWidth.Wrap(arguments, Math.Max(1, width)))
        {
            lines.Add(new DialogLine(wrapped, DialogEmphasis.Muted));
        }

        return lines;
    }

    /// <inheritdoc />
    public override bool OnKey(TerminalKey key)
    {
        if (key.Kind == TerminalKeyKind.Enter)
        {
            // Enter is the key a hand lands on; it must not be the one that writes the file.
            Answer(ApprovalOutcome.Denied);
            return true;
        }

        if (key.Kind != TerminalKeyKind.Character)
        {
            return false;
        }

        switch (char.ToLowerInvariant((char)key.Character.Value))
        {
            case 'y':
                Answer(ApprovalOutcome.Approved);
                return true;
            case 't':
                Answer(ApprovalOutcome.ApprovedForTool);
                return true;
            case 'a':
                Answer(ApprovalOutcome.ApprovedForSession);
                return true;
            case 'n':
                Answer(ApprovalOutcome.Denied);
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public override void Cancel()
    {
        // Esc, or a cancellation from the loop, is a refusal. Recording it here is what keeps the answer and
        // the result from disagreeing when the dialog is gone.
        Answer(ApprovalOutcome.Denied);
    }

    private void Answer(ApprovalOutcome outcome)
    {
        Outcome = outcome;
        if (outcome == ApprovalOutcome.Denied)
        {
            Dismiss();
        }
        else
        {
            Accept();
        }
    }

    private static string[] Lines(string text) =>
        [.. text.ReplaceLineEndings("\n").Split('\n')];

    private static DialogEmphasis EmphasisOf(string line) => line switch
    {
        _ when line.StartsWith("+++", StringComparison.Ordinal) => DialogEmphasis.Muted,
        _ when line.StartsWith("---", StringComparison.Ordinal) => DialogEmphasis.Muted,
        _ when line.StartsWith('+') => DialogEmphasis.Success,
        _ when line.StartsWith('-') => DialogEmphasis.Error,
        _ when line.StartsWith("@@", StringComparison.Ordinal) => DialogEmphasis.Accent,
        _ => DialogEmphasis.Normal,
    };
}
