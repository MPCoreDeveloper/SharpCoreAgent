using SharpCoreAgent.Application;
using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Cli.Sessions;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The plain surface end to end over events: a settled item is printed once, in order, without colour — and a
/// tool that is still running holds the queue instead of letting later items overtake it.
/// </summary>
[Collection(CliConsole.Name)]
public sealed class PlainSurfaceTests
{
    [Fact]
    public async Task AFinishedTurnPrintsItsItemsInOrder()
    {
        using var output = new StringWriter();
        var surface = new PlainSurface(output, quiet: false);

        await surface.OnEventAsync(new TurnStarted("demo:demo-scripted"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new AgentTextDelta("the answer"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new TurnFinished(Report()), TestContext.Current.CancellationToken);

        var lines = Lines(output);
        Assert.Equal(["assistant: the answer", "turn: completed · 1 iteration(s) · 10 in / 5 out"], lines);
    }

    [Fact]
    public async Task AToolIsPrintedOnceAfterItFinishesRatherThanTwice()
    {
        using var output = new StringWriter();
        var surface = new PlainSurface(output, quiet: false);

        await surface.OnEventAsync(new ToolRequested("c1", "read_file", """{"path":"a.txt"}"""), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new ToolFinished("c1", "read_file", false, "ok"), TestContext.Current.CancellationToken);

        var lines = Lines(output);
        Assert.Single(lines);
        Assert.StartsWith("tool: read_file · ok", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task QuietDropsThinkingButKeepsTheAnswer()
    {
        using var output = new StringWriter();
        var surface = new PlainSurface(output, quiet: true);

        await surface.OnEventAsync(new AgentThinkingDelta("weighing it up"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new AgentTextDelta("the answer"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new TurnFinished(Report()), TestContext.Current.CancellationToken);

        var lines = Lines(output);
        Assert.Contains("assistant: the answer", lines);
        Assert.DoesNotContain(lines, line => line.StartsWith("thinking:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoLineCarriesAnEscapeByte()
    {
        using var output = new StringWriter();
        var surface = new PlainSurface(output, quiet: false);

        await surface.OnEventAsync(new AgentThinkingDelta("hmm"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new ToolRequested("c1", "read_file", "{}"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new ToolFinished("c1", "read_file", true, "denied"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new AgentTextDelta("carrying on"), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new TurnFinished(Report()), TestContext.Current.CancellationToken);

        Assert.DoesNotContain('\u001b', output.ToString());
    }

    [Fact]
    public async Task TheFoldIsAvailableToACallerThatWantsTheItemsToo()
    {
        var surface = new PlainSurface(new StringWriter(), quiet: false);

        await surface.OnEventAsync(new AgentTextDelta("the answer"), TestContext.Current.CancellationToken);

        Assert.Contains(surface.Transcript.Snapshot(), item => item is AssistantTextItem);
    }

    [Fact]
    public async Task AStreamedAnswerBecomesOneLineWhenTheTurnEnds()
    {
        using var output = new StringWriter();
        var surface = new PlainSurface(output, quiet: false);

        await surface.OnEventAsync(new AgentTextDelta("read_file succeeded. "), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new AgentTextDelta("It reported: 3 lines."), TestContext.Current.CancellationToken);
        await surface.OnEventAsync(new TurnFinished(Report()), TestContext.Current.CancellationToken);

        var lines = Lines(output);
        Assert.Equal(2, lines.Length);
        Assert.Equal("assistant: read_file succeeded. It reported: 3 lines.", lines[0]);
    }

    private static string[] Lines(StringWriter output) =>
        output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static AgentReport Report() =>
        new()
        {
            Outcome = AgentOutcome.Completed,
            ModelId = "demo:demo-scripted",
            Iterations = 1,
            Usage = new TokenUsage(10, 5),
        };
}
