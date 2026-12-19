using System.Text;
using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Tui;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The plain surface: it folds the turn's events with the same presenter the other surfaces use, and prints
/// each item that has settled as one linear line.
/// </summary>
/// <remarks>
/// <para>
/// It exists so <c>--plain</c> is a surface rather than a colour setting. The console observer streams text as
/// it arrives, which is right for a person watching and wrong for a pipe: a consumer gets half-sentences and a
/// screen reader gets a word at a time. This surface waits for an item to settle and prints it once.
/// </para>
/// <para>
/// Ordering is the whole contract, so items are emitted strictly in front of the cursor: if the first
/// unsettled item is a running tool, nothing behind it is printed either, because a log that reorders itself
/// is worse than a log that lags by one item.
/// </para>
/// </remarks>
internal sealed class PlainSurface : IAgentObserver
{
    private readonly TextWriter _output;
    private readonly bool _quiet;
    private readonly TranscriptBuilder _transcript = new();
    private int _emitted;

    /// <summary>
    /// Creates the surface.
    /// </summary>
    /// <param name="output">Where the lines go.</param>
    /// <param name="quiet">Whether thinking is suppressed, as <c>--quiet</c> does everywhere else.</param>
    internal PlainSurface(TextWriter output, bool quiet)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _quiet = quiet;
    }

    /// <summary>Gets the fold this surface prints, for a caller that wants the items as well.</summary>
    internal TranscriptBuilder Transcript => _transcript;

    /// <inheritdoc />
    public async ValueTask OnEventAsync(AgentEvent agentEvent, CancellationToken cancellationToken)
    {
        await _transcript.OnEventAsync(agentEvent, cancellationToken).ConfigureAwait(false);

        // A finished turn settles whatever is still growing: the answer is complete at that point, and leaving
        // it out would lose the last line of every stream.
        await FlushAsync(agentEvent is TurnFinished, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Prints every item that has settled since the last flush, in order.
    /// </summary>
    /// <param name="settled">Whether the turn finished, which settles the item still being written.</param>
    /// <param name="cancellationToken">Cancelled when the developer leaves.</param>
    /// <returns>The pending writes.</returns>
    internal async ValueTask FlushAsync(bool settled, CancellationToken cancellationToken)
    {
        var items = _transcript.Snapshot();

        // A capped transcript drops from the front, which would leave the cursor pointing past the end; a
        // surface that has lost its place starts again from what it has rather than repeating history.
        if (_emitted > items.Count)
        {
            _emitted = items.Count;
        }

        // The whole trailing run of text is held while the turn is running: the fold keeps one item per delta,
        // and printing a delta now would print a fragment that is never corrected.
        var limit = items.Count;
        if (!settled)
        {
            while (limit > _emitted && items[limit - 1] is AssistantTextItem or ThinkingItem)
            {
                limit--;
            }
        }

        while (_emitted < limit)
        {
            var item = items[_emitted];

            // Consecutive text (or thinking) is one line, not one line per delta: that is the whole promise of
            // this surface for a pipe or a screen reader.
            if (item is AssistantTextItem)
            {
                var text = new StringBuilder();
                while (_emitted < limit && items[_emitted] is AssistantTextItem part)
                {
                    text.Append(part.Text);
                    _emitted++;
                }

                item = new AssistantTextItem { Text = text.ToString() };
            }
            else if (item is ThinkingItem)
            {
                var text = new StringBuilder();
                while (_emitted < limit && items[_emitted] is ThinkingItem part)
                {
                    text.Append(part.Text);
                    _emitted++;
                }

                if (_quiet)
                {
                    continue;
                }

                item = new ThinkingItem { Text = text.ToString() };
            }
            else
            {
                // A tool or an approval that has not settled yet holds the queue: printing what comes after it
                // would reorder the log, and consuming it would lose it entirely.
                if (PlainRenderer.Line(item) is not { } settledLine)
                {
                    return;
                }

                _emitted++;
                await _output.WriteLineAsync(settledLine.AsMemory(), cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (PlainRenderer.Line(item) is not { } line)
            {
                continue;
            }

            await _output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }
}
