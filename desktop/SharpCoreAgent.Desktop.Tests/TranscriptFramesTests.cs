using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// The frame mapping: one server-sent-event frame in, the rows the window draws out.
/// </summary>
/// <remarks>
/// Two of these cases are defects that reached a running window before they had a test. The first is a
/// <c>report</c> frame, whose <c>files</c> and <c>commands</c> are arrays: <c>JsonElement.TryGetInt64</c> throws
/// on those rather than returning false, so every finished turn killed the event stream. The second is a frame
/// the window cannot parse: it used to be dropped, and now it is shown, because silence is the worst thing a
/// transcript can do.
/// </remarks>
public sealed class TranscriptFramesTests
{
    [Fact]
    public void AReportWithArraysCountsThemInsteadOfThrowing()
    {
        const string Frame = """
            {"type":"report","outcome":"completed","model":"deepseek:deepseek-flash","iterations":2,
             "inputTokens":8214,"outputTokens":17,"files":["a.cs","b.cs"],"commands":["dotnet build"],
             "detail":null,"unverified":false}
            """;

        var rows = TranscriptFrames.Read(Frame);

        var row = Assert.Single(rows);
        Assert.Equal(RowKind.Report, row.Kind);
        Assert.Equal("done: completed - 2 iteration(s), 8,214 in / 17 out, 2 file(s), 1 command(s)", row.Text);
    }

    [Fact]
    public void AReportMissingEveryOptionalFieldStillRenders()
    {
        var row = Assert.Single(TranscriptFrames.Read("""{"type":"report"}"""));

        Assert.Equal(RowKind.Report, row.Kind);
        Assert.Equal("done: ? - 0 iteration(s), 0 in / 0 out, 0 file(s), 0 command(s)", row.Text);
    }

    [Fact]
    public void AFailedToolIsAFailedRow()
    {
        var row = Assert.Single(
            TranscriptFrames.Read("""{"type":"tool_finished","callId":"c1","tool":"shell","ok":false,"summary":"exit 2"}"""));

        Assert.Equal(RowKind.ToolFailed, row.Kind);
        Assert.Equal("  failed - exit 2", row.Text);
        Assert.Equal("c1", row.CallId);
    }

    [Fact]
    public void ASuccessfulToolIsASucceededRow()
    {
        var row = Assert.Single(
            TranscriptFrames.Read("""{"type":"tool_finished","callId":"c1","tool":"read_file","ok":true,"summary":"f README.md"}"""));

        Assert.Equal(RowKind.ToolSucceeded, row.Kind);
        Assert.Equal("  ok - f README.md", row.Text);
    }

    [Fact]
    public void AnApprovalCarriesItsIdAndPreview()
    {
        var row = Assert.Single(
            TranscriptFrames.Read(
                """{"type":"approval_requested","id":7,"tool":"write_file","summary":"src/a.cs","arguments":{"path":"src/a.cs"},"preview":"+ one line"}"""));

        Assert.Equal(RowKind.ApprovalRequested, row.Kind);
        Assert.Equal(7, row.ApprovalId);
        Assert.Equal("+ one line", row.Preview);
        Assert.Equal("allow write_file?   src/a.cs", row.Text);
    }

    [Fact]
    public void AnApprovalWithoutAPreviewSaysSoBySayingNothing()
    {
        var row = Assert.Single(
            TranscriptFrames.Read("""{"type":"approval_requested","id":1,"tool":"shell","summary":"dotnet test"}"""));

        Assert.Null(row.Preview);
        Assert.Null(row.CallId);
    }

    [Fact]
    public void AToolCallShowsItsArgumentsAsTheyArrived()
    {
        var row = Assert.Single(
            TranscriptFrames.Read("""{"type":"tool_started","callId":"c9","tool":"list_directory","arguments":{"path":"."}}"""));

        Assert.Equal(RowKind.Tool, row.Kind);
        Assert.Equal("* list_directory {\"path\":\".\"}", row.Text);
        Assert.Equal("c9", row.CallId);
    }

    [Fact]
    public void TheDeltasStayOneRowPerFrameSoTheWindowCanAppendThem()
    {
        var thinking = Assert.Single(TranscriptFrames.Read("""{"type":"thinking_delta","text":"hmm "}"""));
        var answer = Assert.Single(TranscriptFrames.Read("""{"type":"text_delta","text":"cross"}"""));

        Assert.Equal(RowKind.Thinking, thinking.Kind);
        Assert.Equal("hmm ", thinking.Text);
        Assert.Equal(RowKind.Assistant, answer.Kind);
        Assert.Equal("cross", answer.Text);
    }

    [Fact]
    public void AFrameThatIsNotJsonIsShownRatherThanDropped()
    {
        var row = Assert.Single(TranscriptFrames.Read("this is not json"));

        Assert.Equal(RowKind.Notice, row.Kind);
        Assert.Equal("this is not json", row.Text);
    }

    [Fact]
    public void AFrameWhoseTypeThisBuildDoesNotKnowIsShownIntact()
    {
        const string Frame = """{"type":"something_new","payload":42}""";

        var row = Assert.Single(TranscriptFrames.Read(Frame));

        Assert.Equal(RowKind.Notice, row.Kind);
        Assert.Equal(Frame, row.Text);
    }

    [Fact]
    public void ACompactionCountsTheNumbersItWasGiven()
    {
        var row = Assert.Single(TranscriptFrames.Read("""{"type":"context_compacted","dropped":12,"kept":3}"""));

        Assert.Equal(RowKind.Notice, row.Kind);
        Assert.Equal("context compacted: 12 dropped, 3 kept", row.Text);
    }

    [Fact]
    public void AFallbackNamesBothModelsAndTheReason()
    {
        var row = Assert.Single(
            TranscriptFrames.Read("""{"type":"fallback","from":"a","to":"b","status":429,"reason":"rate limited"}"""));

        Assert.Equal(RowKind.Warning, row.Kind);
        Assert.Equal("fallback: a -> b (rate limited)", row.Text);
    }

    [Fact]
    public void AnErrorIsAnErrorAndANoticeIsANotice()
    {
        Assert.Equal(RowKind.Error, Assert.Single(TranscriptFrames.Read("""{"type":"error","message":"boom"}""")).Kind);
        Assert.Equal(RowKind.Notice, Assert.Single(TranscriptFrames.Read("""{"type":"notice","message":"hi"}""")).Kind);
    }
}
