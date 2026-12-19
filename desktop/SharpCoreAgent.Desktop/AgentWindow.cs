using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The window: a header, the transcript, an approval banner, and a composer.
/// </summary>
/// <remarks>
/// The transcript is drawn here rather than in a webview, which is what makes the host one binary on Windows,
/// macOS and Linux. Everything it shows arrives as server-sent events from the child process, so the window owns
/// no conversation of its own: it is a second view of the session a terminal would drive, and the terminal keeps
/// working while it is open.
/// </remarks>
internal sealed class AgentWindow : Window
{
    private static readonly IBrush Page = new SolidColorBrush(Color.Parse("#15171b"));
    private static readonly IBrush Panel = new SolidColorBrush(Color.Parse("#1d2026"));
    private static readonly IBrush Rule = new SolidColorBrush(Color.Parse("#2c3038"));
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#e4e6ea"));
    private static readonly IBrush Dim = new SolidColorBrush(Color.Parse("#9198a1"));
    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#68a8ff"));
    private static readonly IBrush Good = new SolidColorBrush(Color.Parse("#3fb950"));
    private static readonly IBrush Bad = new SolidColorBrush(Color.Parse("#f85149"));
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#d29922"));
    private static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

    private readonly string workspace;
    private readonly string? binary;
    private readonly CancellationTokenSource lifetime = new();
    private readonly StackPanel transcript = new() { Spacing = 4 };
    private readonly ScrollViewer scroll = new();
    private readonly TextBlock stateText = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock noticeText = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox composer = new();
    private Border approvalPanel = new();
    private readonly TextBlock approvalText = new() { Foreground = Warn, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock approvalPreview = new() { Foreground = Dim, FontFamily = Mono, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, TextBlock> toolOutput = new(StringComparer.Ordinal);
    private readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromSeconds(1) };

    private ChatClient? client;
    private AgentProcess? agent;
    private string endpoint = string.Empty;
    private TextBlock? assistant;
    private TextBlock? thinking;
    private long? pendingApproval;

    /// <summary>Shows <paramref name="workspace"/> and starts the agent under it, unless the launch was refused.</summary>
    /// <param name="workspace">The directory the agent runs in.</param>
    /// <param name="binary">The executable, or <c>null</c> for <c>sharpcoreagent</c> from the PATH.</param>
    /// <param name="refusal">Why the launch was refused, shown instead of starting anything, or <c>null</c>.</param>
    public AgentWindow(string workspace, string? binary, string? refusal = null)
    {
        this.workspace = workspace;
        this.binary = binary;

        Title = $"sharpcoreagent - {FolderName(workspace)}";
        Background = Page;
        Width = 1100;
        Height = 760;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Content = Build(refusal);

        Closing += (_, _) => Stop();
        Closed += (_, _) => Stop();

        if (refusal is null)
        {
            Opened += async (_, _) => await StartAsync();
            StartWaitClock();
        }
    }

    private static string FolderName(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).Name : ".";

    /// <summary>
    /// Counts the seconds the child has been starting.
    /// </summary>
    /// <remarks>
    /// <c>serve</c> prints nothing until its session is ready — on a workspace whose index is stale that is a
    /// refresh, and in this repository it can be a minute — so a window that said nothing would look dead. The
    /// clock is stopped the moment the page is up.
    /// </remarks>
    private void StartWaitClock()
    {
        var started = DateTimeOffset.UtcNow;
        wait.Tick += (_, _) =>
        {
            if (client is not null)
            {
                wait.Stop();
                return;
            }

            var seconds = (int)(DateTimeOffset.UtcNow - started).TotalSeconds;
            noticeText.Text = $"preparing the workspace ... {seconds}s (the first start indexes it; keep this window open)";
        };
        wait.Start();
    }

    private Control Build(string? refusal)
    {
        var header = new Border
        {
            Background = Panel,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 8),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = workspace, Foreground = Ink, FontSize = 14 },
                    refusal is null
                        ? stateText
                        : new TextBlock { Text = refusal, Foreground = Warn, TextWrapping = TextWrapping.Wrap },
                },
            },
        };

        scroll.Content = transcript;
        scroll.Padding = new Thickness(14, 10, 14, 10);

        approvalPanel = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#2a2416")),
            BorderBrush = Warn,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { approvalText, approvalPreview, DecisionRow() },
            },
        };

        composer.Watermark = "starting the agent ...";
        composer.AcceptsReturn = true;
        composer.IsEnabled = false;
        composer.TextWrapping = TextWrapping.Wrap;
        composer.MinHeight = 64;
        composer.MaxHeight = 180;
        composer.Background = Panel;
        composer.Foreground = Ink;
        composer.BorderBrush = Rule;
        composer.BorderThickness = new Thickness(1);
        composer.CornerRadius = new CornerRadius(6);
        composer.Padding = new Thickness(10);
        composer.KeyDown += OnComposerKey;

        var send = new Button
        {
            Content = "Send",
            Background = new SolidColorBrush(Color.Parse("#238636")),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(18, 10),
            Margin = new Thickness(8, 0, 0, 0),
        };
        send.Click += (_, _) => _ = SendAsync();

        var field = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        field.Children.Add(composer);
        Grid.SetColumn(send, 1);
        field.Children.Add(send);

        var footer = new Border
        {
            Background = Panel,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 10),
            Child = new StackPanel { Spacing = 6, Children = { noticeText, approvalPanel, field } },
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        root.Children.Add(header);
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        return root;
    }

    private Control DecisionRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(DecisionButton("Run once", "approve", Good));
        row.Children.Add(DecisionButton("This tool", "tool", Accent));
        row.Children.Add(DecisionButton("All tools", "session", Accent));
        row.Children.Add(DecisionButton("Deny", "deny", Bad));
        return row;
    }

    private Button DecisionButton(string label, string decision, IBrush colour)
    {
        var button = new Button
        {
            Content = label,
            Foreground = Brushes.White,
            Background = colour,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12, 6),
        };
        button.Click += (_, _) => _ = AnswerAsync(decision);
        return button;
    }


    private async Task StartAsync()
    {
        var started = await AgentProcess.StartAsync(
            binary,
            workspace,
            lifetime.Token,
            line => Dispatcher.UIThread.Post(() => Notice(line, Dim)));
        agent = started.Process;

        if (started.Url is null || started.Process is null)
        {
            stateText.Text = started.Failure ?? "the agent did not start";
            stateText.Foreground = Bad;
            return;
        }

        client = new ChatClient(started.Url);
        endpoint = started.Url;
        await RefreshStateAsync();

        started.Process.Exited += (_, _) => Dispatcher.UIThread.Post(() => Notice("the agent stopped", Bad));
        _ = PumpAsync(lifetime.Token);

        composer.Watermark = "Ask sharpcoreagent to change the code. Enter sends, Shift+Enter is a new line.";
        composer.IsEnabled = true;
        composer.Focus();
    }

    private async Task RefreshStateAsync()
    {
        if (client is null)
        {
            return;
        }

        try
        {
            var state = await client.StateAsync(lifetime.Token);
            await Dispatcher.UIThread.InvokeAsync(
                () => stateText.Text = endpoint.Length == 0 ? state.Describe() : $"{endpoint}   ·   {state.Describe()}");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // The state line is a convenience; failing to read it must not hide the transcript.
        }
    }

    private async Task PumpAsync(CancellationToken cancellationToken)
    {
        if (client is null)
        {
            return;
        }

        try
        {
            await foreach (var frame in client.EventsAsync(cancellationToken))
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    try
                    {
                        Apply(frame);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        // One frame the window cannot draw must not end the stream: the next turn would be silent.
                        Add($"could not render an event ({ex.Message}): {frame}", Bad);
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // The window closed.
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            await Dispatcher.UIThread.InvokeAsync(() => Notice("the event stream stopped: " + ex.Message, Bad));
        }
    }

    private void Apply(string frame)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(frame);
        }
        catch (JsonException)
        {
            Add(frame, Dim);
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            switch (String(root, "type") ?? "?")
            {
                case "turn_started":
                    assistant = null;
                    thinking = null;
                    Notice($"turn - {String(root, "model") ?? "?"}", Dim);
                    break;

                case "thinking_delta":
                    thinking ??= Add(string.Empty, Dim, italic: true);
                    thinking.Text += String(root, "text");
                    ScrollToEnd();
                    break;

                case "text_delta":
                    assistant ??= Add(string.Empty, Ink);
                    assistant.Text += String(root, "text");
                    ScrollToEnd();
                    break;

                case "tool_started":
                    Add($"* {String(root, "tool")} {Arguments(root)}", Accent, Mono);
                    toolOutput[String(root, "callId") ?? string.Empty] = Add(string.Empty, Dim, Mono);
                    break;

                case "tool_output":
                    if (toolOutput.TryGetValue(String(root, "callId") ?? string.Empty, out var target))
                    {
                        target.Text += String(root, "text");
                        ScrollToEnd();
                    }

                    break;

                case "tool_finished":
                    Add($"  {(IsTrue(root, "ok") ? "ok" : "failed")} - {String(root, "summary")}", IsTrue(root, "ok") ? Good : Bad, Mono);
                    break;

                case "notice":
                    Notice(String(root, "message") ?? string.Empty, Dim);
                    break;

                case "error":
                    Notice(String(root, "message") ?? "error", Bad);
                    break;

                case "report":
                    Add(Report(root), Good);
                    noticeText.Text = string.Empty;
                    _ = RefreshStateAsync();
                    break;

                case "approval_requested":
                    ShowApproval(root);
                    break;

                case "approval_resolved":
                    HideApproval(String(root, "decision") ?? "answered");
                    break;

                case "fallback":
                    Notice($"fallback: {String(root, "from")} -> {String(root, "to")} ({String(root, "reason")})", Warn);
                    break;

                case "context_compacted":
                    Notice($"context compacted: {Number(root, "dropped")} dropped, {Number(root, "kept")} kept", Dim);
                    break;

                default:
                    Add(frame, Dim);
                    break;
            }
        }
    }


    private async Task SendAsync()
    {
        if (client is null)
        {
            Notice("the agent is not running", Bad);
            return;
        }

        var prompt = composer.Text?.Trim() ?? string.Empty;
        if (prompt.Length == 0)
        {
            return;
        }

        composer.Text = string.Empty;
        Add("> " + prompt, Accent);

        try
        {
            switch (await client.SendTurnAsync(prompt, lifetime.Token))
            {
                case 202:
                    noticeText.Text = "working ...";
                    break;
                case 409:
                    Notice("a turn is already running - wait for it, or press Ctrl+C where the agent was started", Dim);
                    break;
                case 400:
                    Notice("the prompt was refused: it was empty", Dim);
                    break;
                default:
                    Notice("the prompt was refused", Bad);
                    break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not reach the agent: " + ex.Message, Bad);
            }
        }
    }

    private async Task AnswerAsync(string decision)
    {
        if (client is null || pendingApproval is not { } id)
        {
            return;
        }

        try
        {
            if (await client.AnswerAsync(id, decision, lifetime.Token) == 409)
            {
                HideApproval("that question is no longer waiting");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not answer: " + ex.Message, Bad);
            }
        }
    }

    private void OnComposerKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }

        e.Handled = true;
        _ = SendAsync();
    }

    private void ShowApproval(JsonElement root)
    {
        pendingApproval = root.TryGetProperty("id", out var id) && id.TryGetInt64(out var value) ? value : 0;
        approvalText.Text = $"allow {String(root, "tool")}?   {String(root, "summary")}";

        var preview = String(root, "preview");
        approvalPreview.Text = preview ?? string.Empty;
        approvalPreview.IsVisible = !string.IsNullOrEmpty(preview);
        approvalPanel.IsVisible = true;
        ScrollToEnd();
    }

    private void HideApproval(string decision)
    {
        pendingApproval = null;
        approvalPanel.IsVisible = false;
        Notice("approval: " + decision, Dim);
    }

    private void Stop()
    {
        if (lifetime.IsCancellationRequested)
        {
            return;
        }

        lifetime.Cancel();
        client?.Dispose();
        agent?.Dispose();
    }

    private void ScrollToEnd() =>
        Dispatcher.UIThread.Post(
            () => scroll.Offset = new Vector(scroll.Offset.X, scroll.Extent.Height),
            DispatcherPriority.Background);

    private TextBlock Add(string text, IBrush brush, FontFamily? family = null, bool italic = false)
    {
        var block = new TextBlock
        {
            Text = text,
            Foreground = brush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0),
        };

        if (family is not null)
        {
            block.FontFamily = family;
        }

        if (italic)
        {
            block.FontStyle = FontStyle.Italic;
        }

        transcript.Children.Add(block);
        ScrollToEnd();
        return block;
    }

    private void Notice(string text, IBrush brush)
    {
        noticeText.Text = text;
        noticeText.Foreground = brush;
    }

    private static string? String(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Number(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return 0;
        }

        // JsonElement.TryGetInt64 throws on anything that is not a number - a `report` frame sends `files` and
        // `commands` as arrays - so the kind is checked before the conversion, not after it.
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var number) ? number : 0,
            JsonValueKind.Array => value.GetArrayLength(),
            JsonValueKind.String => long.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0,
        };
    }

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string Arguments(JsonElement root) =>
        root.TryGetProperty("arguments", out var value)
            ? (value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText())
            : string.Empty;

    private static string Report(JsonElement root) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"done: {String(root, "outcome") ?? "?"} - {Number(root, "iterations")} iteration(s), {Number(root, "inputTokens"):N0} in / {Number(root, "outputTokens"):N0} out, {Number(root, "files")} file(s), {Number(root, "commands")} command(s)");
}
