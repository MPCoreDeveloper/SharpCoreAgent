using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The four endpoints <c>sharpcoreagent serve</c> publishes, as a typed client.
/// </summary>
/// <remarks>
/// The host speaks the same contract the browser page speaks — <c>GET /api/state</c>, <c>GET /api/events</c>
/// (server-sent events), <c>POST /api/turn</c>, <c>POST /api/approval</c> and <c>POST /api/settings</c> — so a
/// terminal, a browser tab and this window can drive one session at the same time. Nothing here interprets a
/// transcript: frames are handed to the window as JSON text, which is why an unknown event type shows up as a
/// notice instead of a crash.
/// </remarks>
internal sealed class ChatClient : IDisposable
{
    private readonly HttpClient http;

    /// <summary>Points the client at the URL <c>serve</c> printed.</summary>
    /// <param name="url">The loopback base URL, ending in a slash.</param>
    public ChatClient(string url)
    {
        http = new HttpClient
        {
            BaseAddress = new Uri(url),
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>Reads the session's model, approval mode, plan/act mode and spend.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The state the status bar shows.</returns>
    public async Task<SessionState> StateAsync(CancellationToken cancellationToken)
    {
        var body = await http.GetStringAsync("api/state", cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        return new SessionState(
            Text(root, "model") ?? "?",
            Text(root, "approval") ?? "ask",
            Text(root, "mode") ?? "act",
            Number(root, "tokensSpent"),
            Number(root, "ceiling"));
    }

    /// <summary>Reads the event stream until the caller stops it.</summary>
    /// <param name="cancellationToken">Stops the read and the request under it.</param>
    /// <returns>One JSON frame per event, without the SSE <c>data:</c> envelope.</returns>
    public async IAsyncEnumerable<string> EventsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var response = await http
            .GetAsync("api/events", HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                yield break;
            }

            // ": connected" and ": ping" are the server's keep-alive comments, not frames.
            if (line.Length == 0 || line[0] == ':')
            {
                continue;
            }

            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                yield return line[6..];
            }
        }
    }


    /// <summary>Sends one prompt. 202 accepted, 409 while a turn is running, 400 on an empty prompt.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellationToken">Cancels the post.</param>
    /// <returns>The status code, so the window can say which refusal it was.</returns>
    public Task<int> SendTurnAsync(string prompt, CancellationToken cancellationToken) =>
        PostAsync("api/turn", JsonSerializer.Serialize(new { prompt }), cancellationToken);

    /// <summary>Answers a pending approval: <c>approve</c>, <c>tool</c>, <c>session</c> or <c>deny</c>.</summary>
    /// <param name="id">The approval the frame named.</param>
    /// <param name="decision">One of the four words the page sends.</param>
    /// <param name="cancellationToken">Cancels the post.</param>
    /// <returns>204 when it was still waiting, 409 when it was not.</returns>
    public Task<int> AnswerAsync(long id, string decision, CancellationToken cancellationToken) =>
        PostAsync("api/approval", JsonSerializer.Serialize(new { id, decision }), cancellationToken);

    /// <summary>Switches the approval mode or the plan/act mode.</summary>
    /// <param name="key">Either <c>approval</c> or <c>mode</c>.</param>
    /// <param name="value">The word to set it to.</param>
    /// <param name="cancellationToken">Cancels the post.</param>
    /// <returns>204 when it was applied.</returns>
    public Task<int> SettingsAsync(string key, string value, CancellationToken cancellationToken) =>
        PostAsync(
            "api/settings",
            key == "mode"
                ? JsonSerializer.Serialize(new { mode = value })
                : JsonSerializer.Serialize(new { approval = value }),
            cancellationToken);

    /// <summary>Reads the workspace's stored sessions, newest first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The sessions, or an empty list when the workspace has none yet.</returns>
    public async Task<IReadOnlyList<StoredSession>> SessionsAsync(CancellationToken cancellationToken)
    {
        var body = await http.GetStringAsync("api/sessions", cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(body);

        var sessions = new List<StoredSession>();
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return sessions;
        }

        foreach (var element in document.RootElement.EnumerateArray())
        {
            sessions.Add(new StoredSession(
                Text(element, "id") ?? "?",
                Text(element, "title") ?? "(no prompt)",
                Text(element, "model") ?? "?",
                (int)Number(element, "messages"),
                DateTimeOffset.TryParse(
                    Text(element, "updatedAtUtc"),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var updated)
                    ? updated
                    : DateTimeOffset.MinValue));
        }

        return sessions;
    }

    /// <summary>Reads one stored session, or <c>null</c> when the id is no longer in the archive.</summary>
    /// <param name="id">The session id from the list.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The transcript, or <c>null</c> on a 404.</returns>
    public async Task<StoredTranscript?> SessionAsync(string id, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"api/sessions/{Uri.EscapeDataString(id)}", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var messages = new List<StoredMessage>();
        if (root.TryGetProperty("messages", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var message in list.EnumerateArray())
            {
                messages.Add(new StoredMessage(
                    Text(message, "role") ?? "?",
                    Text(message, "text") ?? string.Empty,
                    Text(message, "tool"),
                    Text(message, "arguments"),
                    message.TryGetProperty("isError", out var error) && error.ValueKind == JsonValueKind.True));
            }
        }

        return new StoredTranscript(
            Text(root, "id") ?? id,
            Text(root, "title") ?? "(no prompt)",
            Text(root, "model") ?? "?",
            messages);
    }

    /// <inheritdoc />
    public void Dispose() => http.Dispose();

    private async Task<int> PostAsync(string path, string json, CancellationToken cancellationToken)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(path, content, cancellationToken).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
}

/// <summary>One message of a stored session, as the viewer draws it.</summary>
/// <param name="Role">user, assistant, tool or system.</param>
/// <param name="Text">The body.</param>
/// <param name="Tool">The tool a tool message answers, or the tools an assistant asked for.</param>
/// <param name="Arguments">The raw arguments of an assistant's tool calls.</param>
/// <param name="IsError">Whether a tool message reports a failure.</param>
internal sealed record StoredMessage(string Role, string Text, string? Tool, string? Arguments, bool IsError);

/// <summary>A stored session, opened read-only from the sidebar.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Title">Its title.</param>
/// <param name="Model">The model that served it.</param>
/// <param name="Messages">The transcript, system prompt first.</param>
internal sealed record StoredTranscript(string Id, string Title, string Model, IReadOnlyList<StoredMessage> Messages);

/// <summary>One stored session, as the sidebar's task list shows it.</summary>
/// <param name="Id">The session's file name without its extension.</param>
/// <param name="Title">The developer's first instruction.</param>
/// <param name="Model">The <c>provider:model</c> that served it.</param>
/// <param name="Messages">How many messages it holds.</param>
/// <param name="UpdatedAtUtc">When it was last written.</param>
internal sealed record StoredSession(
    string Id,
    string Title,
    string Model,
    int Messages,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>The second line of a task row: the model and when it last moved.</summary>
    /// <returns>The subtitle.</returns>
    public string Subtitle() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Model} · {UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} · {Messages} msg");
}

/// <summary>What the status bar says about the session.</summary>
/// <param name="Model">The model id, as the agent reports it.</param>
/// <param name="Approval">The approval mode: readonly, ask or allow.</param>
/// <param name="Mode">The plan/act mode.</param>
/// <param name="TokensSpent">Tokens spent so far.</param>
/// <param name="Ceiling">The ceiling those tokens are measured against, or zero when there is none.</param>
internal sealed record SessionState(string Model, string Approval, string Mode, long TokensSpent, long Ceiling)
{
    /// <summary>The one line the window's header shows.</summary>
    /// <returns>The model, the two modes and the spend.</returns>
    public string Describe() => Ceiling > 0
        ? $"{Model}   ·   {Mode}   ·   {Approval}   ·   {TokensSpent:N0} / {Ceiling:N0} tokens"
        : $"{Model}   ·   {Mode}   ·   {Approval}   ·   {TokensSpent:N0} tokens";
}
