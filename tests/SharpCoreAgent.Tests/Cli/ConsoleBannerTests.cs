using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Tests.Tools;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The banner, moved out of <c>ChatCommand</c> as the last of its rendering. The box is text, so the assertions
/// are about the text: what it names, and that every row is the same width.
/// </summary>
public sealed class ConsoleBannerTests
{
    [Fact]
    public async Task TheBannerNamesTheWorkspaceTheModelAndTheApproval()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var error = new StringWriter();

        await ConsoleBanner.WriteBannerAsync(
            Session(workspace), CliOptions.Parse([], _ => null), "sessions/one.json", AnsiTheme.Plain, null, error,
            TestContext.Current.CancellationToken);

        var text = error.ToString();
        Assert.Contains("workspace", text, StringComparison.Ordinal);
        Assert.Contains("deepseek:deepseek-chat", text, StringComparison.Ordinal);
        Assert.Contains("mode act", text, StringComparison.Ordinal);
        Assert.Contains("budget default", text, StringComparison.Ordinal);
        Assert.Contains("/exit leaves", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheBannerNamesTheRolesOnlyWhenOneIsSet()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var withoutRoles = new StringWriter();
        using var withRoles = new StringWriter();

        await ConsoleBanner.WriteBannerAsync(
            Session(workspace), CliOptions.Parse([], _ => null), "p.json", AnsiTheme.Plain, null, withoutRoles,
            TestContext.Current.CancellationToken);
        await ConsoleBanner.WriteBannerAsync(
            Session(workspace),
            CliOptions.Parse(["--reviewer", "deepseek:deepseek-flash"], _ => null),
            "p.json",
            AnsiTheme.Plain,
            null,
            withRoles,
            TestContext.Current.CancellationToken);

        Assert.DoesNotContain("roles", withoutRoles.ToString(), StringComparison.Ordinal);
        Assert.Contains("roles", withRoles.ToString(), StringComparison.Ordinal);
        Assert.Contains("deepseek:deepseek-flash", withRoles.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryRowOfTheBoxIsTheSameWidth()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var error = new StringWriter();

        await ConsoleBanner.WriteBannerAsync(
            Session(workspace), CliOptions.Parse([], _ => null), "sessions/one.json", AnsiTheme.Plain, null, error,
            TestContext.Current.CancellationToken);

        var rows = error.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith('│'))
            .ToArray();

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal(rows[0].Length, row.Length));
    }

    [Fact]
    public void TheWorkspaceLineNamesTheLabelAndTheRoot()
    {
        using var workspace = ToolTestWorkspace.Create();

        var line = ConsoleBanner.WorkspaceLine(Session(workspace), AnsiTheme.Plain);

        Assert.StartsWith("workspace:", line, StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(workspace.Root), line, StringComparison.Ordinal);
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
}
