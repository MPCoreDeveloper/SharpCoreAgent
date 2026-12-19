namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Renders markdown into styled lines: headings, paragraphs with inline styles, lists, quotes, rules, code and
/// tables.
/// </summary>
/// <remarks>
/// The renderer owns no state and caches nothing; <see cref="TranscriptView"/> caches the result per presenter
/// version, so one parse per change is enough. Code blocks are truncated rather than wrapped, because wrapping
/// a line of code changes what it says.
/// </remarks>
public sealed class MarkdownRenderer
{
    private readonly ISyntaxHighlighter _highlighter;

    /// <summary>
    /// Creates a renderer.
    /// </summary>
    /// <param name="highlighter">The code highlighter; <see cref="RegexSyntaxHighlighter"/> when null.</param>
    public MarkdownRenderer(ISyntaxHighlighter? highlighter = null) =>
        // Roslyn when this build can reach it, the scanner otherwise: the renderer cannot tell them apart.
        _highlighter = highlighter ?? SyntaxHighlighters.Default;

    /// <summary>
    /// Renders markdown.
    /// </summary>
    /// <param name="markdown">The markdown text.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <returns>The lines; one blank line after each block.</returns>
    public IReadOnlyList<StyledLine> Render(string markdown, BlockContext context)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(context);

        var lines = new List<StyledLine>();
        foreach (var block in MarkdownParser.Parse(markdown))
        {
            switch (block.Kind)
            {
                case MarkdownBlockKind.Paragraph:
                    AddWrapped(lines, block.Text, context, context.Theme.Text, string.Empty, string.Empty);
                    break;

                case MarkdownBlockKind.Heading:
                    RenderHeading(lines, block, context);
                    break;

                case MarkdownBlockKind.ListItem:
                    RenderListItem(lines, block, context);
                    break;

                case MarkdownBlockKind.Quote:
                    RenderQuote(lines, block, context);
                    break;

                case MarkdownBlockKind.Rule:
                    lines.Add(StyledLine.Of(
                        new string(context.Glyphs.IsAscii ? '-' : '─', context.Width),
                        context.Theme.Accents.Muted));
                    break;

                case MarkdownBlockKind.Code:
                    RenderCode(lines, block, context);
                    break;

                case MarkdownBlockKind.Table:
                    RenderTable(lines, block, context);
                    break;
            }

            lines.Add(StyledLine.Empty);
        }

        return lines;
    }

    private static void RenderHeading(List<StyledLine> lines, MarkdownBlock block, BlockContext context)
    {
        var hashes = new string('#', Math.Clamp(block.Level, 1, 6)) + " ";
        var styled = new List<StyledSpan> { new(hashes, context.Theme.Accents.Muted) };
        foreach (var span in MarkdownInline.Parse(block.Text, context.Theme, context.Theme.Accents.Act))
        {
            styled.Add(span with { Style = span.Style | CellStyle.Bold });
        }

        AddWrapped(lines, styled, context);
    }

    private static void RenderListItem(List<StyledLine> lines, MarkdownBlock block, BlockContext context)
    {
        var indent = new string(' ', Math.Max(0, (block.Level - 1) * 2));
        var bullet = context.Glyphs.IsAscii ? "- " : "• ";
        AddWrapped(
            lines,
            block.Text,
            context,
            context.Theme.Text,
            indent + bullet,
            indent + new string(' ', TextWidth.Measure(bullet)));
    }

    private static void RenderQuote(List<StyledLine> lines, MarkdownBlock block, BlockContext context)
    {
        var gutter = context.Glyphs.Gutter + " ";
        var styled = MarkdownInline.Parse(block.Text, context.Theme, context.Theme.Accents.Muted)
            .Select(span => span with { Style = span.Style | CellStyle.Dim })
            .ToList();
        AddWrapped(lines, styled, context, gutter, new string(' ', TextWidth.Measure(gutter)));
    }

    private void RenderCode(List<StyledLine> lines, MarkdownBlock block, BlockContext context)
    {
        var language = RegexSyntaxHighlighter.Detect(block.Language);
        var room = Math.Max(1, context.Width - 2);
        var codeLines = block.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();

        if (codeLines.Count > 200)
        {
            lines.Add(StyledLine.Of($"  … {codeLines.Count - 200} more line(s)", context.Theme.Accents.Muted));
            codeLines = codeLines.Take(200).ToList();
        }

        foreach (var raw in codeLines)
        {
            var text = TextWidth.Truncate(raw, room);
            var styled = new List<StyledSpan> { new("  ", context.Theme.Text, context.Theme.Raised) };
            foreach (var span in _highlighter.Highlight(text, language, context.Theme.Syntax, context.Theme.Text))
            {
                styled.Add(span with { Background = context.Theme.Raised });
            }

            lines.Add(new StyledLine(styled));
        }
    }

    private static void RenderTable(List<StyledLine> lines, MarkdownBlock block, BlockContext context)
    {
        var rows = block.Rows ?? [];
        if (rows.Count == 0)
        {
            return;
        }

        var cells = rows.Select(SplitCells).ToList();
        var columns = cells.Max(row => row.Count);
        var widths = new int[columns];
        foreach (var row in cells)
        {
            for (var column = 0; column < row.Count; column++)
            {
                widths[column] = Math.Max(widths[column], TextWidth.Measure(row[column]));
            }
        }

        // Shrink the widest column until the table fits, so a table is never wider than the transcript.
        var budget = Math.Max(columns * 3, context.Width - (columns - 1));
        while (widths.Sum() > budget)
        {
            var widest = Array.IndexOf(widths, widths.Max());
            if (widths[widest] <= 3)
            {
                break;
            }

            widths[widest]--;
        }

        for (var index = 0; index < cells.Count; index++)
        {
            var row = cells[index];
            var spans = new List<StyledSpan>();
            for (var column = 0; column < columns; column++)
            {
                var text = column < row.Count ? row[column] : string.Empty;
                text = TextWidth.Truncate(text, widths[column]);
                var padding = new string(' ', Math.Max(0, widths[column] - TextWidth.Measure(text)));
                var style = index == 0 ? CellStyle.Bold : CellStyle.None;
                spans.Add(new StyledSpan(
                    text + padding,
                    index == 0 ? context.Theme.Accents.Act : context.Theme.Text,
                    null,
                    style));
                if (column < columns - 1)
                {
                    spans.Add(new StyledSpan(" ", context.Theme.Accents.Muted));
                }
            }

            lines.Add(new StyledLine(spans));

            if (index == 0)
            {
                var rule = new List<StyledSpan>();
                for (var column = 0; column < columns; column++)
                {
                    rule.Add(new StyledSpan(
                        new string(context.Glyphs.IsAscii ? '-' : '─', widths[column]),
                        context.Theme.Accents.Muted));
                    if (column < columns - 1)
                    {
                        rule.Add(new StyledSpan(" ", context.Theme.Accents.Muted));
                    }
                }

                lines.Add(new StyledLine(rule));
            }
        }
    }

    private static List<string> SplitCells(string row)
    {
        var trimmed = row.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return [.. trimmed.Split('|').Select(cell => cell.Trim())];
    }

    private static void AddWrapped(
        List<StyledLine> lines,
        string text,
        BlockContext context,
        Rgb color,
        string prefix,
        string indent) =>
        AddWrapped(lines, MarkdownInline.Parse(text, context.Theme, color), context, prefix, indent);

    private static void AddWrapped(
        List<StyledLine> lines,
        IReadOnlyList<StyledSpan> spans,
        BlockContext context,
        string prefix = "",
        string indent = "")
    {
        var room = Math.Max(1, context.Width - TextWidth.Measure(prefix));
        var wrapped = MarkdownInline.Wrap(spans, room);
        for (var index = 0; index < wrapped.Count; index++)
        {
            var lead = index == 0 ? prefix : indent;
            if (lead.Length == 0)
            {
                lines.Add(wrapped[index]);
                continue;
            }

            var withLead = new List<StyledSpan>(wrapped[index].Spans.Count + 1)
            {
                new(lead, context.Theme.Accents.Muted),
            };
            withLead.AddRange(wrapped[index].Spans);
            lines.Add(new StyledLine(withLead));
        }
    }
}

