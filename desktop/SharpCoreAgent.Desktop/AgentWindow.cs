using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The window, laid out the way Cline's task view is: a sidebar with sessions and tasks, a header with the
/// session's numbers, the transcript, and the composer at the bottom.
/// </summary>
/// <remarks>
/// The transcript is drawn here rather than in a webview, which is what makes the host one binary on Windows,
/// macOS and Linux. Everything it shows arrives as server-sent events from the child process, so the window owns
/// no conversation of its own: it is a second view of the session a terminal would drive.
/// </remarks>
internal sealed class AgentWindow : Window
{
    private static readonly IBrush Page = new SolidColorBrush(Color.Parse("#1e1e1e"));
    private static readonly IBrush PanelBrush = new SolidColorBrush(Color.Parse("#252526"));
    private static readonly IBrush SidebarBrush = new SolidColorBrush(Color.Parse("#181818"));
    private static readonly IBrush Rule = new SolidColorBrush(Color.Parse("#2d2d2d"));
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#e5e5e5"));
    private static readonly IBrush Dim = new SolidColorBrush(Color.Parse("#9d9d9d"));
    private static readonly IBrush Faint = new SolidColorBrush(Color.Parse("#6b6b6b"));
    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#4f9cf9"));
    private static readonly IBrush Good = new SolidColorBrush(Color.Parse("#4ade80"));
    private static readonly IBrush Bad = new SolidColorBrush(Color.Parse("#f87171"));
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#fbbf24"));
    private static readonly IBrush ChipBackground = new SolidColorBrush(Color.Parse("#2a2a2a"));
    private static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

    private readonly string workspace;
    private readonly string? binary;
    private readonly string baseTitle;
    private readonly CancellationTokenSource lifetime = new();
    private readonly StackPanel transcript = new() { Spacing = 6 };
    private readonly ScrollViewer scroll = new();
    private readonly TextBlock noticeText = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBox composer = new();
    private readonly TextBlock approvalText = new() { Foreground = Warn, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock approvalPreview = new() { Foreground = Dim, FontFamily = Mono, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, TextBlock> toolOutput = new(StringComparer.Ordinal);
    private readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ChangeTotal changes = new();
    private IReadOnlyList<StoredSession> stored = [];
    private readonly StackPanel sessionList = new() { Spacing = 1 };
    private readonly StackPanel taskList = new() { Spacing = 1 };
    private readonly TextBlock tokenText = new() { Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock addedText = new() { Text = "+0", Foreground = Good, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock removedText = new() { Text = "-0", Foreground = Bad, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock filesText = new() { Text = "0 files", Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock modelText = new() { Text = "starting", Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock endpointText = new() { Text = string.Empty, Foreground = Faint, FontSize = 10, VerticalAlignment = VerticalAlignment.Center };

    private Border? approvalCard;
    private StackPanel? approvalActions;
    private ChatClient? client;
    private AgentProcess? agent;
    private string endpoint = string.Empty;
    private string mode = "act";
    private string approval = "ask";
    private string? shownId;
    private TextBlock? assistant;
    private TextBlock? thinking;
    private long? pendingApproval;
    private Button modeButton = new();
    private Button approvalButton = new();
    private Button planButton = new();
    private Button actButton = new();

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
        Width = 1180;
        Height = 780;
        MinWidth = 720;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Content = Build(refusal);

        Closing += (_, e) =>
        {
            // Nothing in this window closes it but the menu, so a close from anywhere else is worth a stack trace in
            // the log - with the reason Win32 gave, because "the window closed itself" is not a diagnosis and the
            // reason tells an OS shutdown apart from a close somebody asked for.
            Program.Log("window-closing", new Exception($"reason={e.CloseReason}"));
            Stop();
        };
        Closed += (_, _) => Stop();
        Activated += (_, _) => Title = baseTitle;

        if (refusal is null)
        {
            Opened += async (_, _) => await StartAsync();
            StartWaitClock();
        }
    }

    /// <summary>The directory this window is a session for.</summary>
    public string Workspace => workspace;

    /// <summary>Brings the window to the front, restoring it when it is minimised.</summary>
    public void BringBack()
    {
        WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private static string FolderName(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).Name : ".";

    /// <summary>Says a turn finished when the window is not focused: the title, the taskbar and the tray tooltip.</summary>
    /// <param name="summary">The report line, which is what the tooltip shows.</param>
    private void NotifyFinished(string summary)
    {
        // "Nobody is looking" is two conditions, not one: a window can stay the active window of its thread while it
        // is minimised, which is exactly when a finished turn needs a word.
        if (IsActive && WindowState == WindowState.Normal)
        {
            return;
        }

        Title = $"{baseTitle} · done";
        Attention.Request(this);
        (Application.Current as App)?.SetTrayStatus($"sharpcoreagent - {FolderName(workspace)} · {summary}");
    }

    /// <summary>Counts the seconds the child has been starting, because <c>serve</c> prints nothing until it is up.</summary>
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
            Notice($"preparing the workspace ... {seconds}s (the first start indexes it; keep this window open)", Dim);
        };
        wait.Start();
    }

    /// <summary>The shell: sidebar, header, transcript, composer.</summary>
    /// <param name="refusal">Why the launch was refused, when it was.</param>
    /// <returns>The window's content.</returns>
    private Control Build(string? refusal)
    {
        scroll.Content = transcript;
        scroll.Padding = new Thickness(20, 16, 20, 16);

        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Background = Page };
        main.Children.Add(Header(refusal));
        Grid.SetRow(scroll, 1);
        main.Children.Add(scroll);
        var footer = Footer();
        Grid.SetRow(footer, 2);
        main.Children.Add(footer);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("250,*") };
        root.Children.Add(Sidebar());
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        return root;
    }

    /// <summary>The header: the task title and path on the left, the session's numbers as chips on the right.</summary>
    /// <param name="refusal">Why the launch was refused, when it was.</param>
    /// <returns>The header.</returns>
    /// <summary>The top bar: back and forward on the left, the task's name in the middle, a menu on the right.</summary>
    /// <param name="refusal">Why the launch was refused, when it was.</param>
    /// <returns>The bar.</returns>
    /// <remarks>
    /// Cline's header carries no numbers: the arrows walk the task list, the title is the task, and the menu holds the
    /// actions. The counters and the plan/act switch sit above the composer, where they are read while typing.
    /// </remarks>
    private Control Header(string? refusal)
    {
        var title = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = FolderName(workspace), Foreground = Ink, FontSize = 14, FontWeight = FontWeight.SemiBold },
                refusal is null
                    ? new TextBlock { Text = workspace, Foreground = Faint, FontSize = 10 }
                    : new TextBlock { Text = refusal, Foreground = Warn, FontSize = 11, TextWrapping = TextWrapping.Wrap },
            },
        };

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ArrowButton("\u2190", "back: the previous task in the sidebar's list", () => _ = StepTaskAsync(-1)),
                ArrowButton("\u2192", "forward: the next task in the sidebar's list", () => _ = StepTaskAsync(1)),
            },
        };

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var menu = ArrowButton("\u22ef", "menu: the sidebar's actions, and another window", null);
        menu.Click += (_, _) => ShowMenu(menu);
        right.Children.Add(menu);

        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        bar.Children.Add(left);
        Grid.SetColumn(title, 1);
        title.Margin = new Thickness(10, 0, 10, 0);
        bar.Children.Add(title);
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);

        return new Border
        {
            Background = PanelBrush,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(10, 7, 10, 7),
            Child = bar,
        };
    }

    private Button ArrowButton(string glyph, string tip, Action? click)
    {
        var button = new Button
        {
            Content = glyph,
            Foreground = Dim,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(7, 2),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
        };

        ToolTip.SetTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);

        if (click is not null)
        {
            button.Click += (_, _) => click();
        }

        return button;
    }

    /// <summary>The header's menu: what the ellipsis opens.</summary>
    /// <param name="anchor">The button it drops from.</param>
    private void ShowMenu(Button anchor)
    {
        var flyout = new MenuFlyout();

        var another = new MenuItem { Header = "New window" };
        another.Click += (_, _) => (Application.Current as App)?.NewWindow();

        var refresh = new MenuItem { Header = "Reload tasks" };
        refresh.Click += (_, _) => _ = RefreshSessionsAsync();

        var close = new MenuItem { Header = "Close window" };
        close.Click += (_, _) => Close();

        flyout.Items.Add(another);
        flyout.Items.Add(refresh);
        flyout.Items.Add(new Separator());
        flyout.Items.Add(close);
        flyout.ShowAt(anchor);
    }

    /// <summary>Walks the stored task list, which is what the header's arrows do.</summary>
    /// <param name="delta">-1 for the previous task, 1 for the next.</param>
    private async Task StepTaskAsync(int delta)
    {
        if (stored.Count == 0)
        {
            await RefreshSessionsAsync();
        }

        if (stored.Count == 0)
        {
            Notice("no stored tasks in this workspace yet", Dim);
            return;
        }

        var index = stored.ToList().FindIndex(session => session.Id == shownId);
        var next = index < 0 ? 0 : Math.Clamp(index + delta, 0, stored.Count - 1);
        await OpenStoredAsync(stored[next].Id);
    }

    private Border Chip(Control content, string? tip = null)
    {
        var chip = new Border
        {
            Background = ChipBackground,
            BorderBrush = Rule,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };

        if (tip is not null)
        {
            ToolTip.SetTip(chip, tip);
        }

        return chip;
    }


    /// <summary>Plan and Act as one segmented control, which is what Cline puts beside the composer.</summary>
    /// <returns>The control; the active half is painted in the header's colour.</returns>
    private Control ModeSegmented()
    {
        planButton = SegmentButton("Plan", "plan");
        actButton = SegmentButton("Act", "act");

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        row.Children.Add(planButton);
        row.Children.Add(actButton);

        return new Border
        {
            Background = ChipBackground,
            BorderBrush = Rule,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
    }

    private Button SegmentButton(string label, string value)
    {
        var button = new Button
        {
            Content = label,
            FontSize = 11,
            Padding = new Thickness(9, 2),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Foreground = Dim,
        };

        AutomationProperties.SetName(button, value);
        ToolTip.SetTip(
            button,
            value == "plan"
                ? "plan: the next turn reads and proposes, and changes nothing"
                : "act: the next turn may change the workspace");
        button.Click += (_, _) => _ = SetModeAsync(value);
        return button;
    }

    /// <summary>Switches plan or act, then re-reads the state so the segment shows what the agent did.</summary>
    /// <param name="value">Either <c>plan</c> or <c>act</c>.</param>
    private async Task SetModeAsync(string value)
    {
        if (client is null || value == mode)
        {
            return;
        }

        try
        {
            if (await client.SettingsAsync("mode", value, lifetime.Token) == 204)
            {
                await RefreshStateAsync();
                return;
            }

            Notice($"the agent refused the mode change to '{value}'", Bad);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not reach the agent: " + ex.Message, Bad);
            }
        }
    }

    /// <summary>Read-only, ask or allow, as a chip that cycles.</summary>
    /// <returns>The chip's content.</returns>
    private Control ApprovalChip()
    {
        approvalButton = ChipButton("ask", "readonly, ask or allow: switches what a turn may do without asking", () => _ = CycleAsync("approval"));
        return approvalButton;
    }

    /// <summary>Another workspace in another window.</summary>
    /// <returns>The chip's content.</returns>
    private Control NewWindowChip()
    {
        var button = ChipButton("+", "another workspace: opens a second window on the next remembered one", () => (Application.Current as App)?.NewWindow());
        AutomationProperties.SetName(button, "new window");
        return button;
    }

    private Button ChipButton(string label, string tip, Action click)
    {
        var button = new Button
        {
            Content = label,
            Foreground = Ink,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            FontSize = 11,
            Cursor = new Cursor(StandardCursorType.Hand),
        };

        AutomationProperties.SetHelpText(button, tip);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The sidebar: the four blocks Cline shows, in the same order.</summary>
    /// <returns>The sidebar.</returns>
    private Control Sidebar()
    {
        RefreshSidebar();

        var header = new Border
        {
            Padding = new Thickness(14, 12, 14, 10),
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new TextBlock { Text = "sharpcoreagent", Foreground = Ink, FontSize = 13, FontWeight = FontWeight.SemiBold },
        };

        var blocks = new StackPanel
        {
            Spacing = 1,
            Children =
            {
                SidebarItem("+", "New Session", "opens another window on the next remembered workspace", () => (Application.Current as App)?.NewWindow()),
                SidebarItem("~", "Schedule", "cron schedules arrive with P6 (067-teams-schedules)", null),
                SidebarItem("#", "Customize", "rules and skills arrive with P3 (064-rules-skills)", null),
                SectionLabel("SESSIONS"),
                sessionList,
                SectionLabel("TASKS"),
                taskList,
            },
        };

        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(new ScrollViewer { Content = blocks, Padding = new Thickness(6, 8, 6, 8) });

        return new Border
        {
            Background = SidebarBrush,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = dock,
        };
    }

    /// <summary>A nav row, with the glyph Cline puts in the same place.</summary>
    /// <param name="glyph">The leading glyph.</param>
    /// <param name="label">What the row says.</param>
    /// <param name="tip">What it does, or why it does nothing yet.</param>
    /// <param name="click">The action, or <c>null</c> for a feature that is not in this build.</param>
    /// <returns>The row.</returns>
    private Control SidebarItem(string glyph, string label, string tip, Action? click)
    {
        var text = new TextBlock
        {
            Text = label,
            Foreground = click is null ? Faint : Ink,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var row = new Border
        {
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(6),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = glyph, Foreground = click is null ? Faint : Dim, FontSize = 13, Width = 14 },
                    text,
                },
            },
        };

        ToolTip.SetTip(row, tip);

        if (click is not null)
        {
            row.PointerEntered += (_, _) => row.Background = ChipBackground;
            row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
            row.Cursor = new Cursor(StandardCursorType.Hand);
            row.PointerPressed += (_, _) => click();
        }

        return row;
    }

    private static TextBlock SectionLabel(string text) =>
        new()
        {
            Text = text,
            Foreground = Faint,
            FontSize = 10,
            Margin = new Thickness(10, 12, 0, 4),
        };


    /// <summary>
    /// Fills the two lists the sidebar shows: the workspaces the host remembers, and the turns this window ran.
    /// </summary>
    /// <remarks>
    /// The sessions are the store the launch already reads, so clicking one opens that workspace in its own window
    /// — one row per workspace rather than one row per task, which is what this build actually keeps. The tasks are
    /// this window's reports: inventing a history the agent does not store would be worse than a short list.
    /// </remarks>
    private void RefreshSidebar()
    {
        sessionList.Children.Clear();

        foreach (var candidate in WorkspaceStore.Recent(WorkspaceStore.DefaultPath))
        {
            var current = string.Equals(candidate, workspace, StringComparison.OrdinalIgnoreCase);

            var row = new Border
            {
                Padding = new Thickness(10, 6, 10, 6),
                CornerRadius = new CornerRadius(6),
                Background = current ? ChipBackground : Brushes.Transparent,
                Child = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = FolderName(candidate), Foreground = current ? Ink : Dim, FontSize = 12 },
                        new TextBlock { Text = candidate, Foreground = Faint, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };

            if (!current)
            {
                row.Cursor = new Cursor(StandardCursorType.Hand);
                row.PointerEntered += (_, _) => row.Background = ChipBackground;
                row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
                row.PointerPressed += (_, _) => (Application.Current as App)?.OpenOrActivate(candidate);
            }

            sessionList.Children.Add(row);
        }

        if (sessionList.Children.Count == 0)
        {
            sessionList.Children.Add(new TextBlock
            {
                Text = "(nothing yet)",
                Foreground = Faint,
                FontSize = 11,
                Margin = new Thickness(10, 2, 0, 0),
            });
        }
    }

    /// <summary>Reads one stored session and puts it in the transcript area.</summary>
    /// <param name="id">The session id from the sidebar.</param>
    private async Task OpenStoredAsync(string id)
    {
        if (client is null)
        {
            return;
        }

        try
        {
            var stored = await client.SessionAsync(id, lifetime.Token);
            if (stored is null)
            {
                Notice($"that session is no longer in the archive: {id}", Bad);
                return;
            }

            ShowStored(stored, resumed: false);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not read that session: " + ex.Message, Bad);
            }
        }
    }

    /// <summary>
    /// Opens a stored session in the transcript area: read-only, or as the conversation this window now continues.
    /// </summary>
    /// <remarks>
    /// Viewing is not resuming, and the two are drawn differently on purpose. A viewed transcript says "read only" and
    /// says that what the composer sends goes to the live session, because that is true; a resumed one is the live
    /// session, so it says so and drops the warning. The Resume button exists because reading a task you cannot continue
    /// is half a feature, and the endpoint behind it is <c>POST /api/sessions/{id}/resume</c>.
    /// </remarks>
    /// <param name="stored">The transcript to draw.</param>
    /// <param name="resumed">Whether this session is now the live one.</param>
    private void ShowStored(StoredTranscript stored, bool resumed)
    {
        transcript.Children.Clear();
        assistant = null;
        thinking = null;
        shownId = resumed ? null : stored.Id;

        Add($"history: {stored.Title}", Faint);
        Add(
            resumed
                ? $"{stored.Model} · {stored.Id} · resumed - what you send now continues this session"
                : $"{stored.Model} · {stored.Id} · read only - the turn below this line is the live one",
            Faint);

        if (!resumed)
        {
            var resume = new Button
            {
                Content = "Resume this session",
                FontSize = 11,
                Padding = new Thickness(10, 3),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Background = Accent,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
            };

            AutomationProperties.SetName(resume, "resume: " + stored.Id);
            ToolTip.SetTip(resume, "continue this stored task in this window");
            resume.Click += (_, _) => _ = ResumeAsync(stored.Id);

            transcript.Children.Add(new Border
            {
                Margin = new Thickness(0, 2, 0, 6),
                Child = resume,
            });
        }

        foreach (var message in stored.Messages)
        {
            switch (message.Role)
            {
                case "user":
                    Add("> " + message.Text, Accent);
                    break;

                case "assistant":
                    if (message.Text.Length > 0)
                    {
                        Add(message.Text, Ink);
                    }

                    if (message.Tool is { Length: > 0 } tools)
                    {
                        Add($"* {tools} {message.Arguments}", Accent, Mono);
                    }

                    break;

                case "tool":
                    Add($"  {message.Tool ?? "tool"}{(message.IsError ? " (failed)" : string.Empty)}", message.IsError ? Bad : Dim, Mono);
                    Add(message.Text, message.IsError ? Bad : Dim, Mono);
                    break;

                default:
                    // The system prompt is the agent's operating rules, not the session.
                    break;
            }
        }

        Notice(
            resumed
                ? $"resumed {stored.Id}: what you send from here continues that session"
                : $"showing {stored.Id} read only; what you send from here goes to the live session",
            resumed ? Good : Dim);
        ScrollToEnd();
    }

    /// <summary>Asks the agent to continue a stored session, and says which of the three answers came back.</summary>
    /// <param name="id">The session id the viewer is showing.</param>
    /// <remarks>
    /// The agent is the one that decides: it may refuse because the model in the file needs a key this machine lacks, or
    /// because the snapshot belongs to another workspace. Those sentences travel back over loopback and are shown as
    /// given, because a window that paraphrased them would be guessing about keys it cannot see.
    /// </remarks>
    private async Task ResumeAsync(string id)
    {
        if (client is null)
        {
            return;
        }

        try
        {
            var answer = await client.ResumeAsync(id, lifetime.Token);

            if (answer.Transcript is { } resumed)
            {
                ShowStored(resumed, resumed: true);
                await RefreshStateAsync();
                return;
            }

            Notice(
                answer.Error ?? $"that session is no longer in the archive: {id}",
                answer.Error is null ? Bad : Warn);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (!lifetime.IsCancellationRequested)
            {
                Notice("could not resume that session: " + ex.Message, Bad);
            }
        }
    }

    /// <summary>Replaces the TASKS list with the sessions the workspace has stored.</summary>
    /// <remarks>
    /// The list is the archive rather than this window's memory, because the archive is what a task is: <c>serve</c>
    /// saves one file per session, and <c>GET /api/sessions</c> reads them through the same type that will back a
    /// <c>history</c> command. A window that listed only what it had seen would forget every task the moment it closed.
    /// </remarks>
    private async Task RefreshSessionsAsync()
    {
        if (client is null)
        {
            return;
        }

        try
        {
            var sessions = await client.SessionsAsync(lifetime.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                stored = sessions;
                FillTasks();
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // A sidebar list is a convenience; the transcript stays usable when the archive cannot be read.
        }
    }

    private void FillTasks()
    {
        taskList.Children.Clear();

        foreach (var session in stored.Take(12))
        {
            var content = new StackPanel
            {
                Spacing = 1,
                Children =
                {
                    new TextBlock
                    {
                        Text = session.Title,
                        Foreground = Dim,
                        FontSize = 11,
                        MaxWidth = 210,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    },
                    new TextBlock { Text = session.Subtitle(), Foreground = Faint, FontSize = 10 },
                },
            };

            // A Button, not a Border with a pointer handler: a task opens on Enter and a harness can invoke it.
            var row = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 5, 10, 5),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };

            ToolTip.SetTip(row, $"{session.Title}{Environment.NewLine}{session.Subtitle()}");
            AutomationProperties.SetName(row, $"task: {session.Title}");
            row.Click += (_, _) => _ = OpenStoredAsync(session.Id);
            taskList.Children.Add(row);
        }

        if (taskList.Children.Count == 0)
        {
            taskList.Children.Add(new TextBlock
            {
                Text = "(no tasks yet)",
                Foreground = Faint,
                FontSize = 11,
                Margin = new Thickness(10, 2, 0, 0),
            });
        }
    }

    /// <summary>The footer: the notice line and the composer card, with the session's numbers above it.</summary>
    /// <returns>The footer.</returns>
    private Control Footer()
    {

        composer.Watermark = "starting the agent ...";
        composer.AcceptsReturn = true;
        composer.IsEnabled = false;
        composer.TextWrapping = TextWrapping.Wrap;
        composer.MinHeight = 44;
        composer.MaxHeight = 180;
        composer.Background = Brushes.Transparent;
        composer.Foreground = Ink;
        composer.BorderThickness = new Thickness(0);
        composer.Padding = new Thickness(12, 10, 12, 10);
        composer.FontSize = 13;
        composer.KeyDown += OnComposerKey;

        var send = new Button
        {
            Content = "\u2191",
            Background = Accent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(11, 4),
            FontSize = 15,
            Margin = new Thickness(0, 0, 6, 6),
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        AutomationProperties.SetName(send, "Send");
        ToolTip.SetTip(send, "send (Enter); Shift+Enter is a new line");
        send.Click += (_, _) => _ = SendAsync();

        // The plus is where Cline's attach button is. Attachments arrive with P1's composer, so it says so instead of
        // opening something that does not exist.
        var attach = new Button
        {
            Content = "+",
            Background = Brushes.Transparent,
            Foreground = Dim,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(9, 4),
            FontSize = 15,
            Margin = new Thickness(4, 0, 0, 6),
            VerticalAlignment = VerticalAlignment.Bottom,
            IsEnabled = false,
        };
        AutomationProperties.SetName(attach, "attach");
        ToolTip.SetTip(attach, "attachments arrive with the composer round (P1)");

        var field = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        field.Children.Add(attach);
        Grid.SetColumn(composer, 1);
        field.Children.Add(composer);
        Grid.SetColumn(send, 2);
        field.Children.Add(send);

        var card = new Border
        {
            Background = PanelBrush,
            BorderBrush = Rule,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = field,
        };

        // The row Cline puts directly above the composer: what the session is, and how much of it is spent.
        var above = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(2, 0, 2, 0) };
        var leftGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { ModeSegmented(), Chip(ApprovalChip()), Chip(modelText) },
        };
        var rightGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { Chip(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { addedText, removedText } }), Chip(filesText), Chip(tokenText) },
        };
        above.Children.Add(leftGroup);
        Grid.SetColumn(rightGroup, 2);
        above.Children.Add(rightGroup);

        return new Border
        {
            Background = Page,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 8, 16, 10),
            Child = new StackPanel { Spacing = 6, Children = { noticeText, above, card } },
        };
    }

    private StackPanel DecisionRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };

        foreach (var choice in ApprovalChoices.All)
        {
            row.Children.Add(DecisionButton(choice.Label, choice.Word, ColourOf(choice.Word)));
        }

        return row;
    }

    /// <summary>The colour a refusal is painted in, and the one an approval is: the answer's weight, not the tool's.</summary>
    /// <param name="word">One of <see cref="ApprovalChoices"/>'s words.</param>
    /// <returns>The brush for that answer.</returns>
    private static IBrush ColourOf(string word) => word switch
    {
        "approve" => Good,
        "deny" => Bad,
        _ => Accent,
    };

    private Button DecisionButton(string label, string decision, IBrush colour)
    {
        var button = new Button
        {
            Content = label,
            Foreground = Brushes.White,
            Background = colour,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 5),
            FontSize = 12,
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
            Notice(started.Failure ?? "the agent did not start", Bad);
            return;
        }

        client = new ChatClient(started.Url);
        endpoint = started.Url;
        endpointText.Text = started.Url;
        await RefreshStateAsync();

        started.Process.Exited += (_, _) => Dispatcher.UIThread.Post(() => Notice("the agent stopped", Bad));
        _ = PumpAsync(lifetime.Token);

        composer.Watermark = "Ask a question or make a change";
        composer.IsEnabled = true;
        modeButton.IsEnabled = true;
        approvalButton.IsEnabled = true;
        RefreshSidebar();
        _ = RefreshSessionsAsync();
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
            // The header is a convenience; failing to read it must not hide the transcript.
        }
    }

    private void ApplyState(SessionState state)
    {
        mode = state.Mode;
        approval = state.Approval;

        tokenText.Text = state.Ceiling > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{state.TokensSpent:N0} / {state.Ceiling:N0} tokens")
            : string.Create(CultureInfo.InvariantCulture, $"{state.TokensSpent:N0} tokens");

        modeButton.Content = mode;
        approvalButton.Content = approval;
        modelText.Text = state.Model;

        // The active half is painted, the other is not: a segmented control whose halves look the same is a question.
        Paint(planButton, mode == "plan");
        Paint(actButton, mode == "act");

        // The automation name follows the state, not the label the button was built with: a harness that reads
        // "act" while the header says "plan" is a harness that lies.
        AutomationProperties.SetName(modeButton, $"mode: {mode}");
        AutomationProperties.SetName(approvalButton, $"approval: {approval}");
        AutomationProperties.SetName(tokenText, $"tokens: {tokenText.Text}");
    }

    private void Paint(Button segment, bool active)
    {
        segment.Background = active ? PanelBrush : Brushes.Transparent;
        segment.Foreground = active ? Ink : Dim;
        AutomationProperties.SetHelpText(segment, active ? $"{segment.Content}: the mode the next turn runs in" : $"{segment.Content}: switch to this mode");
    }

    /// <summary>Repaints the red and green numbers after an edit was counted.</summary>
    private void UpdateChanges()
    {
        addedText.Text = $"+{changes.Added}";
        removedText.Text = $"-{changes.Removed}";
        filesText.Text = changes.Files == 1 ? "1 file" : $"{changes.Files} files";
        AutomationProperties.SetName(addedText, $"added: {changes.Added}");
        AutomationProperties.SetName(removedText, $"removed: {changes.Removed}");
        AutomationProperties.SetName(filesText, filesText.Text!);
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
                    thinking ??= Add(string.Empty, Faint, italic: true);
                    thinking.Text += row.Text;
                    ScrollToEnd();
                    break;

                case RowKind.Assistant:
                    assistant ??= Add(string.Empty, Ink);
                    assistant.Text += row.Text;
                    ScrollToEnd();
                    break;

                case RowKind.Tool:
                    AddToolCard(row);
                    changes.Add(row.Change);
                    UpdateChanges();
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
                    Notice(string.Empty, Dim);
                    NotifyFinished(row.Text);
                    _ = RefreshStateAsync();
                    _ = RefreshSessionsAsync();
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


    /// <summary>
    /// Draws a tool call as Cline draws it: a bordered card with the call in its header and the output in its body.
    /// </summary>
    /// <param name="row">The <c>tool_started</c> row.</param>
    /// <remarks>
    /// A card rather than a run of coloured lines because a tool call has two kinds of text — what was asked and what
    /// came back — and a transcript where both are the same shade of grey is a transcript nobody can skim. The body is
    /// kept in <see cref="toolOutput"/> so the output deltas append to it in place.
    /// </remarks>
    private void AddToolCard(FrameRow row)
    {
        var body = new TextBlock
        {
            Text = string.Empty,
            Foreground = Dim,
            FontFamily = Mono,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
        };

        var bodyHost = new Border { Child = body, Margin = new Thickness(0, 0, 0, 0) };
        var chevron = new TextBlock { Text = "\u25be", Foreground = Dim, FontSize = 10, VerticalAlignment = VerticalAlignment.Center };

        var header = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    chevron,
                    new TextBlock
                    {
                        Text = row.Text,
                        Foreground = Accent,
                        FontFamily = Mono,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };

        AutomationProperties.SetName(header, "tool: " + row.Text);
        ToolTip.SetTip(header, "collapse or expand this call's output");
        header.Click += (_, _) =>
        {
            bodyHost.IsVisible = !bodyHost.IsVisible;
            chevron.Text = bodyHost.IsVisible ? "\u25be" : "\u25b8";
        };

        var card = new Border
        {
            Background = PanelBrush,
            BorderBrush = Rule,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 4, 0, 2),
            Child = new StackPanel { Spacing = 5, Children = { header, bodyHost } },
        };

        transcript.Children.Add(card);
        toolOutput[row.CallId ?? string.Empty] = body;
        ScrollToEnd();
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
                    Notice("working ...", Dim);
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


    /// <summary>
    /// Puts the approval question in the transcript as a card, where Cline puts it.
    /// </summary>
    /// <param name="row">The <c>approval_requested</c> row.</param>
    /// <remarks>
    /// A card in the flow rather than a banner pinned above the composer: the question belongs to the turn that asked
    /// it, and a banner that appears somewhere else while the transcript scrolls is a question you can miss. The card
    /// is held in <see cref="approvalCard"/> so the answer can replace its buttons with the word that was chosen,
    /// exactly as the panel does.
    /// </remarks>
    private void ShowApproval(FrameRow row)
    {
        pendingApproval = row.ApprovalId;
        approvalText.Text = row.Text;
        approvalPreview.Text = row.Preview ?? string.Empty;
        approvalPreview.IsVisible = !string.IsNullOrEmpty(row.Preview);

        var actions = DecisionRow();
        approvalActions = actions;

        approvalCard = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#2a2416")),
            BorderBrush = Warn,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 6, 0, 2),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { approvalText, approvalPreview, actions },
            },
        };

        AutomationProperties.SetName(approvalCard, "approval requested");
        transcript.Children.Add(approvalCard);
        ScrollToEnd();
    }

    private void HideApproval(string decision)
    {
        pendingApproval = null;

        // The question is answered: keep its words, hide the buttons and append the choice. Rebuilding the card with
        // the same TextBlocks would throw — a control has one parent — and the first version of this did exactly that.
        if (approvalCard?.Child is StackPanel stack)
        {
            if (approvalActions is not null)
            {
                approvalActions.IsVisible = false;
            }

            stack.Children.Add(new TextBlock
            {
                Text = "decision: " + decision,
                Foreground = Warn,
                FontSize = 11,
            });

            approvalCard = null;
            approvalActions = null;
        }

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
            FontSize = 13,
        };

        if (family is not null)
        {
            block.FontFamily = family;
            block.FontSize = 12;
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
