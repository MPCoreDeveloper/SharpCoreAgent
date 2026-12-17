using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Tools;

namespace SharpCoreAgent.Application.Transcript;

/// <summary>
/// Folds the agent's event stream into the ordered list of items every surface renders.
/// </summary>
/// <remarks>
/// <para>
/// This is the one place that decides what a delta means: whether it continues the answer, closes a
/// reasoning block, belongs to a running tool, or starts a new block. A terminal, a browser page and a
/// desktop window that each re-derived that from raw events would disagree the first time a provider
/// interleaved thinking with text.
/// </para>
/// <para>
/// Streaming is buffered: deltas accumulate in a <see cref="StringBuilder"/> and are written into an item
/// when the block changes or a surface asks for a snapshot. Appending per token would copy the whole text
/// each time, which is quadratic in a long answer; this is linear and still immutable from the outside.
/// </para>
/// <para>
/// Every mutation is guarded by a <see cref="Lock"/>: the loop awaits the observer on its own thread while a
/// renderer may take a snapshot on the UI thread.
/// </para>
/// </remarks>
public sealed class TranscriptBuilder : IAgentObserver
{
    /// <summary>The number of items a transcript keeps before the oldest are dropped.</summary>
    public const int DefaultMaxItems = 2_000;

    private readonly TimeProvider _time;
    private readonly int _maxItems;
    private readonly Lock _gate = new();
    private readonly List<TranscriptItem> _items = [];
    private readonly ReadOnlyCollection<TranscriptItem> _view;
    private readonly Dictionary<string, int> _tools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _started = new(StringComparer.Ordinal);
    private readonly StringBuilder _pending = new();
    private PendingBlock _pendingBlock;
    private int _pendingIndex = -1;
    private string _pendingTool = string.Empty;
    private int _approvals;
    private long _version;
    private bool _trimmed;

    /// <summary>
    /// Creates a builder.
    /// </summary>
    /// <param name="time">The clock used for tool durations; the system clock when null.</param>
    /// <param name="maxItems">How many items the transcript keeps; the oldest are dropped beyond it.</param>
    public TranscriptBuilder(TimeProvider? time = null, int maxItems = DefaultMaxItems)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxItems, 16);
        _time = time ?? TimeProvider.System;
        _maxItems = maxItems;
        _view = _items.AsReadOnly();
    }

    /// <summary>
    /// Gets a value that changes on every mutation, so a renderer can skip a frame that would paint the same cells.
    /// </summary>
    public long Version => Volatile.Read(ref _version);

    /// <summary>
    /// Gets the transcript as it stands, materialising any buffered deltas.
    /// </summary>
    /// <returns>A read-only view over the live list; take a snapshot per frame, not per token.</returns>
    public IReadOnlyList<TranscriptItem> Snapshot()
    {
        lock (_gate)
        {
            Flush();
            return _view;
        }
    }

    /// <summary>
    /// Adds the prompt the developer submitted, which is the first item of a turn.
    /// </summary>
    /// <param name="text">The prompt text.</param>
    /// <param name="imageNames">The attached images' names, or null for a text-only prompt.</param>
    public void AddUserPrompt(string text, IReadOnlyList<string>? imageNames = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            Flush();
            Append(new UserMessageItem { Text = text, ImageNames = imageNames ?? [] });
        }
    }

    /// <summary>
    /// Adds a short note from the surface rather than from the loop.
    /// </summary>
    /// <param name="kind">What kind of note it is.</param>
    /// <param name="text">The text to show.</param>
    public void AddNotice(NoticeKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            AddNoticeLocked(kind, text);
        }
    }

    /// <summary>
    /// Adds a failure the surface must show, such as a missing credential before a turn starts.
    /// </summary>
    /// <param name="text">The message.</param>
    public void AddError(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            Flush();
            Append(new ErrorItem { Text = text });
        }
    }

    /// <summary>
    /// Records that a destructive tool is waiting for a decision.
    /// </summary>
    /// <param name="request">What the approver was shown.</param>
    /// <returns>The item the surface should render; its <see cref="ApprovalItem.Id"/> answers the question.</returns>
    public ApprovalItem BeginApproval(ToolApprovalRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_gate)
        {
            Flush();
            var id = string.Create(CultureInfo.InvariantCulture, $"approval-{++_approvals}");
            var item = new ApprovalItem
            {
                Id = id,
                ToolName = request.ToolName,
                Summary = request.Summary,
                ArgumentsJson = request.ArgumentsJson,
                Preview = request.Preview,
            };
            Append(item);
            return item;
        }
    }

    /// <summary>
    /// Records the developer's decision on an open approval.
    /// </summary>
    /// <param name="approvalId">The identifier <see cref="BeginApproval"/> returned.</param>
    /// <param name="outcome">What the developer answered.</param>
    /// <returns><see langword="true"/> when an open approval with that identifier was found.</returns>
    public bool ResolveApproval(string approvalId, ApprovalOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(approvalId);
        lock (_gate)
        {
            Flush();
            for (var index = _items.Count - 1; index >= 0; index--)
            {
                if (_items[index] is ApprovalItem approval
                    && string.Equals(approval.Id, approvalId, StringComparison.Ordinal))
                {
                    _items[index] = approval with { Outcome = outcome };
                    Bump();
                    return true;
                }
            }

            return false;
        }
    }


    /// <inheritdoc />
    public ValueTask OnEventAsync(AgentEvent agentEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agentEvent);

        lock (_gate)
        {
            switch (agentEvent)
            {
                case AgentThinkingDelta thinking:
                    AppendDelta(PendingBlock.Thinking, thinking.Text, toolCallId: null);
                    break;

                case AgentTextDelta text:
                    AppendDelta(PendingBlock.Text, text.Text, toolCallId: null);
                    break;

                case ToolRequested requested:
                    StartTool(requested);
                    break;

                case ToolOutputDelta output:
                    AppendDelta(PendingBlock.ToolOutput, output.Text, output.CallId);
                    break;

                case ToolFinished finished:
                    FinishTool(finished);
                    break;

                case ContextCompacted compacted:
                    AddNoticeLocked(
                        NoticeKind.Compaction,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"context: dropped {compacted.Dropped} old message(s), kept the last {compacted.Kept}"));
                    break;

                case FallbackAttempted fallback:
                    AddNoticeLocked(NoticeKind.Fallback, $"fallback: {fallback.Fallback}");
                    break;

                case TurnFinished done:
                    Flush();
                    Append(new SummaryItem { Report = done.Report });
                    Trim();
                    break;

                case TurnStarted:
                    Flush();
                    break;
            }
        }

        return ValueTask.CompletedTask;
    }

    private void AppendDelta(PendingBlock block, string text, string? toolCallId)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var sameTarget = block != PendingBlock.ToolOutput
            || string.Equals(toolCallId, _pendingTool, StringComparison.Ordinal);

        if (_pendingBlock != block || !sameTarget)
        {
            Flush();
            _pendingBlock = block;

            if (block == PendingBlock.ToolOutput)
            {
                if (toolCallId is null || !_tools.TryGetValue(toolCallId, out var toolIndex))
                {
                    _pendingBlock = PendingBlock.None;
                    return;
                }

                _pendingIndex = toolIndex;
                _pendingTool = toolCallId;
            }
            else
            {
                _items.Add(block == PendingBlock.Text
                    ? new AssistantTextItem { Text = string.Empty }
                    : new ThinkingItem { Text = string.Empty });
                _pendingIndex = _items.Count - 1;
                _pendingTool = string.Empty;
                Bump();
            }
        }

        _pending.Append(text);
        Bump();
    }


    private void StartTool(ToolRequested requested)
    {
        Flush();
        if (_tools.ContainsKey(requested.CallId))
        {
            return;
        }

        _items.Add(new ToolCallItem
        {
            CallId = requested.CallId,
            ToolName = requested.ToolName,
            ArgumentsJson = requested.ArgumentsJson,
        });
        _tools[requested.CallId] = _items.Count - 1;
        _started[requested.CallId] = _time.GetTimestamp();
        Bump();
    }

    private void FinishTool(ToolFinished finished)
    {
        Flush();
        if (!_tools.TryGetValue(finished.CallId, out var index)
            || index < 0
            || index >= _items.Count
            || _items[index] is not ToolCallItem item)
        {
            return;
        }

        var duration = _started.Remove(finished.CallId, out var started)
            ? _time.GetElapsedTime(started)
            : (TimeSpan?)null;

        _items[index] = item with
        {
            Status = finished.IsError ? ToolStatus.Failed : ToolStatus.Ok,
            Summary = string.IsNullOrWhiteSpace(finished.Summary) ? null : finished.Summary,
            Duration = duration,
        };
        Bump();
    }

    private void Flush()
    {
        if (_pendingBlock == PendingBlock.None)
        {
            return;
        }

        if (_pending.Length > 0 && _pendingIndex >= 0 && _pendingIndex < _items.Count)
        {
            var text = _pending.ToString();
            switch (_pendingBlock)
            {
                case PendingBlock.Text when _items[_pendingIndex] is AssistantTextItem answer:
                    _items[_pendingIndex] = answer with { Text = string.Concat(answer.Text, text) };
                    break;

                case PendingBlock.Thinking when _items[_pendingIndex] is ThinkingItem thinking:
                    _items[_pendingIndex] = thinking with { Text = string.Concat(thinking.Text, text) };
                    break;

                case PendingBlock.ToolOutput when _items[_pendingIndex] is ToolCallItem tool:
                    _items[_pendingIndex] = tool with { Output = string.Concat(tool.Output, text) };
                    break;
            }
        }

        _pending.Clear();
        _pendingBlock = PendingBlock.None;
        _pendingIndex = -1;
        _pendingTool = string.Empty;
        Bump();
    }

    private void AddNoticeLocked(NoticeKind kind, string text)
    {
        Flush();
        Append(new NoticeItem { Kind = kind, Text = text });
    }

    private void Append(TranscriptItem item)
    {
        _items.Add(item);
        Bump();
    }

    private void Trim()
    {
        if (_items.Count <= _maxItems)
        {
            return;
        }

        _items.RemoveRange(0, _items.Count - _maxItems);
        _tools.Clear();
        _started.Clear();
        _pendingBlock = PendingBlock.None;
        _pendingIndex = -1;
        _pending.Clear();

        if (!_trimmed)
        {
            _items.Insert(0, new NoticeItem
            {
                Kind = NoticeKind.Truncated,
                Text = string.Create(
                    CultureInfo.InvariantCulture,
                    $"older transcript items were dropped; the last {_maxItems} are kept"),
            });
            _trimmed = true;
        }

        Bump();
    }

    private void Bump() => Interlocked.Increment(ref _version);

    private enum PendingBlock
    {
        None,
        Text,
        Thinking,
        ToolOutput,
    }
}

