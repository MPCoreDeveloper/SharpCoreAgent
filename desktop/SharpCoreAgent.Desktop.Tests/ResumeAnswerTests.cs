using System.IO;
using Xunit;

namespace SharpCoreAgent.Desktop.Tests;

/// <summary>
/// What a resume response means to the window: draw it, say why not, or say the task is gone.
/// </summary>
/// <remarks>
/// The mapping is static so it can be tested without a server, and it is tested because this is the third contract in
/// this product that crosses the wire as JSON — the two session projections drifted before, both times by a name. The
/// bodies here are the shapes the endpoints actually write, copied rather than invented.
/// </remarks>
public sealed class ResumeAnswerTests
{
    private const string Detail = """
        {"id":"20261220T090000Z","title":"read the file","model":"deepseek:deepseek-chat",
         "createdAtUtc":"2026-12-20T09:00:00+00:00","updatedAtUtc":"2026-12-20T09:03:00+00:00",
         "messages":[
           {"role":"system","text":"rules","tool":null,"arguments":null,"isError":false},
           {"role":"user","text":"read the file","tool":null,"arguments":null,"isError":false},
           {"role":"assistant","text":"on it","tool":"read_file","arguments":"{\"path\":\"a.cs\"}","isError":false},
           {"role":"tool","text":"contents","tool":"read_file","arguments":null,"isError":false},
           {"role":"tool","text":"missing","tool":"read_file","arguments":null,"isError":true}]}
        """;

    [Fact]
    public void AResumedSessionComesBackAsATranscript()
    {
        var answer = ChatClient.ReadAnswer(200, Detail, "asked-for");

        Assert.NotNull(answer.Transcript);
        Assert.Null(answer.Error);
        Assert.Equal("20261220T090000Z", answer.Transcript.Id);
        Assert.Equal("read the file", answer.Transcript.Title);
        Assert.Equal("deepseek:deepseek-chat", answer.Transcript.Model);
        Assert.Equal(5, answer.Transcript.Messages.Count);
        Assert.Equal("assistant", answer.Transcript.Messages[2].Role);
        Assert.Equal("read_file", answer.Transcript.Messages[2].Tool);
        Assert.Equal("{\"path\":\"a.cs\"}", answer.Transcript.Messages[2].Arguments);
        Assert.True(answer.Transcript.Messages[4].IsError);
    }

    [Fact]
    public void ARefusalCarriesTheAgentsOwnSentence()
    {
        var answer = ChatClient.ReadAnswer(409, """{"error":"DEEPSEEK_API_KEY is not set for deepseek:deepseek-chat"}""", "id");

        Assert.Null(answer.Transcript);
        Assert.Equal("DEEPSEEK_API_KEY is not set for deepseek:deepseek-chat", answer.Error);
    }

    [Fact]
    public void ARefusalWithAnUnreadableBodyStillSaysSomething()
    {
        // A 409 with no JSON would otherwise reach the window as a silent failure, which reads as "resumed" nowhere.
        var answer = ChatClient.ReadAnswer(409, string.Empty, "id");

        Assert.Null(answer.Transcript);
        Assert.False(string.IsNullOrWhiteSpace(answer.Error));
    }

    [Fact]
    public void AGoneSessionIsNeitherResumedNorRefused()
    {
        var answer = ChatClient.ReadAnswer(404, string.Empty, "id");

        Assert.Null(answer.Transcript);
        Assert.Null(answer.Error);
    }
}