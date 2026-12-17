using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The three conversation blocks: what the developer asked, what the model answered, and what it was thinking.
/// </summary>
public sealed class UserMessageRenderer : BlockRenderer<UserMessageItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(UserMessageItem item, BlockContext context)
    {
        var prefix = context.Glyphs.Prompt + " ";
        var indent = new string(' ', TextWidth.Measure(prefix));
        var available = Math.Max(1, context.Width - indent.Length);
        var text = string.IsNullOrWhiteSpace(item.Text) ? "(empty prompt)" : item.Text;
        var wrapped = TextWidth.Wrap(text, available);

        var lines = new List<StyledLine>(wrapped.Count + item.ImageNames.Count + 1);
        for (var index = 0; index < wrapped.Count; index++)
        {
            lines.Add(StyledLine.Of(
                new StyledSpan(index == 0 ? prefix : indent, context.Theme.Accents.Plan),
                new StyledSpan(wrapped[index], context.Theme.Text)));
        }

        foreach (var image in item.ImageNames)
        {
            lines.Add(StyledLine.Of(
                new StyledSpan(indent + "[image: ", context.Theme.Accents.Muted),
                new StyledSpan(image, context.Theme.Text),
                new StyledSpan("]", context.Theme.Accents.Muted)));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }
}

/// <summary>
/// The model's answer, rendered as markdown: headings, lists, quotes, code and tables, with the inline styles
/// the text actually uses.
/// </summary>
public sealed class AssistantTextRenderer : BlockRenderer<AssistantTextItem>
{
    private static readonly MarkdownRenderer Markdown = new();

    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(AssistantTextItem item, BlockContext context)
    {
        var lines = new List<StyledLine>(Markdown.Render(item.Text, context));
        lines.Add(StyledLine.Empty);
        return lines;
    }
}

/// <summary>
/// The reasoning trace, muted and prefixed, so an answer is never confused with the thinking behind it.
/// </summary>
public sealed class ThinkingRenderer : BlockRenderer<ThinkingItem>
{
    /// <inheritdoc />
    protected override IReadOnlyList<StyledLine> Render(ThinkingItem item, BlockContext context)
    {
        var prefix = "· ";
        var wrapped = TextWidth.Wrap(item.Text, Math.Max(1, context.Width - prefix.Length));
        var lines = new List<StyledLine>(wrapped.Count + 1);
        for (var index = 0; index < wrapped.Count; index++)
        {
            lines.Add(StyledLine.Of(
                new StyledSpan(index == 0 ? prefix : "  ", context.Theme.Accents.Muted),
                new StyledSpan(wrapped[index], context.Theme.Accents.Muted, null, CellStyle.Dim)));
        }

        lines.Add(StyledLine.Empty);
        return lines;
    }
}
