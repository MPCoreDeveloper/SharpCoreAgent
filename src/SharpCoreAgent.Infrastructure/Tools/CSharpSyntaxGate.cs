using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Globalization;

namespace SharpCoreAgent.Infrastructure.Tools;

/// <summary>
/// Refuses an edit that would leave a C# file unparsable.
/// </summary>
/// <remarks>
/// A model that forgets a closing brace writes a file whose next <c>read_file</c>, <c>file_diagnostics</c> and every
/// later edit are worthless, and it never sees the damage unless something tells it. Parsing is cheap (milliseconds for
/// a source file) and needs no project, no references and no compilation, so it can run on every edit as a floor.
/// <para>
/// Only <em>new</em> errors block, compared as a multiset of <c>(id, message)</c>: a workspace that deliberately holds a
/// broken file stays editable, and an edit that fixes one of its errors while adding none is written. Nothing here
/// checks types or names — that is a compiler's job, and refusing a rename because another file has not been updated
/// yet would make the tool unusable for the most ordinary refactor there is.
/// </para>
/// </remarks>
internal static class CSharpSyntaxGate
{
    /// <summary>The most diagnostics one refusal lists.</summary>
    private const int MaxDiagnostics = 6;

    /// <summary>
    /// Compares the syntax errors of two texts and describes the ones the edit introduced.
    /// </summary>
    /// <param name="path">The file being edited, for the syntax tree's own reporting.</param>
    /// <param name="before">The file's current text.</param>
    /// <param name="after">The text the edit would write.</param>
    /// <returns>
    /// An empty list when the edit adds no error, otherwise one line per new diagnostic in the order the parser
    /// reports them.
    /// </returns>
    internal static IReadOnlyList<string> NewErrors(string path, string before, string after)
    {
        var existing = Errors(path, before);
        var introduced = Errors(path, after);

        foreach (var (message, count) in existing)
        {
            if (introduced.TryGetValue(message, out var remaining))
            {
                if (remaining <= count)
                {
                    introduced.Remove(message);
                }
                else
                {
                    introduced[message] = remaining - count;
                }
            }
        }

        if (introduced.Count == 0)
        {
            return [];
        }

        var lines = new List<string>();
        foreach (var (message, count) in introduced.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            for (var repeat = 0; repeat < count && lines.Count < MaxDiagnostics; repeat++)
            {
                lines.Add(message);
            }
        }

        return lines;
    }

    /// <summary>Parses one text and counts its syntax errors by the message that names them.</summary>
    /// <param name="path">The file name the parser reports against.</param>
    /// <param name="text">The text to parse.</param>
    /// <returns>Each error, once per occurrence, keyed by <c>line · id · message</c>.</returns>
    private static Dictionary<string, int> Errors(string path, string text)
    {
        var tree = CSharpSyntaxTree.ParseText(text, path: path);
        var errors = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var diagnostic in tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            var position = diagnostic.Location.GetLineSpan().StartLinePosition;
            var line = string.Create(
                CultureInfo.InvariantCulture,
                $"line {position.Line + 1} · {diagnostic.Id} · {diagnostic.GetMessage(CultureInfo.InvariantCulture)}");

            errors[line] = errors.TryGetValue(line, out var count) ? count + 1 : 1;
        }

        return errors;
    }
}
