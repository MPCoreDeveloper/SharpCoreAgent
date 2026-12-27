using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using SharpCoreAgent.Cli;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// The web server on a real loopback port: the page, the state, a turn, and the refusals with nothing in them.
/// </summary>
/// <remarks>
/// Skips rather than fails where the platform refuses the prefix, the way <see cref="UiServerTests"/> does: a sandbox that
/// will not let <c>http.sys</c> register <c>http://127.0.0.1:&lt;port&gt;/</c> is a fact about the machine. The port is
/// chosen with <c>--port 0</c>, so two runs of the suite never collide. The turn is a stub, so the loop is not involved:
/// what is asserted is the transport — a prompt is accepted, the state is the state, and an event reaches the stream.
/// </remarks>
public sealed class ServeServerTests
{
    [Fact]
    public async Task TheRoutesAnswerAndRefusalsCarryNothing()
    {
        var hub = new ServeHub();
        var approver = new WebApprover(hub);
        var errors = new StringWriter(CultureInfo.InvariantCulture);
        var ran = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var approval = ApprovalMode.Ask;
        var mode = AgentMode.Act;

        if (!ServeServer.TryStart(
                0,
                hub,
                approver,
                (prompt, _) => { ran.TrySetResult(prompt); return Task.CompletedTask; },
                () => new ServeState("demo:demo", approval.ToString(), mode.ToString(), 0, long.MaxValue),
                _ => Task.FromResult<IReadOnlyList<SessionSummary>>([]),
                (_, _) => Task.FromResult<SessionDetail?>(null),
                (_, _) => Task.FromResult(ResumeOutcome.Missing),
                applied => approval = applied,
                applied => mode = applied,
                errors,
                out var server))
        {
            Assert.Skip($"the platform refused a loopback prefix: {errors}");
            return;
        }

        using (server)
        using (var cancellation = new CancellationTokenSource())
        {
            var serving = server!.ServeAsync(cancellation.Token);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var root = new Uri(server.Url);
            var token = TestContext.Current.CancellationToken;

            var page = await client.GetAsync(root, token);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("<!DOCTYPE html>", await page.Content.ReadAsStringAsync(token), StringComparison.Ordinal);
            Assert.Equal("no-store", string.Join(",", page.Headers.GetValues("Cache-Control")));

            var state = await client.GetAsync(new Uri(root, "/api/state"), token);
            Assert.Equal(HttpStatusCode.OK, state.StatusCode);
            using (var document = JsonDocument.Parse(await state.Content.ReadAsStringAsync(token)))
            {
                Assert.Equal("demo:demo", document.RootElement.GetProperty("model").GetString());
            }

            var empty = await client.PostAsync(
                new Uri(root, "/api/turn"),
                new StringContent("{}", Encoding.UTF8, "application/json"),
                token);
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

            var badSetting = await client.PostAsync(
                new Uri(root, "/api/settings"),
                new StringContent("{\"approval\":\"nope\"}", Encoding.UTF8, "application/json"),
                token);
            Assert.Equal(HttpStatusCode.BadRequest, badSetting.StatusCode);

            using var rebound = new HttpRequestMessage(HttpMethod.Get, root);
            rebound.Headers.Host = "evil.example";
            var foreign = await client.SendAsync(rebound, token);
            Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
            Assert.Empty(await foreign.Content.ReadAsStringAsync(token));

            var unknown = await client.GetAsync(new Uri(root, "/api/other"), token);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Empty(await unknown.Content.ReadAsStringAsync(token));

            var turn = await client.PostAsync(
                new Uri(root, "/api/turn"),
                new StringContent("{\"prompt\":\"hello\"}", Encoding.UTF8, "application/json"),
                token);
            Assert.Equal(HttpStatusCode.Accepted, turn.StatusCode);
            Assert.Equal("hello", await ran.Task.WaitAsync(TimeSpan.FromSeconds(10), token));

            await cancellation.CancelAsync();
            await serving;
        }
    }

    [Fact]
    public async Task ResumeAnswersThreeWaysAndOnlyOneOfThemIsASession()
    {
        var hub = new ServeHub();
        var approver = new WebApprover(hub);
        var errors = new StringWriter(CultureInfo.InvariantCulture);

        var transcript = new SessionDetail(
            "known",
            "a stored task",
            "demo:demo",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            [new SessionMessage("user", "hello", null, null, false)]);

        if (!ServeServer.TryStart(
                0,
                hub,
                approver,
                (_, _) => Task.CompletedTask,
                () => new ServeState("demo:demo", "ask", "act", 0, long.MaxValue),
                _ => Task.FromResult<IReadOnlyList<SessionSummary>>([]),
                (_, _) => Task.FromResult<SessionDetail?>(null),
                (id, _) => Task.FromResult(id switch
                {
                    "known" => ResumeOutcome.Resumed(transcript),
                    "refused" => ResumeOutcome.Refused("no key for demo:demo"),
                    _ => ResumeOutcome.Missing,
                }),
                _ => { },
                _ => { },
                errors,
                out var server))
        {
            Assert.Skip($"the platform refused a loopback prefix: {errors}");
            return;
        }

        using (server)
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
        {
            var serving = server!.ServeAsync(cancellation.Token);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var root = new Uri(server.Url);
            var token = TestContext.Current.CancellationToken;

            var resumed = await client.PostAsync(new Uri(root, "/api/sessions/known/resume"), null, token);
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
            using (var document = JsonDocument.Parse(await resumed.Content.ReadAsStringAsync(token)))
            {
                // The window draws the transcript from this answer, so the names it reads are the contract.
                Assert.Equal("known", document.RootElement.GetProperty("id").GetString());
                Assert.Equal("a stored task", document.RootElement.GetProperty("title").GetString());
                Assert.Equal(1, document.RootElement.GetProperty("messages").GetArrayLength());
            }

            var refused = await client.PostAsync(new Uri(root, "/api/sessions/refused/resume"), null, token);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            using (var document = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(token)))
            {
                Assert.Equal("no key for demo:demo", document.RootElement.GetProperty("error").GetString());
            }

            var missing = await client.PostAsync(new Uri(root, "/api/sessions/gone/resume"), null, token);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

            // An id with a slash in it is not an id: the path is not a licence to read another folder.
            var traversal = await client.PostAsync(new Uri(root, "/api/sessions/../secret/resume"), null, token);
            Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);

            await cancellation.CancelAsync();
            await serving;
        }
    }

    [Fact]
    public async Task AnEventReachesTheStreamingClient()
    {
        var hub = new ServeHub();
        var approver = new WebApprover(hub);
        var errors = new StringWriter(CultureInfo.InvariantCulture);

        if (!ServeServer.TryStart(
                0,
                hub,
                approver,
                (_, _) => Task.CompletedTask,
                () => new ServeState("demo:demo", "ask", "act", 0, long.MaxValue),
                _ => Task.FromResult<IReadOnlyList<SessionSummary>>([]),
                (_, _) => Task.FromResult<SessionDetail?>(null),
                (_, _) => Task.FromResult(ResumeOutcome.Missing),
                _ => { },
                _ => { },
                errors,
                out var server))
        {
            Assert.Skip($"the platform refused a loopback prefix: {errors}");
            return;
        }

        using (server)
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
        {
            var serving = server!.ServeAsync(cancellation.Token);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var root = new Uri(server.Url);

            using var response = await client.GetAsync(
                new Uri(root, "/api/events"),
                HttpCompletionOption.ResponseHeadersRead,
                cancellation.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellation.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var opening = await reader.ReadLineAsync(cancellation.Token);
            Assert.NotNull(opening);
            Assert.StartsWith(":", opening, StringComparison.Ordinal);

            hub.Publish(ServeEvents.Text("hi"));

            string? line;
            do
            {
                line = await reader.ReadLineAsync(cancellation.Token);
            }
            while (line is not null && !line.StartsWith("data: ", StringComparison.Ordinal));

            Assert.NotNull(line);
            Assert.Contains("\"text_delta\"", line, StringComparison.Ordinal);
            Assert.Contains("\"hi\"", line, StringComparison.Ordinal);

            await cancellation.CancelAsync();
            await serving;
        }
    }
}
