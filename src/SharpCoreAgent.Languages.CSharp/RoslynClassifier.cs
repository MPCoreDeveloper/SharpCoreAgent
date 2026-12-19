using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharpCoreAgent.Languages.CSharp;

/// <summary>
/// What a Roslyn token is, as far as a palette cares.
/// </summary>
public enum RoslynTokenKind
{
    /// <summary>Anything the classifier cannot name, which the caller renders in the body colour.</summary>
    Other,

    /// <summary>A keyword, including a contextual one such as <c>var</c> or <c>async</c>.</summary>
    Keyword,

    /// <summary>A string, character or interpolated literal.</summary>
    StringLiteral,

    /// <summary>A numeric literal.</summary>
    Number,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>An identifier that is being called.</summary>
    Function,

    /// <summary>Punctuation.</summary>
    Punctuation,
}

/// <summary>
/// One classified run of text.
/// </summary>
/// <param name="Start">The run's start, in characters.</param>
/// <param name="Length">The run's length, in characters.</param>
/// <param name="Kind">What the run is.</param>
public readonly record struct ClassifiedSpan(int Start, int Length, RoslynTokenKind Kind);

/// <summary>
/// Classifies one line of C# with Roslyn's own lexer, without a compilation.
/// </summary>
/// <remarks>
/// <para>
/// Syntactic on purpose: a transcript shows fragments of files, so a classifier that needed a project, a
/// compilation or a semantic model would either be wrong or unavailable exactly when it is needed. The lexer
/// answers what a keyword, a literal and a comment are without any of that, which is the whole of what the
/// palette distinguishes.
/// </para>
/// <para>
/// <see cref="TryClassify"/> answers <see langword="false"/> rather than throwing: the caller is a renderer,
/// and a frame that fails because a highlighter could not load is worse than a frame in one colour.
/// </para>
/// </remarks>
public static class RoslynClassifier
{
    /// <summary>
    /// Gets a value indicating whether the lexer can be reached at all.
    /// </summary>
    /// <remarks>
    /// A build that ships the C# adapter always can; this exists so the caller's registration decision is a
    /// question with an answer rather than an assumption, and so a trimmed deployment can ask. It asks by
    /// classifying one line, which is the only capability the caller needs.
    /// </remarks>
    public static bool IsAvailable => TryClassify("var x = 1;", out _);

    /// <summary>
    /// Classifies one line.
    /// </summary>
    /// <param name="line">The line, without its newline.</param>
    /// <param name="spans">The runs, covering every character of the line, in order.</param>
    /// <returns>Whether the line was classified.</returns>
    public static bool TryClassify(string line, out IReadOnlyList<ClassifiedSpan> spans)
    {
        spans = [];

        if (string.IsNullOrEmpty(line))
        {
            return true;
        }

        try
        {
            var tokens = SyntaxFactory.ParseTokens(line).ToList();
            var classified = new List<ClassifiedSpan>(tokens.Count * 2);
            var position = 0;

            for (var index = 0; index < tokens.Count; index++)
            {
                var token = tokens[index];

                foreach (var trivia in token.LeadingTrivia)
                {
                    position = Add(classified, position, trivia.ToString(), TriviaKind(trivia));
                }

                var called = index + 1 < tokens.Count && tokens[index + 1].IsKind(SyntaxKind.OpenParenToken);
                position = Add(classified, position, token.Text, TokenKind(token, called));
                position = Add(classified, position, token.TrailingTrivia.ToString(), RoslynTokenKind.Other);
            }

            // The lexer stops at the last token; anything after it is not code the classifier can name.
            if (position < line.Length)
            {
                Add(classified, position, line[position..], RoslynTokenKind.Other);
            }

            spans = classified;
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A lexer that faults is a build problem, not a rendering problem: the caller degrades.
            spans = [];
            return false;
        }
    }

    /// <summary>
    /// Appends a run and advances the cursor.
    /// </summary>
    /// <param name="spans">The runs so far.</param>
    /// <param name="position">Where the run starts.</param>
    /// <param name="text">The run's text.</param>
    /// <param name="kind">What the run is.</param>
    /// <returns>The new cursor.</returns>
    private static int Add(List<ClassifiedSpan> spans, int position, string text, RoslynTokenKind kind)
    {
        if (text.Length > 0)
        {
            spans.Add(new ClassifiedSpan(position, text.Length, kind));
        }

        return position + text.Length;
    }

    private static RoslynTokenKind TokenKind(SyntaxToken token, bool called)
    {
        if (SyntaxFacts.GetKeywordKind(token.Text) != SyntaxKind.None
            || SyntaxFacts.GetContextualKeywordKind(token.Text) != SyntaxKind.None)
        {
            return RoslynTokenKind.Keyword;
        }

        return token.Kind() switch
        {
            SyntaxKind.StringLiteralToken
                or SyntaxKind.Utf8StringLiteralToken
                or SyntaxKind.CharacterLiteralToken
                or SyntaxKind.InterpolatedStringTextToken => RoslynTokenKind.StringLiteral,

            SyntaxKind.NumericLiteralToken => RoslynTokenKind.Number,

            SyntaxKind.IdentifierToken when called => RoslynTokenKind.Function,

            _ when SyntaxFacts.IsPunctuation(token.Kind()) => RoslynTokenKind.Punctuation,

            _ => RoslynTokenKind.Other,
        };
    }

    private static RoslynTokenKind TriviaKind(SyntaxTrivia trivia) => trivia.Kind() switch
    {
        SyntaxKind.SingleLineCommentTrivia
            or SyntaxKind.MultiLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia
            or SyntaxKind.MultiLineDocumentationCommentTrivia => RoslynTokenKind.Comment,

        _ => RoslynTokenKind.Other,
    };
}
