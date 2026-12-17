using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Infrastructure.Providers;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The commands that answer from what the session already knows, written against the transcript instead of the
/// console.
/// </summary>
/// <remarks>
/// <para>
/// These are ports, not rewrites: <c>/usage</c> still reads <see cref="AgentSession.UsageByModel"/>, <c>/cost</c>
/// still asks <see cref="CostReport"/>, <c>/roots</c> still prints <see cref="RootListing"/>'s own description and
/// <c>/model</c> still resolves through <see cref="ModelCatalog"/>. What changes is where the answer goes — a
/// notice in the transcript, so it scrolls with the conversation, instead of a line above a prompt that the next
/// frame erases.
/// </para>
/// <para>
/// Two commands stay in the console for now and say so when they are typed here: <c>/review</c> runs a turn on
/// the reviewer's model and <c>/undo</c> needs the checkpoint journal, both of which live in the console loop's
/// plumbing. A notice that names the reason is better than a command that silently does nothing, or one that
/// pretends to work.
/// </para>
/// </remarks>
internal sealed class TuiSessionActions : ITuiActions
{
    private readonly AgentSession _session;
    private readonly CliOptions _cli;
    private readonly string _path;
    private readonly TranscriptBuilder _transcript;
    private readonly Func<AgentReport?>? _lastReport;
    private readonly ITurnCheckpointJournal? _checkpoints;
    private readonly TuiReviewer? _reviewer;

    /// <summary>
    /// Creates the port.
    /// </summary>
    /// <param name="session">The conversation the answers come from.</param>
    /// <param name="cli">The parsed command line, for the role models and the session switches.</param>
    /// <param name="path">The transcript path, for <c>/session</c>.</param>
    /// <param name="transcript">Where the answers are written.</param>
    /// <param name="lastReport">The last turn's report, for <c>/files</c>; null before the first turn.</param>
    /// <param name="checkpoints">The checkpoint journal, for <c>/undo</c>; null leaves the command in the console.</param>
    /// <param name="reviewer">The reviewer, for <c>/review</c>; null leaves the command in the console.</param>
    public TuiSessionActions(
        AgentSession session,
        CliOptions cli,
        string path,
        TranscriptBuilder transcript,
        Func<AgentReport?>? lastReport = null,
        ITurnCheckpointJournal? checkpoints = null,
        TuiReviewer? reviewer = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(transcript);

        _session = session;
        _cli = cli;
        _path = path;
        _transcript = transcript;
        _lastReport = lastReport;
        _checkpoints = checkpoints;
        _reviewer = reviewer;
    }

    /// <inheritdoc />
    public ValueTask RunAsync(TuiCommandKind kind, string argument, CancellationToken cancellationToken)
    {
        var transcript = _transcript;
        switch (kind)
        {
            case TuiCommandKind.Model:
                RunModel(transcript, argument);
                break;
            case TuiCommandKind.Roles:
                RunRoles(transcript);
                break;
            case TuiCommandKind.Compact:
                RunCompact(transcript, argument);
                break;
            case TuiCommandKind.Budget:
                RunBudget(transcript, argument);
                break;
            case TuiCommandKind.Usage:
                RunUsage(transcript);
                break;
            case TuiCommandKind.Cost:
                RunCost(transcript);
                break;
            case TuiCommandKind.Files:
                RunFiles(transcript);
                break;
            case TuiCommandKind.Session:
                transcript.AddNotice(
                    NoticeKind.Info,
                    _cli.SaveSession ? $"session: {_path}" : "session saving is off (--no-session)");
                break;
            case TuiCommandKind.Roots:
                foreach (var line in Lines(RootListing.DescribeForConsole(_session.Workspace)))
                {
                    transcript.AddNotice(NoticeKind.Info, line);
                }

                break;
            case TuiCommandKind.Undo when _checkpoints is not null:
                TuiUndo.Run(_checkpoints, transcript);
                break;
            case TuiCommandKind.Undo:
                NotPorted(transcript, kind);
                break;
            case TuiCommandKind.Review:
                return RunReviewAsync(transcript, argument, cancellationToken);
            default:
                NotPorted(transcript, kind);
                break;
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask RunReviewAsync(
        TranscriptBuilder transcript,
        string focus,
        CancellationToken cancellationToken)
    {
        if (_reviewer is null)
        {
            NotPorted(transcript, TuiCommandKind.Review);
            return;
        }

        transcript.AddNotice(NoticeKind.Info, $"review: {_reviewer.Model.QualifiedName} (read-only, in this transcript)");
        try
        {
            var report = await _reviewer.RunAsync(focus, transcript, cancellationToken).ConfigureAwait(false);
            transcript.AddNotice(NoticeKind.Info, $"review finished: {report.Outcome}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            transcript.AddNotice(NoticeKind.Info, "review cancelled; the session is unchanged");
        }
    }

    private static void NotPorted(TranscriptBuilder transcript, TuiCommandKind kind) =>
        transcript.AddNotice(
            NoticeKind.Info,
            $"/{kind.ToString().ToLowerInvariant()} still runs in the console surface: it needs the agent's own turn (/review) or the checkpoint journal (/undo)");

    private void RunModel(TranscriptBuilder transcript, string argument)
    {
        if (argument.Length == 0)
        {
            transcript.AddNotice(NoticeKind.Info, $"model: {_session.ActiveModel.QualifiedName}");
            return;
        }

        if (ModelCatalog.TryParseQualified(argument, out var qualified) && qualified is not null)
        {
            _session.SwitchModel(qualified);
            transcript.AddNotice(NoticeKind.Info, $"model: {_session.ActiveModel.QualifiedName}");
            return;
        }

        if (ModelCatalog.TryResolveAlias(argument, out var provider, out var modelId))
        {
            _session.SwitchModel(ModelCatalog.DescriptorFor(provider, modelId));
            transcript.AddNotice(NoticeKind.Info, $"model: {_session.ActiveModel.QualifiedName}");
            return;
        }

        transcript.AddNotice(
            NoticeKind.Info,
            $"unknown model '{argument}'; use provider:model, an alias, or /model with no argument to see the active one");
    }

    private void RunRoles(TranscriptBuilder transcript)
    {
        foreach (var role in AgentRoles.All)
        {
            var value = AgentRoles.For(_cli, role) is { } model
                ? model.QualifiedName
                : $"{_session.ActiveModel.QualifiedName} (session model)";
            transcript.AddNotice(NoticeKind.Info, $"{AgentRoles.Label(role)}: {value}");
        }
    }

    private void RunCompact(TranscriptBuilder transcript, string argument)
    {
        var keep = 8;
        if (argument.Length > 0 && int.TryParse(argument, out var parsed) && parsed > 0)
        {
            keep = parsed;
        }

        var removed = _session.Compact(keep);
        transcript.AddNotice(
            NoticeKind.Compaction,
            removed == 0
                ? "nothing to compact: the transcript already fits"
                : $"compacted: dropped {removed} old message(s), kept the system prompts and the last {keep}");
    }

    private void RunBudget(TranscriptBuilder transcript, string argument)
    {
        if (argument.Length == 0)
        {
            var ceiling = _session.MaxTotalTokens ?? _cli.MaxTotalTokens;
            transcript.AddNotice(
                NoticeKind.Info,
                ceiling >= long.MaxValue
                    ? $"budget: unlimited ({_session.TokensSpent:n0} spent)"
                    : $"budget: {ceiling:n0} ({_session.TokensSpent:n0} spent)");
            return;
        }

        if (string.Equals(argument, "unlimited", StringComparison.OrdinalIgnoreCase))
        {
            _session.MaxTotalTokens = long.MaxValue;
            transcript.AddNotice(NoticeKind.Info, "budget: unlimited for this session");
            return;
        }

        var raising = argument[0] == '+';
        var digits = raising ? argument[1..].Trim() : argument;
        if (!long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            transcript.AddNotice(NoticeKind.Info, "usage: /budget <tokens> | +<tokens> | unlimited");
            return;
        }

        if (raising)
        {
            var raised = _session.RaiseBudget(amount, _cli.MaxTotalTokens);
            transcript.AddNotice(NoticeKind.Info, $"budget: {raised:n0} for this session");
            return;
        }

        _session.MaxTotalTokens = amount;
        transcript.AddNotice(NoticeKind.Info, $"budget: {amount:n0} for this session");
    }

    private void RunUsage(TranscriptBuilder transcript)
    {
        var usage = _session.UsageByModel;
        if (usage.Count == 0)
        {
            transcript.AddNotice(NoticeKind.Info, "no usage reported yet");
            return;
        }

        foreach (var row in usage)
        {
            transcript.AddNotice(
                NoticeKind.Info,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{row.ModelId}: {row.InputTokens:n0} in / {row.OutputTokens:n0} out, {row.Turns} turn(s)"));
        }

        transcript.AddNotice(NoticeKind.Info, $"total: {_session.TotalUsage}");
    }

    private void RunCost(TranscriptBuilder transcript)
    {
        var report = CostReport.Create(_session.UsageByModel);
        if (report.Lines.Count == 0)
        {
            transcript.AddNotice(NoticeKind.Info, "no usage reported yet, so no cost is known");
            return;
        }

        transcript.AddNotice(
            NoticeKind.Info,
            string.Create(
                CultureInfo.InvariantCulture,
                $"prices as of {ModelPricing.AsOf:yyyy-MM-dd}, {ModelPricing.Currency} per million tokens"));

        foreach (var line in report.Lines)
        {
            var priced = line.Cost is { } cost
                ? string.Create(CultureInfo.InvariantCulture, $"{cost:0.####}")
                : "unpriced";

            transcript.AddNotice(
                NoticeKind.Info,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{line.Usage.ModelId}: {priced} ({line.Usage.InputTokens:n0} in / {line.Usage.OutputTokens:n0} out)"));
        }

        transcript.AddNotice(
            NoticeKind.Info,
            string.Create(CultureInfo.InvariantCulture, $"total: {report.Total:0.####} {ModelPricing.Currency}"));
    }

    private void RunFiles(TranscriptBuilder transcript)
    {
        var last = _lastReport?.Invoke();
        if (last is null)
        {
            transcript.AddNotice(NoticeKind.Info, "no turn has run yet");
            return;
        }

        var files = last.FilesTouched;
        var commands = last.CommandsRun;
        if (files.Count == 0 && commands.Count == 0)
        {
            transcript.AddNotice(NoticeKind.Info, "the last turn changed no files and ran no commands");
            return;
        }

        foreach (var file in files)
        {
            transcript.AddNotice(NoticeKind.Info, $"file: {file}");
        }

        foreach (var command in commands)
        {
            transcript.AddNotice(NoticeKind.Info, $"command: {command}");
        }
    }

    private static string[] Lines(string text) =>
        text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
