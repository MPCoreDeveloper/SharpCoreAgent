using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Tools;
using SharpCoreAgent.Tests.Support;
using Xunit;

namespace SharpCoreAgent.Tests.Transcript;

/// <summary>
/// The presenter is where three surfaces agree on what a stream means. These tests pin the fold: which delta
/// continues a block, which one closes it, how a tool keeps its own output, and what a turn leaves behind.
/// </summary>
public sealed class TranscriptBuilderTests
{
    [Fact]
    public async Task AReasoningTraceAndAnAnswerBecomeTwoBlocks()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new AgentThinkingDelta("The test fails because "));
        await Send(builder, new AgentThinkingDelta("the sum ignores the quantity."));
        await Send(builder, new AgentTextDelta("I will fix the sum."));

        var items = builder.Snapshot();

        Assert.Collection(
            items,
            item => Assert.Equal("The test fails because the sum ignores the quantity.", Assert.IsType<ThinkingItem>(item).Text),
            item => Assert.Equal("I will fix the sum.", Assert.IsType<AssistantTextItem>(item).Text));
    }

    [Fact]
    public async Task TextDeltasContinueOneBlock()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new AgentTextDelta("Hello"));
        await Send(builder, new AgentTextDelta(", world"));

        var item = Assert.IsType<AssistantTextItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal("Hello, world", item.Text);
    }

    [Fact]
    public async Task AToolKeepsItsOutputStreamAndItsMeasuredDuration()
    {
        var time = new ManualTimeProvider();
        var builder = new TranscriptBuilder(time);

        await Send(builder, new ToolRequested("call-1", "read_file", "{\"path\":\"a.cs\"}"));
        await Send(builder, new ToolOutputDelta("call-1", "read_file", "line 1\n"));
        await Send(builder, new ToolOutputDelta("call-1", "read_file", "line 2\n"));
        time.Advance(TimeSpan.FromSeconds(3));
        await Send(builder, new ToolFinished("call-1", "read_file", IsError: false, "12 ms · 2 lines"));

        var tool = Assert.IsType<ToolCallItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal("line 1\nline 2\n", tool.Output);
        Assert.Equal(ToolStatus.Ok, tool.Status);
        Assert.Equal(TimeSpan.FromSeconds(3), tool.Duration);
        Assert.Equal("12 ms · 2 lines", tool.Summary);
    }

    [Fact]
    public async Task AFailedToolIsMarkedFailed()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new ToolRequested("call-1", "dotnet_verify", "{}"));
        await Send(builder, new ToolFinished("call-1", "dotnet_verify", IsError: true, "1 error"));

        var tool = Assert.IsType<ToolCallItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal(ToolStatus.Failed, tool.Status);
        Assert.Equal("1 error", tool.Summary);
    }

    [Fact]
    public async Task OutputForAnUnknownCallIsIgnoredRatherThanInventingATool()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new ToolOutputDelta("call-9", "run_shell", "orphan output"));

        Assert.Empty(builder.Snapshot());
    }

    [Fact]
    public async Task AFallbackIsANoticeBeforeTheAnswer()
    {
        var builder = new TranscriptBuilder();

        await Send(
            builder,
            new FallbackAttempted(new FallbackUsed("deepseek:deepseek-chat", 401, "unauthorized", "grok:grok-4.7")));
        await Send(builder, new AgentTextDelta("answer"));

        var items = builder.Snapshot();
        var notice = Assert.IsType<NoticeItem>(items[0]);
        Assert.Equal(NoticeKind.Fallback, notice.Kind);
        Assert.Contains("grok-4.7", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACompactionSaysHowMuchWentAndHowMuchStayed()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new ContextCompacted(Dropped: 4, Kept: 12));

        var notice = Assert.IsType<NoticeItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal(NoticeKind.Compaction, notice.Kind);
        Assert.Contains("dropped 4", notice.Text, StringComparison.Ordinal);
        Assert.Contains("12", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATurnEndsWithTheSameReportTheCallerReceives()
    {
        var builder = new TranscriptBuilder();
        var report = Report();

        await Send(builder, new AgentTextDelta("done"));
        await Send(builder, new TurnFinished(report));

        var summary = Assert.IsType<SummaryItem>(builder.Snapshot()[^1]);
        Assert.Same(report, summary.Report);
    }

    [Fact]
    public void AnApprovalStaysOpenUntilItIsAnswered()
    {
        var builder = new TranscriptBuilder();
        var request = new ToolApprovalRequest(
            "write_file",
            ToolSafety.Destructive,
            "write src/Cart.cs",
            "{\"path\":\"src/Cart.cs\"}")
        {
            Preview = "@@ -1 +1 @@",
        };

        var approval = builder.BeginApproval(request);
        Assert.Null(approval.Outcome);

        Assert.True(builder.ResolveApproval(approval.Id, ApprovalOutcome.Approved));

        var item = Assert.IsType<ApprovalItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal(ApprovalOutcome.Approved, item.Outcome);
        Assert.Equal("@@ -1 +1 @@", item.Preview);
        Assert.Equal("write_file", item.ToolName);
        Assert.False(builder.ResolveApproval("approval-does-not-exist", ApprovalOutcome.Denied));
    }

    [Fact]
    public void AUserPromptOpensTheTranscriptAndKeepsItsImageNames()
    {
        var builder = new TranscriptBuilder();

        builder.AddUserPrompt("what is wrong with this screenshot?", ["shot.png"]);

        var prompt = Assert.IsType<UserMessageItem>(Assert.Single(builder.Snapshot()));
        Assert.Equal("what is wrong with this screenshot?", prompt.Text);
        Assert.Equal(["shot.png"], prompt.ImageNames);
    }

    [Fact]
    public void ASurfaceFailureIsShownAsAnErrorBlock()
    {
        var builder = new TranscriptBuilder();

        builder.AddError("no credential for deepseek: set DEEPSEEK_API_KEY");

        var error = Assert.IsType<ErrorItem>(Assert.Single(builder.Snapshot()));
        Assert.Contains("DEEPSEEK_API_KEY", error.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTranscriptKeepsItsCeilingAndSaysSo()
    {
        var builder = new TranscriptBuilder(maxItems: 16);
        for (var index = 0; index < 40; index++)
        {
            builder.AddNotice(NoticeKind.Info, $"note {index}");
        }

        await Send(builder, new TurnFinished(Report()));

        var items = builder.Snapshot();
        Assert.InRange(items.Count, 1, 17);
        var notice = Assert.IsType<NoticeItem>(items[0]);
        Assert.Equal(NoticeKind.Truncated, notice.Kind);
    }

    [Fact]
    public async Task EveryMutationAdvancesTheVersionSoARendererCanSkipAQuietFrame()
    {
        var builder = new TranscriptBuilder();
        var before = builder.Version;

        await Send(builder, new AgentTextDelta("a"));

        Assert.True(builder.Version > before);
    }

    [Fact]
    public async Task ATextDeltaAfterAToolStartsANewAnswerBlock()
    {
        var builder = new TranscriptBuilder();

        await Send(builder, new AgentTextDelta("first"));
        await Send(builder, new ToolRequested("call-1", "read_file", "{}"));
        await Send(builder, new ToolFinished("call-1", "read_file", IsError: false, "ok"));
        await Send(builder, new AgentTextDelta("second"));

        var items = builder.Snapshot();
        Assert.Equal("first", Assert.IsType<AssistantTextItem>(items[0]).Text);
        Assert.IsType<ToolCallItem>(items[1]);
        Assert.Equal("second", Assert.IsType<AssistantTextItem>(items[2]).Text);
    }

    private static AgentReport Report() => new()
    {
        Outcome = AgentOutcome.Completed,
        ModelId = "demo:demo-scripted",
        Iterations = 2,
    };

    private static ValueTask Send(TranscriptBuilder builder, AgentEvent agentEvent) =>
        builder.OnEventAsync(agentEvent, CancellationToken.None);
}

