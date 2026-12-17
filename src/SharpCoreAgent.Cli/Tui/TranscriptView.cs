using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Turns transcript items into wrapped, styled lines, and answers which of them a viewport shows.
/// </summary>
/// <remarks>
/// The line list is cached against the presenter's version and the width: a frame that changed nothing rebuilds
/// nothing, which is what keeps a 60 fps session cheap. Wrapping happens once per item, not once per row, so a
/// long transcript does not re-wrap its history on every keystroke.
/// </remarks>
public sealed class TranscriptView
{
    private readonly BlockRendererRegistry _registry;
    private IReadOnlyList<StyledLine> _lines = [];
    private long _version = -1;
    private int _width = -1;

    /// <summary>
    /// Creates a view over a registry of block renderers.
    /// </summary>
    /// <param name="registry">The renderers.</param>
    public TranscriptView(BlockRendererRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <summary>
    /// Builds the lines for the current transcript, reusing the previous build when nothing changed.
    /// </summary>
    /// <param name="items">The items, in order.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <param name="version">The presenter's version.</param>
    /// <returns>The lines, with runs of blank lines collapsed and no trailing blank.</returns>
    public IReadOnlyList<StyledLine> Build(IReadOnlyList<TranscriptItem> items, BlockContext context, long version)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(context);

        if (version == _version && context.Width == _width)
        {
            return _lines;
        }

        var lines = new List<StyledLine>(items.Count * 3);
        foreach (var item in items)
        {
            foreach (var line in _registry.Render(item, context))
            {
                if (line.Width == 0 && lines.Count > 0 && lines[^1].Width == 0)
                {
                    continue;
                }

                lines.Add(line);
            }
        }

        while (lines.Count > 0 && lines[^1].Width == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        _lines = lines;
        _version = version;
        _width = context.Width;
        return _lines;
    }

    /// <summary>
    /// Chooses the rows a viewport shows.
    /// </summary>
    /// <param name="lineCount">How many lines the transcript has.</param>
    /// <param name="height">How many rows the region has.</param>
    /// <param name="scrollOffset">The first visible line when not following the tail.</param>
    /// <param name="followTail">Whether the view sticks to the newest line.</param>
    /// <returns>The first line and the number of lines to draw.</returns>
    public static (int Start, int Count) Viewport(int lineCount, int height, int scrollOffset, bool followTail)
    {
        if (lineCount <= 0 || height <= 0)
        {
            return (0, 0);
        }

        if (followTail)
        {
            var start = Math.Max(0, lineCount - height);
            return (start, Math.Min(height, lineCount - start));
        }

        var offset = Math.Clamp(scrollOffset, 0, Math.Max(0, lineCount - height));
        return (offset, Math.Min(height, lineCount - offset));
    }
}
