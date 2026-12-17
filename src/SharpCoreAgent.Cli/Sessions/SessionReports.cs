using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The console loop's read-only reports, moved out of <c>ChatCommand</c> body and all.
/// </summary>
/// <remarks>
/// These are moves, not rewrites: the writers, the wording and the colour calls are unchanged, so the console
/// prints exactly what it printed before. What changes is where the code lives — one class per kind of report
/// instead of one 4 000-line loop — which is what makes the loop itself extractable.
/// </remarks>
internal static class SessionReports
{

    /// <summary>
    /// Prints <c>/roles</c>: the model each role runs on.
    /// </summary>
    /// <param name="cli">The command line, which holds the roles.</param>
    /// <param name="session">The conversation, for the model a role without one falls back to.</param>
    /// <param name="theme">The palette the labels are rendered with.</param>
    /// <param name="output">Where the lines go; the caller owns it, so this class never touches a console.</param>
    /// <remarks>
    /// A role nobody named is reported with the model the conversation is on and the word "session", because
    /// "not set" and "set to the same model" would otherwise look identical on screen and be very different
    /// after the next <c>/model</c>.
    /// </remarks>
    internal static void PrintRoles(CliOptions cli, AgentSession session, AnsiTheme theme, TextWriter output)
    {
        foreach (var role in AgentRoles.All)
        {
            var value = AgentRoles.For(cli, role) is { } model
                ? theme.Strong(model.QualifiedName)
                : string.Concat(theme.Dim(session.ActiveModel.QualifiedName), theme.Dim(" (session model)"));

            output.WriteLine($"{theme.Dim(AgentRoles.Label(role).PadRight(7))} {value}");
        }
    }
}
