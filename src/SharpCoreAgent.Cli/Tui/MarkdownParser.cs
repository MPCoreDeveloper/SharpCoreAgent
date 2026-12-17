using System.Text;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The block kinds the markdown subset recognises.
/// </summary>
public enum MarkdownBlockKind
{
    /// <summary>A paragraph of inline text.</summary>
    Paragraph,

    /// <summary>A heading, with <see cref="MarkdownBlock.Level"/> 1–6.</summary>
    Heading,

    /// <summary>A list item, with <see cref="MarkdownBlock.Level"/> for nesting.</summary>
    ListItem,

    /// <summary>A block quote.</summary>
    Quote,

    /// <summary>A horizontal rule.</summary>
    Rule,

    /// <summary>A fenced code block, with <see cref="MarkdownBlock.Language"/>.</summary>
    Code,

    /// <summary>A table; rows are pipe-separated text.</summary>
    Table,
}

/// <summary>
/// One parsed markdown block.
/// </summary>
/// <param name="Kind">The block kind.</param>
/// <param name="Text">The text, for everything but <see cref="MarkdownBlockKind.Table"/>.</param>
/// <param name="Level">The heading level or the list indent.</param>
/// <param name="Language">The fence language, when there is one.</param>
/// <param name="Rows">The table rows, when the block is a table.</param>
public sealed record MarkdownBlock(
    MarkdownBlockKind Kind,
    string Text = "",
    int Level = 0,
    string? Language = null,
    IReadOnlyList<string>? Rows = null);

/// <summary>
/// Parses the markdown subset an answer actually uses: headings, paragraphs, lists, quotes, rules, fenced code
/// and tables.
/// </summary>
/// <remarks>
/// Anything it does not recognise is a paragraph, so a construct this build has never heard of renders as its
/// own text instead of disappearing. The parser is line-based and deterministic; it never inspects the theme.
/// </remarks>
public static class MarkdownParser
{
    /// <summary>
    /// Parses markdown into blocks.
    /// </summary>
    /// <param name="markdown">The text.</param>
    /// <returns>The blocks, in order.</returns>
    public static IReadOnlyList<MarkdownBlock> Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var blocks = new List<MarkdownBlock>();
        var paragraph = new StringBuilder();
        var index = 0;

        while (index < lines.Length)
        {
            var line = lines[index];

            if (TryFence(line, out var fence, out var language))
            {
                FlushParagraph(blocks, paragraph);
                var code = new StringBuilder();
                index++;
                while (index < lines.Length && !IsClosingFence(lines[index], fence))
                {
                    if (code.Length > 0)
                    {
                        code.Append('\n');
                    }

                    code.Append(lines[index]);
                    index++;
                }

                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Code, code.ToString(), Language: language));
                index++;
                continue;
            }

            if (IsRule(line))
            {
                FlushParagraph(blocks, paragraph);
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Rule));
                index++;
                continue;
            }

            if (TryHeading(line, out var level, out var heading))
            {
                FlushParagraph(blocks, paragraph);
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading, level));
                index++;
                continue;
            }

            if (line.StartsWith('>'))
            {
                FlushParagraph(blocks, paragraph);
                var quote = new StringBuilder(line.TrimStart('>').TrimStart());
                index++;
                while (index < lines.Length && lines[index].StartsWith('>'))
                {
                    quote.Append(' ').Append(lines[index].TrimStart('>').TrimStart());
                    index++;
                }

                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Quote, quote.ToString()));
                continue;
            }

            if (TryListItem(line, out var indent, out var item))
            {
                FlushParagraph(blocks, paragraph);
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.ListItem, item, indent));
                index++;
                continue;
            }

            if (TryTable(lines, index, out var rows, out var consumed))
            {
                FlushParagraph(blocks, paragraph);
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Table, Rows: rows));
                index += consumed;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph(blocks, paragraph);
                index++;
                continue;
            }

            if (paragraph.Length > 0)
            {
                paragraph.Append(' ');
            }

            paragraph.Append(line.Trim());
            index++;
        }

        FlushParagraph(blocks, paragraph);
        return blocks;
    }

    private static void FlushParagraph(List<MarkdownBlock> blocks, StringBuilder paragraph)
    {
        if (paragraph.Length == 0)
        {
            return;
        }

        blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, paragraph.ToString()));
        paragraph.Clear();
    }

    private static bool TryFence(string line, out string fence, out string? language)
    {
        fence = string.Empty;
        language = null;
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
        {
            fence = trimmed[..3];
            var info = trimmed[3..].Trim();
            language = info.Length == 0 ? null : info;
            return true;
        }

        return false;
    }

    private static bool IsClosingFence(string line, string fence) =>
        line.TrimStart().StartsWith(fence, StringComparison.Ordinal);

    private static bool IsRule(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 3
            && (trimmed.All(character => character == '-')
                || trimmed.All(character => character == '*')
                || trimmed.All(character => character == '_'));
    }

    private static bool TryHeading(string line, out int level, out string text)
    {
        level = 0;
        text = string.Empty;
        var trimmed = line.TrimStart();
        while (level < trimmed.Length && trimmed[level] == '#')
        {
            level++;
        }

        if (level is 0 or > 6 || level >= trimmed.Length || !char.IsWhiteSpace(trimmed[level]))
        {
            level = 0;
            return false;
        }

        text = trimmed[(level + 1)..].TrimEnd('#').Trim();
        return true;
    }

    private static bool TryListItem(string line, out int indent, out string text)
    {
        indent = 0;
        text = string.Empty;
        var spaces = 0;
        while (spaces < line.Length && line[spaces] == ' ')
        {
            spaces++;
        }

        var trimmed = line[spaces..];
        if (trimmed.Length >= 2 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ')
        {
            indent = (spaces / 2) + 1;
            text = trimmed[2..];
            return true;
        }

        var dot = trimmed.IndexOf(". ", StringComparison.Ordinal);
        if (dot > 0 && trimmed[..dot].All(char.IsDigit))
        {
            indent = (spaces / 2) + 1;
            text = trimmed[(dot + 2)..];
            return true;
        }

        return false;
    }

    private static bool TryTable(string[] lines, int index, out IReadOnlyList<string> rows, out int consumed)
    {
        rows = [];
        consumed = 0;
        if (index + 1 >= lines.Length
            || !lines[index].Contains('|', StringComparison.Ordinal)
            || !IsTableSeparator(lines[index + 1]))
        {
            return false;
        }

        var table = new List<string> { lines[index].Trim() };
        consumed = 2;
        for (var probe = index + 2; probe < lines.Length && lines[probe].Contains('|', StringComparison.Ordinal); probe++)
        {
            table.Add(lines[probe].Trim());
            consumed++;
        }

        rows = table;
        return true;
    }

    private static bool IsTableSeparator(string line)
    {
        var trimmed = line.Trim();
        if (!trimmed.Contains('-', StringComparison.Ordinal))
        {
            return false;
        }

        return trimmed.All(character => character is '-' or ':' or '|' or ' ');
    }
}
