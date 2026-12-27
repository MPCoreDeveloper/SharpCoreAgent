using System.Globalization;
using System.Text;

namespace SharpCoreAgent.Domain.Text;

/// <summary>The place in a file that came closest to a fragment the model quoted.</summary>
/// <remarks>
/// A class rather than a record on purpose: this type crosses the public API surface, and a record's generated members
/// (a clone, value equality, two operators, a contract property) are twelve lines in <c>PublicAPI.Unshipped.txt</c> that
/// say nothing a caller of a diagnosis needs.
/// </remarks>
public sealed class FragmentCandidate
{
    /// <summary>Initializes a new instance of the <see cref="FragmentCandidate"/> class.</summary>
    /// <param name="line">The one-based line where the window starts.</param>
    /// <param name="similarity">How alike the window and the fragment are, from 0 to 1.</param>
    /// <param name="excerpt">The window's lines, with their numbers, ready to print.</param>
    public FragmentCandidate(int line, double similarity, string excerpt)
    {
        Line = line;
        Similarity = similarity;
        Excerpt = excerpt;
    }

    /// <summary>Gets the one-based line where the window starts.</summary>
    public int Line { get; }

    /// <summary>Gets how alike the window and the fragment are, from 0 to 1.</summary>
    public double Similarity { get; }

    /// <summary>Gets the window's lines, with their numbers, ready to print.</summary>
    public string Excerpt { get; }
}

/// <summary>
/// Answers "where is the closest thing?" for a fragment that could not be found.
/// </summary>
/// <remarks>
/// Deliberately not part of <see cref="FragmentFinder"/>: that type promises that nothing it accepts is a similarity
/// score, and it keeps that promise by never scoring. This is the other half of the story — the answer a failed edit
/// gets, which names the place that differs and lets the model correct itself instead of re-reading a whole file.
/// <para>
/// It is diagnosis, not matching. Nothing here is ever applied: a 0.95-similar window with one different identifier is
/// the case this feature exists to prevent writing into, so the score can point and must never edit.
/// </para>
/// </remarks>
public static class FragmentDiagnosis
{
    /// <summary>How alike a window has to be before it is worth mentioning at all.</summary>
    /// <remarks>
    /// Low on purpose. This number decides whether a model is told where the code nearly is, not whether anything is
    /// edited: a fragment with two matching lines and one hallucinated line scores around 0.7, and pointing at it is
    /// exactly the help that is wanted. Anything that is applied stays under <see cref="FragmentFinder"/>'s rules, which
    /// never score at all.
    /// </remarks>
    public const double MinimumSimilarity = 0.60;

    /// <summary>The score a line needs before the next fragment line starts looking after it.</summary>
    /// <remarks>
    /// Without a floor, a line that matches nothing still consumes the line it "matched", and the line after it finds
    /// the rest of the file empty: one hallucinated line would hide the two real ones that follow it.
    /// </remarks>
    private const double MatchFloor = 0.50;

    /// <summary>The most lines one excerpt shows.</summary>
    private const int ExcerptLines = 8;

    /// <summary>
    /// Finds the place in the file that most resembles the fragment.
    /// </summary>
    /// <param name="text">The file's text, as it stood when the fragment was looked for.</param>
    /// <param name="find">The fragment that was not found.</param>
    /// <param name="minimum">The lowest similarity worth reporting.</param>
    /// <returns>The closest place, or <see langword="null"/> when nothing is close enough.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// Line by line and greedy from top to bottom: each line of the fragment is matched to its most similar line at or
    /// after the previous one, and the score is the average. That shape is chosen because the failure being diagnosed is
    /// usually a fragment with one line too many or one line remembered wrong — a fixed window cannot align such a
    /// fragment at all, while a per-line best finds the two lines that are right and reports the third as the difference
    /// it is. Indentation and runs of spaces are ignored, so layout is never what the score is measuring.
    /// </remarks>
    public static FragmentCandidate? Nearest(string text, string find, double minimum = MinimumSimilarity)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(find);

        var wanted = Lines(find);
        var lines = Lines(text);
        if (wanted.Count == 0 || lines.Count == 0)
        {
            return null;
        }

        var total = 0.0;
        var first = -1;
        var from = 0;

        foreach (var line in wanted)
        {
            var normalized = Normalize(line);
            var best = -1.0;
            var bestLine = -1;

            for (var index = from; index < lines.Count; index++)
            {
                var score = Similarity(normalized, Normalize(lines[index]));
                if (score > best)
                {
                    best = score;
                    bestLine = index;
                }
            }

            if (bestLine < 0)
            {
                // The fragment is longer than the rest of the file: the remaining lines count as no resemblance at all.
                total += 0;
                continue;
            }

            total += best;
            if (first < 0)
            {
                first = bestLine;
            }

            // Only a line that actually resembles something moves the cursor: a line the model hallucinated must not
            // consume the place where the next real line lives.
            if (best >= MatchFloor)
            {
                from = bestLine + 1;
            }
        }

        var similarity = total / wanted.Count;
        if (first < 0 || similarity < minimum)
        {
            return null;
        }

        var shown = Math.Min(ExcerptLines, lines.Count - first);
        var excerpt = string.Join(
            "\n",
            Enumerable.Range(0, shown).Select(offset => string.Create(
                CultureInfo.InvariantCulture,
                $"  {first + offset + 1,4} | {lines[first + offset]}")));

        return new FragmentCandidate(first + 1, similarity, excerpt);
    }

    /// <summary>The lines of a text, terminators removed and a trailing blank line dropped.</summary>
    /// <param name="text">The text to split.</param>
    /// <returns>The content lines, in order.</returns>
    private static List<string> Lines(string text)
    {
        var lines = text.Split('\n').Select(line => line.TrimEnd('\r')).ToList();

        // A file that ends with a terminator ends its last line rather than starting an empty one, the same rule the
        // finder and the diff use, so a line number here means what it means everywhere else.
        if (lines.Count > 1 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        // An empty or blank-only text has no lines to resemble: without this, an empty fragment "matches" the first
        // blank line of every file, which is a pointer to nothing dressed up as a diagnosis.
        return lines.All(line => line.Trim().Length == 0) ? [] : lines;
    }

    /// <summary>Drops indentation and squeezes runs of spaces, so layout differences do not count as difference.</summary>
    /// <param name="line">One line of text.</param>
    /// <returns>The comparable form.</returns>
    private static string Normalize(string line)
    {
        var builder = new StringBuilder(line.Length);
        var space = false;
        foreach (var character in line.AsSpan())
        {
            if (character is ' ' or '\t')
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    /// <summary>Scores two lines by how many characters have to change to turn one into the other.</summary>
    /// <param name="left">The first line.</param>
    /// <param name="right">The second line.</param>
    /// <returns>1 for identical lines, 0 for two lines with nothing in common.</returns>
    private static double Similarity(string left, string right)
    {
        if (left.Length == 0 && right.Length == 0)
        {
            return 1;
        }

        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return 1;
        }

        return 1 - ((double)Distance(left, right) / Math.Max(left.Length, right.Length));
    }

    /// <summary>Levenshtein distance over two rows, which is all the memory this needs.</summary>
    /// <param name="left">The first line.</param>
    /// <param name="right">The second line.</param>
    /// <returns>The number of insertions, deletions and substitutions.</returns>
    private static int Distance(string left, string right)
    {
        if (left.Length == 0)
        {
            return right.Length;
        }

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var column = 0; column <= right.Length; column++)
        {
            previous[column] = column;
        }

        for (var row = 1; row <= left.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= right.Length; column++)
            {
                var cost = left[row - 1] == right[column - 1] ? 0 : 1;
                current[column] = Math.Min(
                    Math.Min(previous[column] + 1, current[column - 1] + 1),
                    previous[column - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }
}
