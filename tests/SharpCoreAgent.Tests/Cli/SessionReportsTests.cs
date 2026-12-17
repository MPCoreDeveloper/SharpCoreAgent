using SharpCoreAgent.Application;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Tools;
using SharpCoreAgent.Infrastructure.Providers;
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

    [Fact]
    public void UsageNamesEachModelThenTheSessionTotal()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        session.RecordUsage("deepseek:deepseek-flash", new TokenUsage(1_200, 400));
        using var output = new StringWriter();

        SessionReports.PrintUsage(session, AnsiTheme.Plain, output);

        var text = output.ToString();
        Assert.Contains("deepseek:deepseek-flash", text, StringComparison.Ordinal);
        Assert.Contains("1200 in / 400 out", text, StringComparison.Ordinal);
        Assert.Contains("1 turn(s)", text, StringComparison.Ordinal);
        Assert.Contains("total", text, StringComparison.Ordinal);
    }

    [Fact]
    public void UsageSaysSoWhenNothingHasRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();

        SessionReports.PrintUsage(Session(workspace), AnsiTheme.Plain, output);

        Assert.Contains("no usage reported yet", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CostPrintsTheAsOfDateBeforeTheAmountItPrices()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        session.RecordUsage("deepseek:deepseek-flash", new TokenUsage(1_000, 500));
        using var output = new StringWriter();

        SessionReports.PrintCost(session, AnsiTheme.Plain, output);

        var text = output.ToString();
        Assert.Contains($"prices as of {ModelPricing.AsOf:yyyy-MM-dd}", text, StringComparison.Ordinal);
        Assert.Contains(ModelPricing.Currency, text, StringComparison.Ordinal);
        Assert.Contains("$0.0009", text, StringComparison.Ordinal);
    }

    [Fact]
    public void CostNeverPrintsAZeroForWhatItCannotPrice()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        session.RecordUsage("mystery:model-x", new TokenUsage(900, 300));
        using var output = new StringWriter();

        SessionReports.PrintCost(session, AnsiTheme.Plain, output);

        var text = output.ToString();
        Assert.Contains("no price known", text, StringComparison.Ordinal);
        Assert.Contains("unknown: no line could be priced and measured", text, StringComparison.Ordinal);
        Assert.DoesNotContain("$0.00", text, StringComparison.Ordinal);
    }

    [Fact]
    public void CostSaysSoWhenNothingHasRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        using var output = new StringWriter();

        SessionReports.PrintCost(Session(workspace), AnsiTheme.Plain, output);

        Assert.Contains("no usage reported yet, so no cost is known", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FilesSaysSoBeforeTheFirstTurn()
    {
        using var output = new StringWriter();

        SessionReports.PrintFiles(null, AnsiTheme.Plain, output);

        Assert.Contains("no turn has run yet", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FilesSaysSoWhenTheTurnTouchedNothing()
    {
        using var output = new StringWriter();

        SessionReports.PrintFiles(Report(), AnsiTheme.Plain, output);

        Assert.Contains("changed no files and ran no commands", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FilesListsWhatTheTurnCreatedAndRan()
    {
        using var output = new StringWriter();

        SessionReports.PrintFiles(
            Report(
                ToolResult.Success("c1", "write_file", "wrote", new ToolEffect(ToolEffectKind.Created, "src/Added.cs")),
                ToolResult.Success("c2", "run_command", "ran", new ToolEffect(ToolEffectKind.CommandRun, "dotnet test"))),
            AnsiTheme.Plain,
            output);

        var text = output.ToString();
        Assert.Contains("src/Added.cs", text, StringComparison.Ordinal);
        Assert.Contains("dotnet test", text, StringComparison.Ordinal);
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);

    private static AgentReport Report(params ToolResult[] results) =>
        new()
        {
            Outcome = AgentOutcome.Completed,
            ModelId = "deepseek:deepseek-chat",
            ToolResults = results,
        };
}

