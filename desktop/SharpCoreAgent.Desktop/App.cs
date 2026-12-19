using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The Avalonia application: a dark Fluent theme, one window, nothing in the global scope.
/// </summary>
internal sealed class App : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new AgentWindow(Startup.Workspace, Startup.Binary, Startup.Refusal);
        }

        base.OnFrameworkInitializationCompleted();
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
    /// <summary>The directory the agent runs in.</summary>
    public static string Workspace { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>The executable, or <c>null</c> to take <c>sharpcoreagent</c> from the PATH.</summary>
    public static string? Binary { get; set; }

    /// <summary>Why the launch was refused, or <c>null</c> when it was not.</summary>
    public static string? Refusal { get; set; }
}
