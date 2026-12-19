using SharpCoreAgent.Languages.CSharp;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Colourises C# with Roslyn's lexer, and falls back to <see cref="RegexSyntaxHighlighter"/> the moment the
/// lexer cannot answer.
/// </summary>
/// <remarks>
/// <para>
/// The two implementations satisfy the same contract, so the renderer never learns which one it has: that is
/// what makes the fallback safe to take at any point, including halfway through a block.
/// </para>
/// <para>
/// Only C# goes to Roslyn. JSON, shell, XML and diffs are not Roslyn's languages, and asking it about them
/// would produce confident nonsense, so those lines are handed to the regex scanner unchanged.
/// </para>
/// </remarks>
public sealed class RoslynSyntaxHighlighter : ISyntaxHighlighter
{
    private readonly Func<string, IReadOnlyList<ClassifiedSpan>?> _classify;
    private readonly ISyntaxHighlighter _fallback;
    private bool _degraded;

    /// <summary>
    /// Creates the highlighter.
    /// </summary>
    /// <param name="fallback">The scanner to use when the lexer cannot answer; regex when null.</param>
    /// <param name="classify">The classifier, for a test that wants to fail one; Roslyn when null.</param>
    public RoslynSyntaxHighlighter(
        ISyntaxHighlighter? fallback = null,
        Func<string, IReadOnlyList<ClassifiedSpan>?>? classify = null)
    {
        _fallback = fallback ?? new RegexSyntaxHighlighter();
        _classify = classify ?? DefaultClassify;
    }

    /// <summary>Gets a value indicating whether the highlighter has fallen back to the scanner.</summary>
    public bool Degraded => _degraded;

    /// <inheritdoc />
    public IReadOnlyList<StyledSpan> Highlight(string line, SyntaxLanguage language, ThemeSyntax syntax, Rgb fallback)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(syntax);

        if (_degraded || language != SyntaxLanguage.CSharp)
        {
            return _fallback.Highlight(line, language, syntax, fallback);
        }

        IReadOnlyList<ClassifiedSpan>? spans;
        try
        {
            spans = _classify(line);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            spans = null;
        }

        if (spans is null)
        {
            // One failure is enough: a lexer that cannot answer once will not answer the next line either, and
            // retrying it on every line of a block would turn a slow frame into a stuck one.
            _degraded = true;
            return _fallback.Highlight(line, language, syntax, fallback);
        }

        return Paint(line, spans, syntax, fallback);
    }

    private static IReadOnlyList<ClassifiedSpan>? DefaultClassify(string line) =>
        RoslynClassifier.TryClassify(line, out var spans) ? spans : null;

    private static List<StyledSpan> Paint(
        string line,
        IReadOnlyList<ClassifiedSpan> spans,
        ThemeSyntax syntax,
        Rgb fallback)
    {
        var painted = new List<StyledSpan>(spans.Count);
        var position = 0;

        foreach (var span in spans)
        {
            // A classifier that skipped a gap leaves the caller to cover it: the line is rendered whole, in
            // the body colour, rather than with a hole in it.
            if (span.Start > position)
            {
                painted.Add(new StyledSpan(line[position..span.Start], fallback));
            }

            if (span.Length > 0 && span.Start + span.Length <= line.Length)
            {
                painted.Add(new StyledSpan(
                    line.Substring(span.Start, span.Length),
                    Colour(span.Kind, syntax, fallback)));
            }

            position = Math.Max(position, span.Start + span.Length);
        }

        if (position < line.Length)
        {
            painted.Add(new StyledSpan(line[position..], fallback));
        }

        return painted;
    }

    private static Rgb Colour(RoslynTokenKind kind, ThemeSyntax syntax, Rgb fallback) => kind switch
    {
        RoslynTokenKind.Keyword => syntax.Keyword,
        RoslynTokenKind.StringLiteral => syntax.StringLiteral,
        RoslynTokenKind.Number => syntax.Number,
        RoslynTokenKind.Comment => syntax.Comment,
        RoslynTokenKind.Function => syntax.Function,
        RoslynTokenKind.Punctuation => syntax.Punctuation,

        // `Type` and `Property` need a semantic model: a lexer cannot tell a type name from a variable, and
        // guessing would colour a local the way a type is coloured. They stay for a model-based highlighter.
        _ => fallback,
    };
}

/// <summary>
/// Answers which highlighter this build registers.
/// </summary>
/// <remarks>
/// The decision is a question with an answer rather than an assumption: the C# adapter has to be present and
/// the lexer has to be reachable, and either one missing means the scanner — which every build has.
/// </remarks>
internal static class SyntaxHighlighters
{
    /// <summary>
    /// Chooses the highlighter.
    /// </summary>
    /// <param name="csharpAdapterPresent">Whether this build ships the C# adapter.</param>
    /// <returns>Roslyn when both conditions hold, the regex scanner otherwise.</returns>
    internal static ISyntaxHighlighter Choose(bool csharpAdapterPresent) =>
        csharpAdapterPresent && RoslynClassifier.IsAvailable
            ? new RoslynSyntaxHighlighter()
            : new RegexSyntaxHighlighter();

    /// <summary>Gets the highlighter this CLI registers: Roslyn when it can, the scanner otherwise.</summary>
    internal static ISyntaxHighlighter Default { get; } = Choose(csharpAdapterPresent: true);
}
