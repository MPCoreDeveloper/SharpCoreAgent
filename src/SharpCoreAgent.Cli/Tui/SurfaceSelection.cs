namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// Which rendering a session gets.
/// </summary>
public enum ChatSurface
{
    /// <summary>The console observer: one stream of lines, as the CLI has always printed.</summary>
    Console,

    /// <summary>One linear line per event, for a pipe, a screen reader or a log.</summary>
    Plain,

    /// <summary>NDJSON, for a script.</summary>
    Json,

    /// <summary>The full-screen session.</summary>
    Tui,
}

/// <summary>
/// Chooses the surface from the flags and the environment.
/// </summary>
/// <remarks>
/// <para>
/// The order is the whole rule: an explicit choice wins over an implicit one, and a stream that cannot carry a
/// screen outranks both. <c>--json</c> and <c>--plain</c> exist for scripts, so redirecting the output of a
/// session that asked for the TUI must not paint escape sequences into a file; <c>TERM=dumb</c> is a terminal
/// saying it cannot do this, and a host that ignores it writes garbage with confidence.
/// </para>
/// <para>
/// The TUI is opt-in while the port is in progress. The end state in the plan is the opposite — a terminal gets
/// the screen and the flags decide when it does not — so this function is the one place that changes when the
/// console renderer stops being the default, and every caller already goes through it.
/// </para>
/// </remarks>
internal static class SurfaceSelection
{
    /// <summary>
    /// Chooses the surface.
    /// </summary>
    /// <param name="options">The parsed command line.</param>
    /// <param name="isInputRedirected">Whether stdin is not a terminal.</param>
    /// <param name="isOutputRedirected">Whether stdout is not a terminal.</param>
    /// <param name="term">The <c>TERM</c> value, if the environment set one.</param>
    /// <returns>The surface to run.</returns>
    public static ChatSurface Choose(
        CliOptions options,
        bool isInputRedirected,
        bool isOutputRedirected,
        string? term)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Json)
        {
            return ChatSurface.Json;
        }

        if (options.Plain)
        {
            return ChatSurface.Plain;
        }

        if (options.NoTui || !options.Tui)
        {
            return ChatSurface.Console;
        }

        // Asking for the screen is not enough: it needs a terminal on both ends and one that can draw.
        var dumb = string.Equals(term, "dumb", StringComparison.OrdinalIgnoreCase);
        return isInputRedirected || isOutputRedirected || dumb
            ? ChatSurface.Console
            : ChatSurface.Tui;
    }
}
