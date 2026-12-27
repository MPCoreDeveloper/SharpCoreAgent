using SharpCoreAgent.Infrastructure.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Tools;

/// <summary>
/// The two guards an edit gets before it is written: a miss says where the closest code is, and an edit that would
/// leave a C# file unparsable is refused with the parser's own words.
/// </summary>
/// <remarks>
/// Both exist because the alternative is what a model does with a bare failure: re-read the whole file, or try the same
/// fragment again. The syntax cases are the ones a careless fragment really produces — a dropped closing brace, a
/// string that was not terminated — and the case that must <em>not</em> be refused is a file that was already broken,
/// because a workspace with a deliberately-broken file has to stay editable.
/// </remarks>
public sealed class ReplaceInFileGuardsTests
{
    private const string Cart = """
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
    public async Task AMissNamesTheClosestPlaceInsteadOfOnlySayingReadTheFile()
    {
        using var sandbox = ToolTestWorkspace.Create();
        sandbox.Write("src/Cart.cs", Cart);

        var result = await new ReplaceInFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                ReplaceInFileTool.Name,
                """{"path":"src/Cart.cs","find":"return price + count;\n}","replace":"return price - count;\n}"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Contains("does not appear", result.Content, StringComparison.Ordinal);
        Assert.Contains("closest place is line", result.Content, StringComparison.Ordinal);
        Assert.Contains("return price * count;", result.Content, StringComparison.Ordinal);
        Assert.Contains("% similar", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditThatWouldBreakTheBracesIsRefusedAndTheFileIsUntouched()
    {
        using var sandbox = ToolTestWorkspace.Create();
        var path = sandbox.Write("src/Cart.cs", Cart);

        // The replacement drops the closing brace of the method: valid text, invalid C#.
        var result = await new ReplaceInFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                ReplaceInFileTool.Name,
                """{"path":"src/Cart.cs","find":"            return price * count;\n        }\n","replace":"            return price * count;\n"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Contains("new syntax error", result.Content, StringComparison.Ordinal);
        Assert.Contains("CS", result.Content, StringComparison.Ordinal);
        Assert.Equal(Cart, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnEditThatKeepsTheFileParsableIsWritten()
    {
        using var sandbox = ToolTestWorkspace.Create();
        var path = sandbox.Write("src/Cart.cs", Cart);

        var result = await new ReplaceInFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                ReplaceInFileTool.Name,
                """{"path":"src/Cart.cs","find":"return price * count;","replace":"return (price * count) + 1;"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.False(result.IsError);
        Assert.Contains("(price * count) + 1", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileThatWasAlreadyBrokenStaysEditable()
    {
        using var sandbox = ToolTestWorkspace.Create();

        // A deliberate work-in-progress: the class is missing its closing brace before the edit touches it.
        var broken = "namespace Demo;\n\npublic static class Cart\n{\n    public static int Total(int price) => price;\n";
        var path = sandbox.Write("src/Cart.cs", broken);

        var result = await new ReplaceInFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                ReplaceInFileTool.Name,
                """{"path":"src/Cart.cs","find":"=> price;","replace":"=> price + 1;"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.False(result.IsError);
        Assert.Contains("price + 1", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATextFileIsNotParsedAsCSharp()
    {
        using var sandbox = ToolTestWorkspace.Create();
        var path = sandbox.Write("notes.txt", "class A {\n");

        var result = await new ReplaceInFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(ReplaceInFileTool.Name, """{"path":"notes.txt","find":"class A {","replace":"class B {"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.False(result.IsError);
        Assert.Equal("class B {\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OverwritingParsableCSourceWithBrokenCSourceIsRefused()
    {
        using var sandbox = ToolTestWorkspace.Create();
        sandbox.Write("src/Cart.cs", Cart);

        // The escape hatch the edit gate would otherwise leave open: refuse the fragment edit, then write the whole file.
        var result = await new WriteFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                WriteFileTool.Name,
                """{"path":"src/Cart.cs","content":"namespace Demo;\n\npublic static class Cart\n{\n    public static int Total(int price) => price * count;\n"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Contains("new syntax error", result.Content, StringComparison.Ordinal);
        Assert.Contains("replace_in_file", result.Content, StringComparison.Ordinal);
        Assert.Equal(Cart, await File.ReadAllTextAsync(sandbox.FullPath("src/Cart.cs"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OverwritingWithSourceThatStillParsesIsWritten()
    {
        using var sandbox = ToolTestWorkspace.Create();
        var path = sandbox.Write("src/Cart.cs", Cart);

        var result = await new WriteFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(
                WriteFileTool.Name,
                """{"path":"src/Cart.cs","content":"namespace Demo;\n\npublic static class Cart\n{\n    public static int Total(int price) => price * 2;\n}\n"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.False(result.IsError);
        Assert.Contains("price * 2", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatingANewFileIsNotGated()
    {
        using var sandbox = ToolTestWorkspace.Create();

        // Creating a file is often the first half of a two-step change, and there is no working state to protect yet.
        var result = await new WriteFileTool().ExecuteAsync(
            ToolTestWorkspace.Call(WriteFileTool.Name, """{"path":"src/Draft.cs","content":"public static class Draft\n"}"""),
            sandbox.Context,
            TestContext.Current.CancellationToken);

        Assert.False(result.IsError);
        Assert.True(File.Exists(sandbox.FullPath("src/Draft.cs")));
    }
}
