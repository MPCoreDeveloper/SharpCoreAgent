using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Infrastructure.Mcp;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The session banner and the small strings the console session draws: the box that says what this session is
/// and the one-line workspace marker a run prints.
/// </summary>
/// <remarks>
/// This is the last rendering the console surface owned, and it left <c>ChatCommand</c> for the same reason the
/// reports did: a box is text, and text built from a session and a command line can be asserted without a
/// terminal. The writer is a parameter, so nothing here touches a console.
/// </remarks>
internal static class ConsoleBanner
{
    /// <summary>The column every banner label is padded to, so each value starts in the same place.</summary>
    private const int LabelWidth = 9;

    /// <summary>
    /// How much of an attachment path the banner shows before it keeps only the tail.
    /// </summary>
    /// <remarks>
    /// Chosen so <c>+N read-only · </c> plus the path still fits the widest box (74 columns minus the label
    /// column), which is what keeps the count visible for any checkout depth.
    /// </remarks>
    private const int BannerPathLength = 46;

    /// <summary>
    /// Says what this session is, before the first prompt.
    /// </summary>
    /// <param name="session">The conversation, for the model and the workspace.</param>
    /// <param name="cli">The command line, for the approval and agent modes.</param>
    /// <param name="path">The transcript path, already absolute.</param>
    /// <param name="theme">The palette the chrome is rendered with.</param>
    /// <param name="mcp">The MCP host, when the developer started servers with <c>--mcp</c>.</param>
    /// <param name="error">Where the box goes.</param>
    /// <param name="cancellationToken">Cancelled when the developer leaves.</param>
    /// <returns>The pending writes.</returns>
    /// <remarks>
    /// Only a session the developer did not ask for by name gets this: someone who typed <c>chat</c> has
    /// already decided what they wanted, while someone who typed the product name is looking at an
    /// answer they did not request and needs to know what it is, what it costs and how to leave.
    /// </remarks>
    internal static async Task WriteBannerAsync(
        AgentSession session,
        CliOptions cli,
        string path,
        AnsiTheme theme,
        McpToolHost? mcp,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var rows = new List<(string Label, string Value)>
        {
            (string.Empty, HelpText.VersionLine),
            ("workspace", session.Workspace.Root),
            ("model", session.ActiveModel.QualifiedName),
            ("approval", string.Create(
                CultureInfo.InvariantCulture,
                $"{ConsoleCommands.Name(cli.Approval)} · mode {ConsoleCommands.Name(cli.Mode)} · budget {SessionReports.BudgetText(session.MaxTotalTokens)}")),
        };

        // A row only when something is attached, so a session without attachments prints the same banner it
        // always did. The count and the first root answer "may I read somewhere else, and where?" without
        // spending a line per attachment; /roots and list_roots name them all.
        if (session.Workspace.HasAttachments)
        {
            // The path is shortened here rather than by the row renderer, which drops the head of a long value:
            // the head of this one is the count, and a count nobody can read is not the answer FR-011 asks for.
            rows.Insert(2, ("roots", string.Create(
                CultureInfo.InvariantCulture,
                $"+{session.Workspace.Attachments.Count} read-only · {Shorten(session.Workspace.Attachments[0].Root)}")));
        }

        // The network is a fact about this session, so it gets a row only when it is on. The count answers the
        // follow-up question "and what may it reach?" — public hosts, or the ones named on the command line.
        if (cli.Web)
        {
            rows.Add(("web", cli.WebAllowedHosts.Count == 0
                ? "on · public hosts only"
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"on · +{cli.WebAllowedHosts.Count} named host(s)")));
        }

        // A server row only when servers were started, and it answers the two questions a prefixed tool raises:
        // how many programs are answering, and how much of the tool list came from them.
        if (mcp is not null)
        {
            rows.Add(("mcp", string.Create(
                CultureInfo.InvariantCulture,
                $"{mcp.Servers.Count} server(s) · {mcp.Tools.Count} tool(s)")));
        }

        // A role row only when a role was named: three rows repeating the model already on screen would be
        // noise on the one screen whose job is to say what this session is.
        var named = AgentRoles.All.Where(role => AgentRoles.Text(cli, role) is not null).ToArray();
        if (named.Length > 0)
        {
            rows.Add(("roles", string.Join(
                " · ",
                named.Select(role => $"{AgentRoles.Label(role)} {RoleModel(cli, role)}"))));
        }

        if (cli.SaveSession)
        {
            rows.Add(("session", path));
        }

        // A box that names what this session is, the way a coding CLI greets a developer: the four facts that decide
        // what a turn may do, then one dim line with the ways out. Width is capped so a deep checkout path does not
        // push the borders off the screen, and the border is the only painted part, so the padding stays aligned.
        var width = Math.Clamp(rows.Max(row => Render(row.Label, row.Value, int.MaxValue).Length), 40, 74);
        await ConsoleLoop.WriteErrorLineAsync(error, theme.Accent("╭" + new string('─', width + 2) + "╮"), cancellationToken).ConfigureAwait(false);
        foreach (var (label, value) in rows)
        {
            await ConsoleLoop.WriteErrorLineAsync(
                error,
                $"{theme.Accent("│")} {Render(label, value, width).PadRight(width)} {theme.Accent("│")}",
                cancellationToken).ConfigureAwait(false);
        }

        await ConsoleLoop.WriteErrorLineAsync(error, theme.Accent("╰" + new string('─', width + 2) + "╯"), cancellationToken).ConfigureAwait(false);
        await ConsoleLoop.WriteErrorLineAsync(
            error,
            theme.Dim("/help commands · /budget raise the session budget · Ctrl+C cancels a turn · /exit leaves"),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Shortens a path from its head so the value of a banner row keeps a readable length.
    /// </summary>
    /// <param name="path">The path to shorten.</param>
    /// <returns>The path, or its tail behind an ellipsis when it is longer than <see cref="BannerPathLength"/>.</returns>
    /// <remarks>
    /// The end of a path is the part that tells two checkouts apart, which is why the head goes. The budget is
    /// small enough that the count in front of the path always survives the row renderer's own shortening.
    /// </remarks>
    private static string Shorten(string path) =>
        path.Length <= BannerPathLength ? path : "…" + path[^(BannerPathLength - 1)..];

    /// <summary>
    /// Lays one banner row out: the label, then the value, shortened from its head when it will not fit.
    /// </summary>
    /// <param name="label">The name of the fact, or empty for a row that has none.</param>
    /// <param name="value">The fact itself.</param>
    /// <param name="width">The interior width of the box.</param>
    /// <returns>The row, never longer than <paramref name="width"/>.</returns>
    /// <remarks>
    /// The label is what makes the row readable, so it is never cut; the value loses its head because the end of a
    /// path is the part that tells two checkouts apart, and the end of the approval row is the budget.
    /// </remarks>
    private static string Render(string label, string value, int width)
    {
        if (label.Length == 0)
        {
            return value.Length <= width ? value : "…" + value[^(width - 1)..];
        }

        var head = label.PadRight(LabelWidth) + "  ";
        var room = width - head.Length;
        return head + (value.Length <= room ? value : "…" + value[^(room - 1)..]);
    }

    /// <summary>
    /// Renders the workspace line both session starts share.
    /// </summary>
    /// <param name="session">The conversation, for the workspace root.</param>
    /// <param name="theme">The palette the label is rendered with.</param>
    /// <returns>The line, without its newline.</returns>
    internal static string WorkspaceLine(AgentSession session, AnsiTheme theme) =>
        $"{theme.Dim("workspace:")} {session.Workspace.Root}";

    /// <summary>
    /// Renders one role for the banner.
    /// </summary>
    /// <param name="cli">The command line, which holds the roles.</param>
    /// <param name="role">The role to render.</param>
    /// <returns>The <c>provider:id</c> name the role names, or the words that say it names none.</returns>
    private static string RoleModel(CliOptions cli, AgentRole role) =>
        AgentRoles.For(cli, role)?.QualifiedName ?? "session model";
}
