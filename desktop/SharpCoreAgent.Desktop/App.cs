using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The Avalonia application: a dark Fluent theme, one tray icon, and as many windows as there are workspaces open.
/// </summary>
internal sealed class App : Application
{
    private TrayIcon? tray;

    /// <inheritdoc />
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());

        // The dispatcher is the one place an exception can end the loop with nothing on the console: log it before
        // the window disappears, so the next silence has a cause in the file.
        Dispatcher.UIThread.UnhandledException += (_, e) => Program.Log("dispatcher", e.Exception);
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Last window rather than main window: closing one workspace must not end the others.
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            desktop.MainWindow = new AgentWindow(Startup.Workspace, Startup.Binary, Startup.Refusal);
            AddTray(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Opens one more window, on the next remembered workspace that is not open already.
    /// </summary>
    /// <remarks>
    /// There is deliberately no folder picker in this slice: a native dialog is a surface that cannot be driven
    /// from the window, and the remembered list covers the daily case — you switch between the two or three
    /// workspaces you actually use. A picker is the next honest addition, not a hole in this one.
    /// </remarks>
    public void NewWindow()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var open = desktop.Windows.OfType<AgentWindow>().Select(window => window.Workspace).ToHashSet(comparer);
        var next = WorkspaceStore.Recent(WorkspaceStore.DefaultPath).FirstOrDefault(candidate => !open.Contains(candidate))
            ?? Startup.Workspace;

        WorkspaceStore.Remember(WorkspaceStore.DefaultPath, next);
        new AgentWindow(next, Startup.Binary).Show();
    }

    /// <summary>Brings up the window a workspace already has, or opens one on it.</summary>
    /// <param name="workspace">The workspace the sidebar's session row names.</param>
    public void OpenOrActivate(string workspace)
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        var comparer = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var existing = desktop.Windows.OfType<AgentWindow>()
            .FirstOrDefault(window => string.Equals(window.Workspace, workspace, comparer));

        if (existing is not null)
        {
            existing.BringBack();
            return;
        }

        WorkspaceStore.Remember(WorkspaceStore.DefaultPath, workspace);
        new AgentWindow(workspace, Startup.Binary).Show();
    }

    /// <summary>Puts the last report in the tray's tooltip, from whichever window finished last.</summary>
    /// <param name="text">The tooltip.</param>
    public void SetTrayStatus(string text)
    {
        if (tray is not null)
        {
            tray.ToolTipText = text;
        }
    }

    private void AddTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var newWindow = new NativeMenuItem("New window");
        newWindow.Click += (_, _) => NewWindow();

        var show = new NativeMenuItem("Show window");
        show.Click += (_, _) =>
        {
            if (desktop.Windows.OfType<AgentWindow>().LastOrDefault() is { } window)
            {
                window.BringBack();
            }
        };

        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => desktop.Shutdown();

        var menu = new NativeMenu();
        menu.Add(newWindow);
        menu.Add(show);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(quit);

        try
        {
            // The avares authority is the assembly name, which is `sharpcoreagent-desktop` here and not the root
            // namespace; reading it from the assembly keeps the two in step if either is renamed.
            var icon = new Uri($"avares://{typeof(App).Assembly.GetName().Name}/Assets/tray.png");

            tray = new TrayIcon
            {
                Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(icon)),
                ToolTipText = "sharpcoreagent",
                Menu = menu,
                IsVisible = true,
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A desktop without a tray (a bare X session, a locked-down Windows, a missing asset) must still open
            // its window; the tray is a convenience, not a precondition.
            tray = null;
        }

        if (tray is not null)
        {
            tray.Clicked += (_, _) =>
            {
                if (desktop.Windows.OfType<AgentWindow>().LastOrDefault() is { } window)
                {
                    window.BringBack();
                }
            };

            TrayIcon.SetIcons(this, [tray]);
        }
    }
}

/// <summary>
/// What <see cref="Program"/> worked out from the command line before Avalonia built the window.
/// </summary>
/// <remarks>
/// Avalonia wants a parameterless <see cref="App"/>, so the three values travel here rather than through a
/// constructor. Each is set once, before the builder starts, and read once.
/// </remarks>
internal static class Startup
{
    /// <summary>The directory the first window runs in.</summary>
    public static string Workspace { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>The executable, or <c>null</c> to take <c>sharpcoreagent</c> from the PATH.</summary>
    public static string? Binary { get; set; }

    /// <summary>Why the launch was refused, or <c>null</c> when it was not.</summary>
    public static string? Refusal { get; set; }
}

