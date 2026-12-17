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
/// The slash-command dispatch that left <c>ChatCommand</c>. Every case drives <c>ConsoleCommands.Run</c>
/// with two <see cref="StringWriter"/>s, which is the whole point of the move: the answers and the refusals
/// are readable without a console, and the one command the host keeps (<c>/config</c>) comes back as an
/// argument rather than as a side effect.
/// </summary>
public sealed class ConsoleCommandsTests
{
    [Theory]
    [InlineData("/exit")]
    [InlineData("/quit")]
    public void ExitAndQuitStopTheLoop(string line)
    {
        using var workspace = ToolTestWorkspace.Create();
        var (result, _, _) = Run(workspace, line);

        Assert.False(result.KeepGoing);
    }

    [Fact]
    public void EveryOtherCommandKeepsTheLoopReading()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (result, _, _) = Run(workspace, "/frobnicate");

        Assert.True(result.KeepGoing);
    }

    [Fact]
    public void HelpPrintsTheCommandList()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/help");

        Assert.Contains("/budget", output, StringComparison.Ordinal);
        Assert.Contains("/roles", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelReportsTheActiveModel()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/model");

        Assert.Contains("deepseek:deepseek-chat", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelSwitchesOnAQualifiedName()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, output, _) = Run(workspace, "/model deepseek:deepseek-flash", session);

        Assert.Equal("deepseek-flash", session.ActiveModel.Id);
        Assert.Contains("deepseek:deepseek-flash", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelRefusesAProviderItDoesNotKnow()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, _, error) = Run(workspace, "/model nowhere:model-x", session);

        Assert.Equal("deepseek-chat", session.ActiveModel.Id);
        Assert.Contains("unknown model", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ApprovalReportsTheModeAndWhatItMeans()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, error) = Run(workspace, "/approval");

        Assert.Contains("ask", output, StringComparison.Ordinal);
        Assert.Contains("destructive tools ask first", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Fact]
    public void ApprovalSetsTheModeAndConfirmsOnTheErrorWriter()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, _, error) = Run(workspace, "/approval readonly", session);

        Assert.Equal(ApprovalMode.ReadOnly, session.Approval);
        Assert.Contains("read-only tools only", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ApprovalForgetMakesTheWavedThroughToolsAskAgain()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        session.ApproveTool("write_file");
        var (_, output, _) = Run(workspace, "/approval forget", session);

        Assert.Empty(session.ApprovedTools);
        Assert.Contains("ask again", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModeSwitchesToThePlannerModelAndBackToTheSessionModel()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var cli = CliOptions.Parse(["--planner", "deepseek:deepseek-flash"], _ => null);

        Run(workspace, "/mode plan", session, cli);
        Assert.Equal(AgentMode.Plan, session.Mode);
        Assert.Equal("deepseek-flash", session.ActiveModel.Id);

        Run(workspace, "/mode act", session, cli);
        Assert.Equal(AgentMode.Act, session.Mode);
        Assert.Equal("deepseek-chat", session.ActiveModel.Id);
    }

    [Fact]
    public void ModeReportsTheCurrentMode()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/mode");

        Assert.Contains("mode:", output, StringComparison.Ordinal);
        Assert.Contains("act", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigIsHandedBackToTheHostInsteadOfRun()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (result, output, error) = Run(workspace, "/config set approval allow");

        Assert.Equal("set approval allow", result.ConfigArgument);
        Assert.Empty(output);
        Assert.Empty(error);
    }

    [Fact]
    public void UnknownCommandNamesItselfOnTheErrorWriter()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, error) = Run(workspace, "/frobnicate");

        Assert.Empty(output);
        Assert.Contains("unknown command '/frobnicate'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesSaysSoBeforeAnyTurn()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/files");

        Assert.Contains("no turn has run yet", output, StringComparison.Ordinal);
    }

    [Fact]
    public void CompactSaysTheTranscriptAlreadyFits()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/compact");

        Assert.Contains("nothing to compact", output, StringComparison.Ordinal);
    }

    [Fact]
    public void SessionShowsThePathWhenSavingIsOn()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/session", path: "sessions/one.json");

        Assert.Contains("sessions/one.json", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RootsPrintsTheWorkspace()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/roots");

        Assert.Contains(Path.GetFileName(workspace.Root), output, StringComparison.Ordinal);
    }

    [Fact]
    public void CostSaysNoCostIsKnownBeforeAnyUsage()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/cost");

        Assert.Contains("no cost is known", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ApprovalListsTheWavedThroughTools()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        session.ApproveTool("write_file");
        var (_, output, _) = Run(workspace, "/approval", session);

        Assert.Contains("approved", output, StringComparison.Ordinal);
        Assert.Contains("write_file", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModeRefusesAWordItCannotRead()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, _, error) = Run(workspace, "/mode sideways");

        Assert.Contains("usage: /mode plan|act", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelTakesAnAliasAndRefusesAModelWithoutTools()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, _, error) = Run(workspace, "/model r1", session);

        Assert.Equal("deepseek-chat", session.ActiveModel.Id);
        Assert.Contains("deepseek-reasoner", error, StringComparison.Ordinal);
        Assert.Contains("not supporting tool calls", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelTakesABareIdentifierWithinTheProvider()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, output, _) = Run(workspace, "/model deepseek-flash", session);

        Assert.Equal("deepseek-flash", session.ActiveModel.Id);
        Assert.Contains("deepseek:deepseek-flash", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelTakesAnUnknownBareIdentifierAtFaceValue()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var (_, output, _) = Run(workspace, "/model nope", session);

        // Not a refusal: `DeepSeekChatModel.DescriptorFor` fabricates a descriptor for an id it does not know,
        // so a model published after this build is usable without one. Recorded as behaviour rather than
        // presented as an assertion about typo safety — "nope" is taken at face value here.
        Assert.Equal("nope", session.ActiveModel.Id);
        Assert.Contains("deepseek:nope", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelSaysWhenTheProviderCannotResolveTheIdAtAll()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = new AgentSession(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("mystery", "unknown", "Unknown"),
            ApprovalMode.Ask);
        var (_, _, error) = Run(workspace, "/model anything", session);

        Assert.Contains("mystery", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ModeKeepsTheCurrentModelWhenTheRoleNamesOneWithoutTools()
    {
        using var workspace = ToolTestWorkspace.Create();
        var session = Session(workspace);
        var cli = CliOptions.Parse(["--planner", "deepseek:deepseek-reasoner"], _ => null);
        var (_, _, error) = Run(workspace, "/mode plan", session, cli);

        Assert.Equal(AgentMode.Plan, session.Mode);
        Assert.Equal("deepseek-chat", session.ActiveModel.Id);
        Assert.Contains("role keeps the current model", error, StringComparison.Ordinal);
    }

    [Fact]
    public void CompactAcceptsAWindowAndStillSaysThereIsNothingToDrop()
    {
        using var workspace = ToolTestWorkspace.Create();
        var (_, output, _) = Run(workspace, "/compact 4");

        Assert.Contains("nothing to compact", output, StringComparison.Ordinal);
    }

    private static (ConsoleCommandResult Result, string Output, string Error) Run(
        ToolTestWorkspace workspace,
        string line,
        AgentSession? session = null,
        CliOptions? cli = null,
        string path = "sessions/one.json")
    {
        session ??= Session(workspace);
        cli ??= CliOptions.Parse([], _ => null);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var result = ConsoleCommands.Run(line, session, null, cli, path, AnsiTheme.Plain, output, error);
        return (result, output.ToString(), error.ToString());
    }

    private static AgentSession Session(ToolTestWorkspace workspace) =>
        new(
            Workspace.Create(workspace.Root),
            new ModelDescriptor("deepseek", "deepseek-chat", "DeepSeek Chat"),
            ApprovalMode.Ask);
}