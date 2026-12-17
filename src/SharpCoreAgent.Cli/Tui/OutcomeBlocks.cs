using System.Globalization;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The closing block of a turn: the outcome, the spend and the verification state.
/// </summary>
public sealed class SummaryRenderer : BlockRenderer<SummaryItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(SummaryItem item, BlockContext context)
    {
        var report = item.Report;
        var (word, color) = report.Outcome switch
        {
            AgentOutcome.Completed => ("completed", context.Theme.Accents.Success),
            AgentOutcome.BudgetExhausted => ("budget exhausted", context.Theme.Accents.Warning),
            AgentOutcome.Cancelled => ("cancelled", context.Theme.Accents.Warning),
            _ => ("failed", context.Theme.Accents.Error),
        };

        var spans = new List<StyledSpan>
        {
            new(context.Glyphs.Summary + " ", context.Theme.Accents.Act),
            new(word, color, null, CellStyle.Bold),
            new(
                string.Create(CultureInfo.InvariantCulture, $" · {report.Iterations} iteration(s)"),
                context.Theme.Accents.Muted),
        };

        if (!report.Usage.IsUnknown)
        {
            spans.Add(new StyledSpan(" · " + report.Usage, context.Theme.Accents.Muted));
        }

        var lines = new List<StyledLine> { new(spans) };

        if (!string.IsNullOrWhiteSpace(report.Detail) && !report.IsUnverified)
        {
            lines.Add(StyledLine.Of("  " + report.Detail, context.Theme.Accents.Muted));
        }

        if (report.IsUnverified)
        {
            var detail = string.IsNullOrWhiteSpace(report.Detail)
                ? "no passing dotnet_verify ran after the last .NET edit."
                : report.Detail;
            lines.Add(StyledLine.Of("  " + context.Glyphs.Warning + " " + detail, context.Theme.Accents.Warning));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }
}

/// <summary>
/// A short note from the loop: a fallback, a compaction, a truncation.
/// </summary>
public sealed class NoticeRenderer : BlockRenderer<NoticeItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(NoticeItem item, BlockContext context)
    {
        var color = item.Kind == NoticeKind.Info ? context.Theme.Accents.Muted : context.Theme.Accents.Warning;
        var prefix = item.Kind == NoticeKind.Info ? "· " : context.Glyphs.Warning + " ";
        var wrapped = TextWidth.Wrap(item.Text, Math.Max(1, context.Width - prefix.Length));

        var lines = new List<StyledLine>(wrapped.Count + 1);
        for (var index = 0; index < wrapped.Count; index++)
        {
            lines.Add(StyledLine.Of(
                new StyledSpan(index == 0 ? prefix : "  ", color),
                new StyledSpan(wrapped[index], color)));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }
}

/// <summary>
/// A failure the surface itself reports, such as a missing credential before a turn starts.
/// </summary>
public sealed class ErrorRenderer : BlockRenderer<ErrorItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(ErrorItem item, BlockContext context)
    {
        var prefix = context.Glyphs.Error + " ";
        var wrapped = TextWidth.Wrap(item.Text, Math.Max(1, context.Width - prefix.Length));

        var lines = new List<StyledLine>(wrapped.Count + 1);
        for (var index = 0; index < wrapped.Count; index++)
        {
            lines.Add(StyledLine.Of(
                new StyledSpan(index == 0 ? prefix : "  ", context.Theme.Accents.Error),
                new StyledSpan(wrapped[index], context.Theme.Accents.Error)));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }
}

/// <summary>
/// A destructive call waiting for, or given, a decision, with the change it would make.
/// </summary>
public sealed class ApprovalRenderer : BlockRenderer<ApprovalItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(ApprovalItem item, BlockContext context)
    {
        var lines = new List<StyledLine>
        {
            StyledLine.Of(
                new StyledSpan("? ", context.Theme.Accents.Plan, null, CellStyle.Bold),
                new StyledSpan(item.ToolName, context.Theme.Text, null, CellStyle.Bold),
                new StyledSpan(" — " + item.Summary, context.Theme.Text)),
        };

        if (!string.IsNullOrWhiteSpace(item.Preview))
        {
            if (LooksLikeDiff(item.Preview))
            {
                lines.AddRange(DiffRenderer.Render(item.Preview, context));
            }
            else
            {
                foreach (var preview in item.Preview.Split('\n').Take(20))
                {
                    var line = preview.TrimEnd('\r');
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    lines.Add(StyledLine.Of(
                        new StyledSpan("  " + context.Glyphs.Gutter + " ", context.Theme.Accents.Muted),
                        new StyledSpan(TextWidth.Truncate(line, Math.Max(1, context.Width - 4)), context.Theme.Accents.Muted, null, CellStyle.Dim)));
                }
            }
        }

        lines.Add(StyledLine.Of("  [y] once  [t] this tool  [a] all  [n] no", context.Theme.Accents.Muted));

        if (item.Outcome is { } outcome)
        {
            var (word, color) = outcome switch
            {
                ApprovalOutcome.Approved => ("approved", context.Theme.Accents.Success),
                ApprovalOutcome.ApprovedForTool => ("approved for this tool", context.Theme.Accents.Success),
                ApprovalOutcome.ApprovedForSession => ("approved for the session", context.Theme.Accents.Warning),
                _ => ("denied", context.Theme.Accents.Error),
            };
            lines.Add(StyledLine.Of("  → " + word, color));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }

    private static bool LooksLikeDiff(string preview) =>
        preview.StartsWith("@@", StringComparison.Ordinal)
        || preview.StartsWith("diff --git", StringComparison.Ordinal)
        || preview.Contains("\n@@", StringComparison.Ordinal);
}
