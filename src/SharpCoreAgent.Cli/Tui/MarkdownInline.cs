namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// A word of inline text: the characters plus the pen they were styled with.
/// </summary>
/// <param name="Text">The word, without its trailing space.</param>
/// <param name="Foreground">The colour.</param>
/// <param name="Background">The background, or null to keep the surface's.</param>
/// <param name="Style">The attributes.</param>
internal readonly record struct InlineWord(string Text, Rgb Foreground, Rgb? Background, CellStyle Style);

/// <summary>
/// The inline subset of markdown this product renders: code, bold, italic, strikethrough and links.
/// </summary>
/// <remarks>
/// Parsing happens per line and produces spans, which are then packed into lines by <see cref="Wrap"/>. The
/// packer works on words rather than characters so a marker can never be split across a line break, and a word
/// wider than the region is the only thing that is ever broken.
/// </remarks>
internal static class MarkdownInline
{
    /// <summary>
    /// Parses one line of inline markdown into styled spans.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="theme">The palette.</param>
    /// <param name="baseColor">The colour unstyled text takes.</param>
    /// <returns>The spans, left to right.</returns>
    public static IReadOnlyList<StyledSpan> Parse(string text, Theme theme, Rgb baseColor)
    {
        var spans = new List<StyledSpan>();
        var index = 0;
        while (index < text.Length)
        {
            if (TrySingle(text, ref index, '`', out var code))
            {
                spans.Add(new StyledSpan(code, theme.Syntax.StringLiteral, theme.Raised));
                continue;
            }

            if (TryDelimited(text, ref index, '*', out var bold) || TryDelimited(text, ref index, '_', out bold))
            {
                spans.Add(new StyledSpan(bold, baseColor, null, CellStyle.Bold));
                continue;
            }

            if (TrySingle(text, ref index, '*', out var italic) || TrySingle(text, ref index, '_', out italic))
            {
                spans.Add(new StyledSpan(italic, baseColor, null, CellStyle.Italic));
                continue;
            }

            if (TryDelimited(text, ref index, '~', out var strike))
            {
                spans.Add(new StyledSpan(strike, theme.Accents.Muted, null, CellStyle.Dim));
                continue;
            }

            if (text[index] == '[' && TryLink(text, ref index, out var label, out var url))
            {
                spans.Add(new StyledSpan(label, theme.Accents.Act, null, CellStyle.Underline));
                if (url.Length > 0 && !string.Equals(url, label, StringComparison.Ordinal))
                {
                    spans.Add(new StyledSpan($" ({url})", theme.Accents.Muted));
                }

                continue;
            }

            var start = index;
            while (index < text.Length && text[index] is not ('`' or '*' or '_' or '~' or '['))
            {
                index++;
            }

            if (index == start)
            {
                // A stray marker is text, not a parsing failure.
                index++;
            }

            spans.Add(new StyledSpan(text[start..index], baseColor));
        }

        return spans;
    }

    private static bool TrySingle(string text, ref int index, char marker, out string content)
    {
        content = string.Empty;
        if (text[index] != marker || index + 1 >= text.Length)
        {
            return false;
        }

        var end = text.IndexOf(marker, index + 1);
        if (end <= index + 1)
        {
            return false;
        }

        content = text[(index + 1)..end];
        index = end + 1;
        return true;
    }

    private static bool TryDelimited(string text, ref int index, char marker, out string content)
    {
        content = string.Empty;
        if (index + 1 >= text.Length || text[index] != marker || text[index + 1] != marker)
        {
            return false;
        }

        var end = text.IndexOf(new string(marker, 2), index + 2, StringComparison.Ordinal);
        if (end <= index + 1)
        {
            return false;
        }

        content = text[(index + 2)..end];
        index = end + 2;
        return true;
    }

    private static bool TryLink(string text, ref int index, out string label, out string url)
    {
        label = string.Empty;
        url = string.Empty;
        var close = text.IndexOf(']', index);
        if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(')
        {
            return false;
        }

        var end = text.IndexOf(')', close + 2);
        if (end < 0)
        {
            return false;
        }

        label = text[(index + 1)..close];
        url = text[(close + 2)..end];
        index = end + 1;
        return true;
    }

    /// <summary>
    /// Wraps styled spans into lines of a width.
    /// </summary>
    /// <param name="spans">The spans of one paragraph or list item.</param>
    /// <param name="width">The widest a line may be, in cells.</param>
    /// <returns>The packed lines.</returns>
    public static IReadOnlyList<StyledLine> Wrap(IReadOnlyList<StyledSpan> spans, int width)
    {
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);

        var words = ToWords(spans);
        var lines = new List<StyledLine>();
        var current = new List<StyledSpan>();
        var currentWidth = 0;
        Span<char> buffer = stackalloc char[2];

        foreach (var word in words)
        {
            var wordWidth = TextWidth.Measure(word.Text);
            var space = currentWidth > 0 ? 1 : 0;

            if (currentWidth > 0 && currentWidth + space + wordWidth > width)
            {
                lines.Add(new StyledLine(current));
                current = [];
                currentWidth = 0;
                space = 0;
            }

            if (space == 1)
            {
                current.Add(new StyledSpan(" ", word.Foreground, null, word.Style));
                currentWidth++;
            }

            if (wordWidth > width)
            {
                // The only case a word is split: it cannot fit on a line of its own.
                var builder = new System.Text.StringBuilder();
                foreach (var rune in word.Text.EnumerateRunes())
                {
                    var runeWidth = TextWidth.RuneWidth(rune);
                    if (currentWidth + runeWidth > width && currentWidth > 0)
                    {
                        if (builder.Length > 0)
                        {
                            current.Add(new StyledSpan(builder.ToString(), word.Foreground, word.Background, word.Style));
                            builder.Clear();
                        }

                        lines.Add(new StyledLine(current));
                        current = [];
                        currentWidth = 0;
                    }

                    builder.Append(buffer[..rune.EncodeToUtf16(buffer)]);
                    currentWidth += runeWidth;
                }

                if (builder.Length > 0)
                {
                    current.Add(new StyledSpan(builder.ToString(), word.Foreground, word.Background, word.Style));
                }

                continue;
            }

            current.Add(new StyledSpan(word.Text, word.Foreground, word.Background, word.Style));
            currentWidth += wordWidth;
        }

        if (currentWidth > 0 || lines.Count == 0)
        {
            lines.Add(new StyledLine(current));
        }

        return lines;
    }

    private static List<InlineWord> ToWords(IReadOnlyList<StyledSpan> spans)
    {
        var words = new List<InlineWord>();
        foreach (var span in spans)
        {
            var start = 0;
            for (var index = 0; index <= span.Text.Length; index++)
            {
                if (index == span.Text.Length || char.IsWhiteSpace(span.Text[index]))
                {
                    if (index > start)
                    {
                        words.Add(new InlineWord(span.Text[start..index], span.Foreground, span.Background, span.Style));
                    }

                    start = index + 1;
                }
            }
        }

        return words;
    }
}

