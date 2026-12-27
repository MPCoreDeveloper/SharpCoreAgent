using SharpCoreAgent.Domain.Text;
using Xunit;

namespace SharpCoreAgent.Tests.Domain;

/// <summary>
/// The answer a failed edit gets: where the closest thing to the fragment is, and how close.
/// </summary>
/// <remarks>
/// The finder itself refuses to score anything, which is what makes an accepted edit reproducible. This is the other
/// half — diagnosis for the fragment that was not found — and the cases that matter are the ones a model actually
/// produces: a block re-indented, a line remembered that is not there, a block that exists nowhere at all.
/// </remarks>
public sealed class FragmentDiagnosisTests
{
    private const string Source = """
        namespace Demo;

        public static class Cart
        {
            public static int Total(int price, int count)
            {
                return price * count;
            }
        }
        """;

    [Fact]
    public void ABlockThatIsMerelyIndentedDifferentlyScoresPerfectly()
    {
        // The finder would have matched this; the diagnosis has to agree with it, or a refusal would contradict a rung.
        var candidate = FragmentDiagnosis.Nearest(Source, "public static int Total(int price, int count)\n{\nreturn price * count;\n}");

        Assert.NotNull(candidate);
        Assert.Equal(1.0, candidate.Similarity, precision: 3);

        // The window starts at the first line of the fragment, so the line number points at the code, not at the file.
        Assert.Equal(5, candidate.Line);
    }

    [Fact]
    public void ALineTheModelRememberedAndTheFileDoesNotHaveIsNamedByItsLine()
    {
        // The model quoted a fragment with a `Console.WriteLine` that is not in the file: the closest window is the body.
        var candidate = FragmentDiagnosis.Nearest(
            Source,
            "return price * count;\nConsole.WriteLine(\"total\");\n}");

        Assert.NotNull(candidate);
        Assert.True(candidate.Similarity >= FragmentDiagnosis.MinimumSimilarity);
        Assert.Contains("return price * count;", candidate.Excerpt, StringComparison.Ordinal);
        Assert.Contains("| ", candidate.Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void AWindowIsNumberedWithOneBasedLineNumbers()
    {
        var candidate = FragmentDiagnosis.Nearest(Source, "return price * count;");

        Assert.NotNull(candidate);
        Assert.Equal(7, candidate.Line);
        Assert.Contains("   7 | ", candidate.Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void SomethingTheFileDoesNotContainAtAllIsNotGuessed()
    {
        // A fragment from another codebase: nothing here is 70% alike, and pointing at the best of a bad set would send
        // the model to the wrong place with confidence.
        Assert.Null(FragmentDiagnosis.Nearest(Source, "await using var connection = new SqlConnection(connectionString);"));
    }

    [Fact]
    public void AnEmptyFileOrFragmentHasNoClosestPlace()
    {
        Assert.Null(FragmentDiagnosis.Nearest(string.Empty, "anything"));
        Assert.Null(FragmentDiagnosis.Nearest(Source, string.Empty));
    }
}
