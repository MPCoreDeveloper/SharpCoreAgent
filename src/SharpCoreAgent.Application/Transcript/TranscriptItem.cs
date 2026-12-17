using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Application.Transcript;

/// <summary>
/// One entry in the transcript a surface renders.
/// </summary>
/// <remarks>
/// The block vocabulary is deliberately UI-agnostic: no ANSI, no console type, no HTML. A terminal, a
/// browser page and a desktop window all render the same items, which is what stops three surfaces from
/// telling three different stories about one session. Every item is immutable; the builder replaces an
/// item with a copy when a stream appends to it, so a renderer can hold an item without watching it
/// change underneath.
/// </remarks>
#pragma warning disable S2094 // The base type exists to give the blocks one name and one pattern arm; it carries no data, and making it an interface would lose the `with` expression and the closed hierarchy.
public abstract record TranscriptItem;
#pragma warning restore S2094

/// <summary>
/// What the developer asked for.
/// </summary>
public sealed record UserMessageItem : TranscriptItem
{
    /// <summary>Gets the prompt text as it was submitted.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the images attached to the prompt, named for display; the bytes live in the message.</summary>
    public IReadOnlyList<string> ImageNames { get; init; } = [];
}

/// <summary>
/// The model's answer text, grown as deltas arrive.
/// </summary>
public sealed record AssistantTextItem : TranscriptItem
{
    /// <summary>Gets the text accumulated so far.</summary>
    public required string Text { get; init; }
}

/// <summary>
/// The model's reasoning trace, kept apart from the answer so a surface can collapse it.
/// </summary>
public sealed record ThinkingItem : TranscriptItem
{
    /// <summary>Gets the reasoning text accumulated so far.</summary>
    public required string Text { get; init; }
}

/// <summary>
/// How a tool invocation ended.
/// </summary>
public enum ToolStatus
{
    /// <summary>The tool was requested and has not answered yet.</summary>
    Running,

    /// <summary>The tool answered without an error.</summary>
    Ok,

    /// <summary>The tool answered with an error.</summary>
    Failed,

    /// <summary>The developer refused the invocation, so the tool never ran.</summary>
    Refused,
}

/// <summary>
/// One tool invocation: the request, its streamed output and its outcome.
/// </summary>
public sealed record ToolCallItem : TranscriptItem
{
    /// <summary>Gets the provider-assigned call identifier.</summary>
    public required string CallId { get; init; }

    /// <summary>Gets the tool name exactly as the model wrote it.</summary>
    public required string ToolName { get; init; }

    /// <summary>Gets the raw arguments, unvalidated, for a surface that wants to show the detail.</summary>
    public required string ArgumentsJson { get; init; }

    /// <summary>Gets the output the tool streamed while it ran.</summary>
    public string Output { get; init; } = string.Empty;

    /// <summary>Gets how the invocation ended.</summary>
    public ToolStatus Status { get; init; } = ToolStatus.Running;

    /// <summary>Gets the one-line outcome the loop reported, when it reported one.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets how long the invocation took, measured from the request.</summary>
    public TimeSpan? Duration { get; init; }
}

/// <summary>
/// A destructive tool waiting for, or given, a decision.
/// </summary>
/// <remarks>
/// Approval is not an <see cref="AgentEvent"/>: it travels through <c>IToolApprover</c> and is answered by
/// the surface itself. The builder therefore gets it through <see cref="TranscriptBuilder.BeginApproval"/>
/// and <see cref="TranscriptBuilder.ResolveApproval"/>, which keeps the loop unchanged while still letting
/// every surface show the same block.
/// </remarks>
public sealed record ApprovalItem : TranscriptItem
{
    /// <summary>Gets the builder-assigned identifier the decision is recorded against.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the tool awaiting a decision.</summary>
    public required string ToolName { get; init; }

    /// <summary>Gets the one-line summary the approver was given.</summary>
    public required string Summary { get; init; }

    /// <summary>Gets the raw arguments, shown when the developer asks for detail.</summary>
    public required string ArgumentsJson { get; init; }

    /// <summary>Gets the change the call would make, typically a unified diff, when the tool supplied one.</summary>
    public string? Preview { get; init; }

    /// <summary>Gets the decision, or <see langword="null"/> while the question is open.</summary>
    public ApprovalOutcome? Outcome { get; init; }
}

/// <summary>
/// What kind of note a <see cref="NoticeItem"/> carries.
/// </summary>
public enum NoticeKind
{
    /// <summary>Something the developer should know, with no action attached.</summary>
    Info,

    /// <summary>Older messages were dropped so the next request fits the context window.</summary>
    Compaction,

    /// <summary>The turn moved to the fallback model.</summary>
    Fallback,

    /// <summary>A result was shortened to respect the budget.</summary>
    Truncated,
}

/// <summary>
/// A short, non-fatal message from the loop: a fallback, a compaction, a truncation.
/// </summary>
public sealed record NoticeItem : TranscriptItem
{
    /// <summary>Gets the kind of note, so a surface can pick a glyph without parsing text.</summary>
    public required NoticeKind Kind { get; init; }

    /// <summary>Gets the text to show.</summary>
    public required string Text { get; init; }
}

/// <summary>
/// How the turn ended, with the report the caller also receives.
/// </summary>
public sealed record SummaryItem : TranscriptItem
{
    /// <summary>Gets the durable report: outcome, iterations, usage, files, commands, verification.</summary>
    public required AgentReport Report { get; init; }
}

/// <summary>
/// A failure the surface itself must show, such as a credential that is missing before a turn starts.
/// </summary>
public sealed record ErrorItem : TranscriptItem
{
    /// <summary>Gets the message to show.</summary>
    public required string Text { get; init; }
}

