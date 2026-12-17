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
/// The reports that left <c>ChatCommand</c>. They take a writer rather than a console, so the assertion is the
/// text a developer sees without redirecting a process global — and the architecture test's console rule stays
/// intact.
/// </summary>
public sealed class SessionReportsTests
{
    [Fact]
    public void RolesListsEveryRoleAndNamesTheSessionModelWhenNoRoleIsSet()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = new AgentSession(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
        using var output = new StringWriter();

        SessionReports.PrintRoles(CliOptions.Parse([], _ => null), session, AnsiTheme.Plain, output);

        var text = output.ToString();
        foreach (var role in AgentRoles.All)
        {
            Assert.Contains(AgentRoles.Label(role), text, StringComparison.Ordinal);
        }

        Assert.Contains("(session model)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RolesNamesTheModelAClipNamedForTheRole()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = new AgentSession(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
        using var output = new StringWriter();

        SessionReports.PrintRoles(
            CliOptions.Parse(["--reviewer", "deepseek:deepseek-reasoner"], _ => null),
            session,
            AnsiTheme.Plain,
            output);

        Assert.Contains("deepseek:deepseek-reasoner", output.ToString(), StringComparison.Ordinal);
    }
}
