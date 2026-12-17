using System.Text;
using System.Text.RegularExpressions;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// The languages a fenced block can name, as far as the renderer cares.
/// </summary>
public enum SyntaxLanguage
{
    /// <summary>No highlighting; the block renders in body colour.</summary>
    None,

    /// <summary>C# and its project files when a fence says so.</summary>
    CSharp,

    /// <summary>JSON.</summary>
    Json,

    /// <summary>A shell or a console transcript.</summary>
    Shell,

    /// <summary>XML, XAML, HTML or an SVG.</summary>
    Xml,

    /// <summary>A unified diff.</summary>
    Diff,
}

/// <summary>
/// Colours one line of code.
/// </summary>
/// <remarks>
/// One method and no state: a highlighter that remembered anything would make a frame depend on what was
/// rendered before it. A richer implementation (Roslyn) is an adapter behind this interface, and the renderer
/// never knows which one it got.
/// </remarks>
public interface ISyntaxHighlighter
{
    /// <summary>
    /// Highlights one line.
    /// </summary>
    /// <param name="line">The line, without its newline.</param>
    /// <param name="language">The fenced language.</param>
    /// <param name="syntax">The theme's code colours.</param>
    /// <param name="fallback">The colour for text that is not special.</param>
    /// <returns>The spans, left to right, covering the whole line.</returns>
    IReadOnlyList<StyledSpan> Highlight(string line, SyntaxLanguage language, ThemeSyntax syntax, Rgb fallback);
}

/// <summary>
/// The default highlighter: a small, deterministic scanner for C#, JSON, shell, XML and diffs.
/// </summary>
/// <remarks>
/// It is not a parser and does not pretend to be: a string that spans lines, a raw string literal with an
/// unusual fence or a language it does not know renders in the fallback colour instead of mis-colouring the
/// rest of the block. That is the failure mode a transcript can live with.
/// </remarks>
public sealed partial class RegexSyntaxHighlighter : ISyntaxHighlighter
{
    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "async", "await", "base", "bool", "break", "byte", "case", "catch", "char", "class",
        "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit",
        "extern", "false", "finally", "fixed", "float", "for", "foreach", "get", "global", "goto", "if", "implicit",
        "in", "init", "int", "interface", "internal", "is", "lock", "long", "namespace", "new", "null", "object",
        "operator", "out", "override", "params", "partial", "private", "protected", "public", "readonly", "record",
        "ref", "required", "return", "sealed", "set", "short", "sizeof", "stackalloc", "static", "string", "struct",
        "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "var", "virtual", "void", "volatile", "when", "where", "while", "with", "yield",
    };

    private static readonly HashSet<string> ShellKeywords = new(StringComparer.Ordinal)
    {
        "case", "do", "done", "elif", "else", "esac", "export", "fi", "for", "function", "if", "in", "local",
        "return", "set", "then", "until", "while", "echo", "cd", "sudo", "dotnet", "git", "npm", "npx",
    };

    private static readonly HashSet<string> JsonKeywords = new(StringComparer.Ordinal) { "true", "false", "null" };

    /// <summary>
    /// Maps a fence's language tag to a highlighter language.
    /// </summary>
    /// <param name="info">The text after the opening fence, such as <c>cs</c> or <c>bash</c>.</param>
    /// <returns>The language, or <see cref="SyntaxLanguage.None"/> when the tag is unknown.</returns>
    public static SyntaxLanguage Detect(string? info)
    {
        if (string.IsNullOrWhiteSpace(info))
        {
            return SyntaxLanguage.None;
        }

        var tag = info.Trim().ToLowerInvariant();
        return tag switch
        {
            "cs" or "csharp" or "c#" or "csx" or "csproj" or "props" or "targets" => SyntaxLanguage.CSharp,
            "json" or "jsonc" => SyntaxLanguage.Json,
            "sh" or "bash" or "shell" or "zsh" or "console" or "ps" or "powershell" => SyntaxLanguage.Shell,
            "xml" or "xaml" or "html" or "svg" => SyntaxLanguage.Xml,
            "diff" or "patch" => SyntaxLanguage.Diff,
            _ => SyntaxLanguage.None,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<StyledSpan> Highlight(string line, SyntaxLanguage language, ThemeSyntax syntax, Rgb fallback)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(syntax);

        return language switch
        {
            SyntaxLanguage.CSharp => Scan(line, syntax, fallback, CSharpKeywords, lineComment: "//"),
            SyntaxLanguage.Json => Scan(line, syntax, fallback, JsonKeywords, lineComment: null),
            SyntaxLanguage.Shell => Scan(line, syntax, fallback, ShellKeywords, lineComment: "#"),
            SyntaxLanguage.Xml => ScanXml(line, syntax, fallback),
            SyntaxLanguage.Diff => ScanDiff(line, syntax, fallback),
            _ => [new StyledSpan(line, fallback)],
        };
    }

    private static List<StyledSpan> Scan(
        string line,
        ThemeSyntax syntax,
        Rgb fallback,
        HashSet<string> keywords,
        string? lineComment)
    {
        var spans = new List<StyledSpan>();
        var index = 0;
        var afterDot = false;

        while (index < line.Length)
        {
            var current = line[index];

            if (lineComment is not null && line.AsSpan(index).StartsWith(lineComment, StringComparison.Ordinal))
            {
                Add(spans, line[index..], syntax.Comment);
                break;
            }

            if (current is '"' or '\'')
            {
                var end = index + 1;
                while (end < line.Length && line[end] != current)
                {
                    end += line[end] == '\\' ? 2 : 1;
                }

                end = Math.Min(end + 1, line.Length);
                Add(spans, line[index..end], syntax.StringLiteral);
                index = end;
                afterDot = false;
                continue;
            }

            if (char.IsDigit(current))
            {
                var match = Number().Match(line, index);
                Add(spans, match.Value, syntax.Number);
                index += match.Length;
                afterDot = false;
                continue;
            }

            if (char.IsLetter(current) || current == '_')
            {
                var match = Identifier().Match(line, index);
                var word = match.Value;
                var following = line.AsSpan(index + word.Length).TrimStart();
                var isKeyword = keywords.Contains(word);
                var isCall = following.Length > 0 && following[0] == '(';

                Rgb color;
                if (isKeyword)
                {
                    color = syntax.Keyword;
                }
                else if (afterDot)
                {
                    color = syntax.Property;
                }
                else if (isCall)
                {
                    color = syntax.Function;
                }
                else
                {
                    color = fallback;
                }

                var style = isKeyword || isCall ? CellStyle.Bold : CellStyle.None;
                Add(spans, word, color, style);
                index += word.Length;
                afterDot = false;
                continue;
            }

            afterDot = current == '.';
            Add(spans, current.ToString(), syntax.Punctuation);
            index++;
        }

        return spans;
    }

    private static List<StyledSpan> ScanXml(string line, ThemeSyntax syntax, Rgb fallback)
    {
        var spans = new List<StyledSpan>();
        var index = 0;
        while (index < line.Length)
        {
            if (line.AsSpan(index).StartsWith("<!--", StringComparison.Ordinal))
            {
                var end = line.IndexOf("-->", index + 4, StringComparison.Ordinal);
                end = end < 0 ? line.Length : end + 3;
                Add(spans, line[index..end], syntax.Comment);
                index = end;
                continue;
            }

            if (line[index] == '<')
            {
                var end = line.IndexOf('>', index);
                end = end < 0 ? line.Length : end + 1;
                AppendTag(spans, line.AsSpan(index, end - index), syntax, fallback);
                index = end;
                continue;
            }

            if (line[index] == '"')
            {
                var end = line.IndexOf('"', index + 1);
                end = end < 0 ? line.Length : end + 1;
                Add(spans, line[index..end], syntax.StringLiteral);
                index = end;
                continue;
            }

            Add(spans, line[index].ToString(), fallback);
            index++;
        }

        return spans;
    }

    private static void AppendTag(List<StyledSpan> spans, ReadOnlySpan<char> tag, ThemeSyntax syntax, Rgb fallback)
    {
        var index = 0;
        Add(spans, "<", syntax.Punctuation);
        index++;

        if (index < tag.Length && tag[index] == '/')
        {
            Add(spans, "/", syntax.Punctuation);
            index++;
        }

        var nameStart = index;
        while (index < tag.Length && (char.IsLetterOrDigit(tag[index]) || tag[index] is '_' or '-' or ':'))
        {
            index++;
        }

        if (index > nameStart)
        {
            Add(spans, tag[nameStart..index].ToString(), syntax.Type, CellStyle.Bold);
        }

        while (index < tag.Length)
        {
            var current = tag[index];
            if (current is '"' or '\'')
            {
                var end = index + 1;
                while (end < tag.Length && tag[end] != current)
                {
                    end++;
                }

                end = Math.Min(end + 1, tag.Length);
                Add(spans, tag[index..end].ToString(), syntax.StringLiteral);
                index = end;
                continue;
            }

            if (char.IsLetter(current) || current == '_')
            {
                var start = index;
                while (index < tag.Length && (char.IsLetterOrDigit(tag[index]) || tag[index] is '_' or '-' or ':'))
                {
                    index++;
                }

                Add(spans, tag[start..index].ToString(), syntax.Property);
                continue;
            }

            Add(spans, current.ToString(), index == tag.Length - 1 ? syntax.Punctuation : fallback);
            index++;
        }
    }

    private static List<StyledSpan> ScanDiff(string line, ThemeSyntax syntax, Rgb fallback)
    {
        var color = line switch
        {
            _ when line.StartsWith("+++", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal) => syntax.Function,
            _ when line.StartsWith("@@", StringComparison.Ordinal) => syntax.Keyword,
            _ when line.StartsWith('+') => syntax.StringLiteral,
            _ when line.StartsWith('-') => syntax.Property,
            _ => fallback,
        };

        return [new StyledSpan(line, color)];
    }

    private static void Add(List<StyledSpan> spans, string text, Rgb foreground, CellStyle style = CellStyle.None)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (spans.Count > 0)
        {
            var last = spans[^1];
            if (last.Foreground == foreground && last.Style == style && last.Background is null)
            {
                spans[^1] = last with { Text = last.Text + text };
                return;
            }
        }

        spans.Add(new StyledSpan(text, foreground, null, style));
    }

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\d[\d_]*(?:\.[\d_]+)?(?:[eE][+-]?\d+)?[fFdDmMuUlL]*")]
    private static partial Regex Number();
}

