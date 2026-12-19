using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// The window: a status line, and the agent's own chat page in a WebView2.
/// </summary>
/// <remarks>
/// The page is the one <c>sharpcoreagent serve</c> already publishes, so this host adds no second chat: the
/// same composer, the same approvals, the same transcript, and the same session a terminal would drive.
/// </remarks>
internal sealed class AgentWindow : Window
{
    private readonly string workspace;
    private readonly string? binary;
    private readonly TextBlock status = new()
    {
        Margin = new Thickness(10, 6, 10, 6),
        FontSize = 12,
        TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
    };

    private readonly WebView2 view = new()
    {
        // WebView2 asks for a System.Drawing.Color even in its WPF control; the rest of the window is WPF's.
        DefaultBackgroundColor = System.Drawing.Color.FromArgb(24, 24, 24),
    };

    private AgentProcess? agent;

    /// <summary>Shows <paramref name="workspace"/> in a window, and starts the agent under it.</summary>
    /// <param name="workspace">The directory the agent runs in.</param>
    /// <param name="binary">The executable to run, or <c>null</c> for <c>sharpcoreagent</c> from the PATH.</param>
    /// <param name="refusal">Why the launch was refused, shown instead of starting anything, or <c>null</c>.</param>
    public AgentWindow(string workspace, string? binary, string? refusal = null)
    {
        this.workspace = workspace;
        this.binary = binary;

        var area = SystemParameters.WorkArea;
        Title = $"sharpcoreagent - {new DirectoryInfo(Directory.Exists(workspace) ? workspace : ".").Name}";
        Background = new SolidColorBrush(Color.FromRgb(24, 24, 24));
        Width = Math.Min(1280, area.Width * 0.95);
        Height = Math.Min(860, area.Height * 0.95);
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        status.Foreground = new SolidColorBrush(Color.FromRgb(160, 160, 160));
        status.Text = refusal ?? $"starting the agent in {workspace} ...";

        var panel = new DockPanel();
        DockPanel.SetDock(status, Dock.Top);
        panel.Children.Add(status);
        panel.Children.Add(view);
        Content = panel;

        if (refusal is null)
        {
            Loaded += async (_, _) => await StartAsync();
        }

        Closed += (_, _) => agent?.Dispose();
    }

    private async Task StartAsync()
    {
        var started = await AgentProcess.StartAsync(binary, workspace, CancellationToken.None);
        agent = started.Process;

        if (started.Url is null || started.Process is null)
        {
            status.Text = "the agent did not start";
            MessageBox.Show(
                this,
                started.Failure ?? "the agent did not start",
                "sharpcoreagent",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        status.Text = $"{workspace}   -   {started.Url}";

        try
        {
            await view.EnsureCoreWebView2Async();
            view.Source = new Uri(started.Url);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            status.Text = $"WebView2 could not start: {ex.Message}. Install the Edge WebView2 runtime.";
            return;
        }

        started.Process.Exited += (_, _) => Dispatcher.BeginInvoke(() => status.Text = "the agent stopped");
    }
}
