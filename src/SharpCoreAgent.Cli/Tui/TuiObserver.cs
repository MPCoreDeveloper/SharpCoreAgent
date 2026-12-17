using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The full-screen surface's <see cref="IAgentObserver"/>: it forwards every event into the transcript and
/// tells the renderer that the frame is stale.
/// </summary>
/// <remarks>
/// <para>
/// There is deliberately almost nothing here. The fold lives in <see cref="TranscriptBuilder"/>, which is
/// tested on its own and shared with the web and desktop surfaces; this class adds the one thing a painter
/// needs and a presenter must not know about — a counter that changes when the transcript does, so the loop
/// can skip a frame when nothing happened and repaint when something did.
/// </para>
/// <para>
/// It never blocks the response stream: the builder buffers deltas and rewrites a suffix in place, so an event
/// costs a string append and an integer increment. A frame that takes sixteen milliseconds must not be able
/// to stall the socket that feeds it.
/// </para>
/// </remarks>
public sealed class TuiObserver : IAgentObserver
{
    private readonly TranscriptBuilder _builder;
    private long _dirty;

    /// <summary>
    /// Creates an observer over a builder.
    /// </summary>
    /// <param name="builder">The transcript to feed.</param>
    public TuiObserver(TranscriptBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        _builder = builder;
    }

    /// <summary>Gets the transcript.</summary>
    public TranscriptBuilder Transcript => _builder;

    /// <summary>Gets a value indicating whether the last event changed the transcript.</summary>
    public bool IsDirty => Interlocked.Read(ref _dirty) != _builder.Version;

    /// <summary>Gets the number of events that changed the transcript since the last frame.</summary>
    public long DirtyVersion => Interlocked.Read(ref _dirty);

    /// <inheritdoc />
    public async ValueTask OnEventAsync(AgentEvent agentEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agentEvent);

        // The builder ignores an event it does not know (a newer agent talking to an older surface), and so
        // does this: forgetting to handle a future event must leave a session readable, not crash it.
        //
        // `_dirty` is deliberately *not* updated here. It records the version the last frame drew, so an event
        // makes the surface stale and only a repaint makes it current again; stamping it here would mean the
        // loop never sees a reason to draw.
        await _builder.OnEventAsync(agentEvent, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Marks the current transcript as drawn.
    /// </summary>
    public void MarkClean() => Interlocked.Exchange(ref _dirty, _builder.Version);

    /// <summary>
    /// Says how many items the transcript holds.
    /// </summary>
    /// <returns>The count.</returns>
    public int Count => _builder.Snapshot().Count;
}
