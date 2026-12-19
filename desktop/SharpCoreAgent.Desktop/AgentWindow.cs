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
    private readonly string baseTitle;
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
    private TrayIcon? tray;
    private string endpoint = string.Empty;
    private string mode = "act";
    private string approval = "ask";
    private TextBlock? assistant;
    private TextBlock? thinking;
    private long? pendingApproval;
    private Button modeButton = new();
    private Button approvalButton = new();

    /// <summary>Shows <paramref name="workspace"/> and starts the agent under it, unless the launch was refused.</summary>
    /// <param name="workspace">The directory the agent runs in.</param>
    /// <param name="binary">The executable, or <c>null</c> for <c>sharpcoreagent</c> from the PATH.</param>
    /// <param name="refusal">Why the launch was refused, shown instead of starting anything, or <c>null</c>.</param>
    public AgentWindow(string workspace, string? binary, string? refusal = null)
    {
        this.workspace = workspace;
        this.binary = binary;

        Title = $"sharpcoreagent - {FolderName(workspace)}";
        baseTitle = Title;
        Background = Page;
        Width = 1100;
        Height = 760;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Content = Build(refusal);

        Closing += (_, _) => Stop();
        Closed += (_, _) => Stop();

        Activated += (_, _) => Title = baseTitle;

        if (refusal is null)
        {
            Opened += async (_, _) => await StartAsync();
            StartWaitClock();
        }

        AddTrayIcon();
    }

    /// <summary>
    /// Puts an icon in the tray: the window can be brought back, the session can be ended, and the tooltip says
    /// what happened while nobody was looking.
    /// </summary>
    /// <remarks>
    /// The tray is not a second place the session lives in: closing the window still ends the child, exactly as
    /// phase A promised. A tray that kept the agent alive with no window is what phase C's multi-session host is
    /// for, and that needs the hub.
    /// </remarks>
    private void AddTrayIcon()
    {
        var show = new NativeMenuItem("Show window");
        show.Click += (_, _) => BringBack();

        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => Close();

        var menu = new NativeMenu();
        menu.Add(show);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(quit);

        try
        {
            // The avares authority is the assembly name, which is `sharpcoreagent-desktop` here and not the root
            // namespace; reading it from the assembly keeps the two in step if either is renamed.
            var icon = new Uri($"avares://{typeof(AgentWindow).Assembly.GetName().Name}/Assets/tray.png");

            tray = new TrayIcon
            {
                Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(icon)),
                ToolTipText = $"sharpcoreagent - {FolderName(workspace)}",
                Menu = menu,
                IsVisible = true,
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A desktop without a tray (a bare X session, a locked-down Windows, a missing asset) must still open
            // its window, and saying so beats a tray that silently is not there.
            tray = null;
            Notice($"no tray icon here: {ex.Message}", Dim);
            return;
        }

        tray.Clicked += (_, _) => BringBack();

        if (Application.Current is { } app)
        {
            TrayIcon.SetIcons(app, [tray]);
        }
    }

    private void BringBack()
    {
        WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    /// <summary>
    /// Says a turn finished when the window is not focused: the title, the taskbar and the tray tooltip.
    /// </summary>
    /// <param name="summary">The report line, which is what the tooltip shows.</param>
    private void NotifyFinished(string summary)
    {
        // "Nobody is looking" is two conditions, not one: a window can stay the active window of its thread while
        // it is minimised, which is exactly when a finished turn needs a word. Activation alone would have kept
        // quiet in the case this feature exists for.
        if (IsActive && WindowState == WindowState.Normal)
        {
            return;
        }

        Title = $"{baseTitle} · done";
        Attention.Request(this);

        if (tray is not null)
        {
            tray.ToolTipText = $"sharpcoreagent - {FolderName(workspace)} · {summary}";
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
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = workspace, Foreground = Ink, FontSize = 14 },
                    refusal is null
                        ? stateText
                        : new TextBlock { Text = refusal, Foreground = Warn, TextWrapping = TextWrapping.Wrap },
                    refusal is null ? ModeRow() : new StackPanel(),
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

    /// <summary>The two switches the header carries, which are the two settings <c>serve</c> exposes.</summary>
    /// <returns>The row, with both buttons disabled until the agent is up.</returns>
    private Control ModeRow()
    {
        modeButton = Toggle("act", "plan or act: switches what the next turn may do", () => _ = CycleAsync("mode"));
        approvalButton = Toggle("ask", "readonly, ask or allow: switches what a turn may do without asking", () => _ = CycleAsync("approval"));

        modeButton.IsEnabled = false;
        approvalButton.IsEnabled = false;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(modeButton);
        row.Children.Add(approvalButton);
        return row;
    }

    private Button Toggle(string label, string tip, Action click)
    {
        var button = new Button
        {
            Content = label,
            Foreground = Ink,
            Background = Page,
            BorderBrush = Rule,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 2),
            FontSize = 12,
        };

        Avalonia.Automation.AutomationProperties.SetHelpText(button, tip);
        button.Click += (_, _) => click();
        return button;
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
        modeButton.IsEnabled = true;
        approvalButton.IsEnabled = true;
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
            await Dispatcher.UIThread.InvokeAsync(() => ApplyState(state));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // The state line is a convenience; failing to read it must not hide the transcript.
        }
    }

    private void ApplyState(SessionState state)
    {
        mode = state.Mode;
        approval = state.Approval;
        stateText.Text = endpoint.Length == 0 ? state.Describe() : $"{endpoint}   ·   {state.Describe()}";
        modeButton.Content = mode;
        approvalButton.Content = approval;

        // The automation name follows the state, not the label the button was built with: a harness that reads
        // "act" while the header says "plan" is a harness that lies.
        Avalonia.Automation.AutomationProperties.SetName(modeButton, $"mode: {mode}");
        Avalonia.Automation.AutomationProperties.SetName(approvalButton, $"approval: {approval}");
    }

    /// <summary>Cycles one of the two settings, then re-reads the state so the header shows what the agent did.</summary>
    /// <param name="key">Either <c>mode</c> or <c>approval</c>.</param>
    private async Task CycleAsync(string key)
    {
        if (client is null)
        {
            return;
        }

        var next = key == "mode"
            ? mode == "act" ? "plan" : "act"
            : approval switch { "readonly" => "ask", "ask" => "allow", _ => "readonly" };

        try
        {
            if (await client.SettingsAsync(key, next, lifetime.Token) == 204)
            {
                await RefreshStateAsync();
                return;
            }

            Notice($"the agent refused the {key} change to '{next}'", Bad);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not reach the agent: " + ex.Message, Bad);
            }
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
        foreach (var row in TranscriptFrames.Read(frame))
        {
            switch (row.Kind)
            {
                case RowKind.TurnStarted:
                    assistant = null;
                    thinking = null;
                    Notice($"turn - {row.Text}", Dim);
                    break;

                case RowKind.Thinking:
                    thinking ??= Add(string.Empty, Dim, italic: true);
                    thinking.Text += row.Text;
                    ScrollToEnd();
                    break;

                case RowKind.Assistant:
                    assistant ??= Add(string.Empty, Ink);
                    assistant.Text += row.Text;
                    ScrollToEnd();
                    break;

                case RowKind.Tool:
                    Add(row.Text, Accent, Mono);
                    toolOutput[row.CallId ?? string.Empty] = Add(string.Empty, Dim, Mono);
                    break;

                case RowKind.ToolOutput:
                    if (toolOutput.TryGetValue(row.CallId ?? string.Empty, out var target))
                    {
                        target.Text += row.Text;
                        ScrollToEnd();
                    }

                    break;

                case RowKind.ToolSucceeded:
                    Add(row.Text, Good, Mono);
                    break;

                case RowKind.ToolFailed:
                    Add(row.Text, Bad, Mono);
                    break;

                case RowKind.Report:
                    Add(row.Text, Good);
                    noticeText.Text = string.Empty;
                    NotifyFinished(row.Text);
                    _ = RefreshStateAsync();
                    break;

                case RowKind.Notice:
                    Notice(row.Text, Dim);
                    break;

                case RowKind.Error:
                    Notice(row.Text, Bad);
                    break;

                case RowKind.Warning:
                    Notice(row.Text, Warn);
                    break;

                case RowKind.ApprovalRequested:
                    ShowApproval(row);
                    break;

                case RowKind.ApprovalResolved:
                    HideApproval(row.Text);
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

    private void ShowApproval(FrameRow row)
    {
        pendingApproval = row.ApprovalId;
        approvalText.Text = row.Text;
        approvalPreview.Text = row.Preview ?? string.Empty;
        approvalPreview.IsVisible = !string.IsNullOrEmpty(row.Preview);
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

        if (tray is not null)
        {
            if (Application.Current is { } app)
            {
                TrayIcon.SetIcons(app, []);
            }

            tray.Dispose();
            tray = null;
        }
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
}
