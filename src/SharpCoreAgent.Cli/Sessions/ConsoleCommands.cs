using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Infrastructure.Providers;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// What a slash command answered: whether the loop should keep reading, the last turn's report, and the
/// argument of a <c>/config</c> the host must run itself because it owns the settings file.
/// </summary>
/// <param name="KeepGoing">Whether the loop keeps reading; <see langword="false"/> for <c>/exit</c>.</param>
/// <param name="Last">The last turn's report, unchanged by every command but <c>/compact</c>.</param>
/// <param name="ConfigArgument">The text after <c>/config</c> when that command was typed, otherwise null.</param>
internal readonly record struct ConsoleCommandResult(bool KeepGoing, AgentReport? Last, string? ConfigArgument);

/// <summary>
/// The console loop's slash commands, moved out of <c>ChatCommand</c> and behind two writers.
/// </summary>
/// <remarks>
/// <para>
/// The dispatch used to be a 150-line if-chain inside a 1 600-line class, and every branch wrote to
/// <c>Console</c> directly — which is why none of it could be tested without redirecting a process global.
/// It takes the writers now: answers to the output writer, refusals to the error writer.
/// </para>
/// <para>
/// <c>/config</c> is the one command that did not come along: it needs the settings path and the wizard, and
/// the host already owns both. The result carries its argument back so the caller keeps the command.
/// </para>
/// </remarks>
internal static class ConsoleCommands
{
    /// <summary>
    /// Runs one slash-command line.
    /// </summary>
    /// <param name="line">The line, starting with <c>/</c>.</param>
    /// <param name="session">The conversation the command acts on.</param>
    /// <param name="last">The last turn's report, for <c>/files</c>.</param>
    /// <param name="cli">The command line, which holds the roles and the default ceiling.</param>
    /// <param name="path">The session file, for <c>/session</c>.</param>
    /// <param name="theme">The palette every line is rendered with.</param>
    /// <param name="output">Where answers go.</param>
    /// <param name="error">Where refusals and warnings go.</param>
    /// <returns>Whether to keep going, the report, and a <c>/config</c> argument when the host must act.</returns>
    internal static ConsoleCommandResult Run(
        string line,
        AgentSession session,
        AgentReport? last,
        CliOptions cli,
        string path,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        var command = CommandOf(line);
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        var argument = space < 0 ? string.Empty : line[(space + 1)..].Trim();

        if (Is(command, "/exit") || Is(command, "/quit"))
        {
            return new ConsoleCommandResult(false, last, null);
        }

        if (Is(command, "/help"))
        {
            output.WriteLine(HelpText.ChatCommands);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/model"))
        {
            SwitchModel(session, argument, theme, output, error);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/approval"))
        {
            RunApproval(argument, session, theme, output, error);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/mode"))
        {
            RunMode(argument, session, cli, theme, output, error);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/roles"))
        {
            SessionReports.PrintRoles(cli, session, theme, output);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/compact"))
        {
            var keep = argument.Length == 0 ? 8 : ParseKeep(argument);
            var removed = session.Compact(keep);
            output.WriteLine(removed == 0
                ? "nothing to compact: the transcript already fits"
                : $"compacted: dropped {removed} old message(s), kept the system prompts and the last {keep}");
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/budget"))
        {
            SessionReports.RunBudget(argument, session, cli, theme, output, error);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/usage"))
        {
            SessionReports.PrintUsage(session, theme, output);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/cost"))
        {
            SessionReports.PrintCost(session, theme, output);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/files"))
        {
            SessionReports.PrintFiles(last, theme, output);
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/session"))
        {
            output.WriteLine(cli.SaveSession ? path : "session saving is off (--no-session)");
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/roots"))
        {
            // The same formatter list_roots uses, so the answer a developer reads and the answer the model reads
            // cannot drift apart. Native separators here: this line is for the shell, not for a tool call.
            output.WriteLine(RootListing.DescribeForConsole(session.Workspace));
            return new ConsoleCommandResult(true, last, null);
        }

        if (Is(command, "/config"))
        {
            return new ConsoleCommandResult(true, last, argument);
        }

        error.WriteLine($"unknown command '{command}'. Type /help to see the commands.");
        return new ConsoleCommandResult(true, last, null);
    }

    /// <summary>
    /// Runs <c>/approval</c>: report, forget the waved-through tools, or set the mode.
    /// </summary>
    /// <param name="argument">The text after the command; empty reports.</param>
    /// <param name="session">The conversation whose approval mode is read or changed.</param>
    /// <param name="theme">The palette the labels are rendered with.</param>
    /// <param name="output">Where the report goes.</param>
    /// <param name="error">Where a refusal goes.</param>
    private static void RunApproval(string argument, AgentSession session, AnsiTheme theme, TextWriter output, TextWriter error)
    {
        if (argument.Length == 0)
        {
            // Bare `/approval` reports, exactly as `/model` and `/mode` do: a developer who wants to
            // know what the session is set to should not have to guess or restart the loop.
            output.WriteLine($"{theme.Dim("approval:")} {Name(session.Approval)}{Describe(session.Approval, theme)}");

            // The tools waved through one at a time are part of "what is this session set to", and they are invisible
            // everywhere else: the answer to "why did that not ask me?" has to be findable.
            if (session.ApprovedTools.Count > 0)
            {
                output.WriteLine(
                    $"{theme.Dim("approved")} {string.Join(", ", session.ApprovedTools)} {theme.Dim("(this session only; /approval forget revokes)")}");
            }

            return;
        }

        if (Is(argument, "forget") || Is(argument, "reset"))
        {
            // Revoking is the other half of a session-scoped yes: the developer who typed `t` for a tool they have now
            // finished with should be able to make it ask again without restarting the conversation.
            var forgotten = session.ForgetApprovedTools();
            output.WriteLine(forgotten == 0
                ? "approval: nothing to forget; no tool was approved on its own"
                : $"approval: {forgotten} tool(s) ask again");
            return;
        }

        if (CliOptions.TryParseApproval(argument, out var mode))
        {
            session.Approval = mode;
            error.WriteLine($"{theme.Dim("approval:")} {Name(mode)}{Describe(mode, theme)}");
        }
        else
        {
            error.WriteLine("usage: /approval readonly|ask|allow|forget");
        }
    }

    /// <summary>
    /// Runs <c>/mode</c>: report plan or act, or switch, taking the role's model with it.
    /// </summary>
    /// <param name="argument">The text after the command; empty reports.</param>
    /// <param name="session">The conversation whose mode is read or changed.</param>
    /// <param name="cli">The command line, which holds the roles.</param>
    /// <param name="theme">The palette the confirmation is rendered with.</param>
    /// <param name="output">Where the bare report goes.</param>
    /// <param name="error">Where the confirmation goes.</param>
    private static void RunMode(
        string argument,
        AgentSession session,
        CliOptions cli,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        if (argument.Length == 0)
        {
            output.WriteLine($"{theme.Dim("mode:")} {Name(session.Mode)}");
        }
        else if (CliOptions.TryParseMode(argument, out var mode))
        {
            session.Mode = mode;
            error.WriteLine($"{theme.Dim("mode:")} {Name(mode)}");
            ApplyRoleModel(session, cli, mode, theme, error);
        }
        else
        {
            error.WriteLine("usage: /mode plan|act");
        }
    }

    /// <summary>
    /// Applies <c>/model</c>, which takes a bare identifier or a <c>provider:id</c> pair.
    /// </summary>
    /// <param name="session">The conversation to switch.</param>
    /// <param name="argument">The argument, or empty to report the active model.</param>
    /// <param name="theme">The palette the confirmation is rendered with.</param>
    /// <param name="output">Where the report and the confirmation go.</param>
    /// <param name="error">Where a refusal goes.</param>
    private static void SwitchModel(
        AgentSession session,
        string argument,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        if (argument.Length == 0)
        {
            output.WriteLine(theme.Strong(session.ActiveModel.QualifiedName));
            return;
        }

        if (ModelCatalog.TryParseQualified(argument, out var qualified))
        {
            Apply(session, qualified!, theme, output, error);
            return;
        }

        if (ModelCatalog.TryResolveAlias(argument, out var aliasProvider, out var aliasModel))
        {
            Apply(session, ModelCatalog.DescriptorFor(aliasProvider, aliasModel), theme, output, error);
            return;
        }

        if (argument.Contains(':', StringComparison.Ordinal))
        {
            error.WriteLine($"unknown model '{argument}'. Name a known provider, for example grok:grok-4.7.");
            return;
        }

        // A bare identifier keeps the provider: "/model deepseek-reasoner" while on deepseek.
        try
        {
            Apply(session, ModelCatalog.DescriptorFor(session.ActiveModel.Provider, argument), theme, output, error);
        }
        catch (ArgumentException ex)
        {
            error.WriteLine(ex.Message);
        }
    }

    /// <summary>
    /// Moves the conversation to a model, refusing one declared as not supporting tools.
    /// </summary>
    /// <param name="session">The conversation to change.</param>
    /// <param name="model">The model to move to.</param>
    /// <param name="theme">The palette the confirmation is rendered with.</param>
    /// <param name="output">Where the confirmation goes.</param>
    /// <param name="error">Where a refusal goes.</param>
    internal static void Apply(
        AgentSession session,
        ModelDescriptor model,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        if (!model.SupportsTools)
        {
            // Switching would leave the developer in a conversation where every tool call is refused
            // by the loop itself, so the switch is refused with the reason instead.
            error.WriteLine(
                $"refused: {model.QualifiedName} is declared as not supporting tool calls, so a turn on it could not use a single tool.");
            return;
        }

        // `/model` is a decision about the conversation, so it moves the session's own model as well as the
        // active one: the next mode switch falls back to it where a role names nothing.
        session.ChooseModel(model);
        output.WriteLine($"{theme.Dim("model:")} {theme.Strong(model.QualifiedName)}");
    }

    /// <summary>
    /// Switches to the model the role for this mode names, when it names one.
    /// </summary>
    /// <param name="session">The conversation to switch.</param>
    /// <param name="cli">The command line, which holds the roles.</param>
    /// <param name="mode">The mode the next turn will run in.</param>
    /// <param name="theme">The palette the confirmation is rendered with.</param>
    /// <param name="error">Where the confirmation and a refusal go.</param>
    /// <remarks>
    /// A role is only a model when the developer named one. With no <c>--planner</c>, switching to plan keeps
    /// whatever <c>/model</c> chose — the behaviour of every session before roles existed — so the rule here is
    /// "the role wins only where it exists", not "the role resets the model".
    /// </remarks>
    internal static void ApplyRoleModel(
        AgentSession session,
        CliOptions cli,
        AgentMode mode,
        AnsiTheme theme,
        TextWriter error)
    {
        var role = AgentRoles.ForMode(mode);

        // A role that names nothing falls back to the session's own model, so leaving a plan turn that ran on
        // the planner's model returns the act turn to what `/model` chose rather than keeping the planner's.
        var model = AgentRoles.For(cli, role) ?? session.SessionModel;
        if (string.Equals(model.QualifiedName, session.ActiveModel.QualifiedName, StringComparison.Ordinal))
        {
            return;
        }

        if (!model.SupportsTools)
        {
            error.WriteLine(
                $"refused: {model.QualifiedName} is declared as not supporting tool calls, so the {AgentRoles.Name(role)} role keeps the current model.");
            return;
        }

        session.SwitchModel(model);
        var why = AgentRoles.For(cli, role) is null ? "the session model" : $"the {AgentRoles.Name(role)} model";
        error.WriteLine($"{theme.Dim("model:")} {model.QualifiedName} {theme.Dim($"({why})")}");
    }

    /// <summary>
    /// Splits the command word off a line the developer typed.
    /// </summary>
    /// <param name="line">The trimmed line, starting with <c>/</c>.</param>
    /// <returns>The command, without its argument.</returns>
    internal static string CommandOf(string line)
    {
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? line : line[..space];
    }

    /// <summary>
    /// Reads <c>/compact</c>'s optional window, clamped to a range that keeps a conversation usable.
    /// </summary>
    /// <param name="argument">The text after the command; anything unparsable keeps the default.</param>
    /// <returns>The number of recent messages to keep.</returns>
    internal static int ParseKeep(string argument) =>
        int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, 1, 200)
            : 8;

    /// <summary>
    /// Compares two words the way a slash command does: case-insensitively, exactly.
    /// </summary>
    /// <param name="value">What was typed.</param>
    /// <param name="expected">What it is compared against.</param>
    /// <returns>Whether they name the same thing.</returns>
    internal static bool Is(string value, string expected) =>
        string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Names an approval mode the way the banner and <c>/approval</c> say it.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The word.</returns>
    internal static string Name(ApprovalMode mode) => mode switch
    {
        ApprovalMode.ReadOnly => "readonly",
        ApprovalMode.AllowAll => "allow",
        _ => "ask",
    };

    /// <summary>
    /// Names a session mode the way the banner and <c>/mode</c> say it.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns><c>plan</c> or <c>act</c>.</returns>
    internal static string Name(AgentMode mode) => mode == AgentMode.Plan ? "plan" : "act";

    /// <summary>
    /// Explains what an approval mode means for the next tool call.
    /// </summary>
    /// <param name="mode">The mode to describe.</param>
    /// <param name="theme">The palette the note is rendered with.</param>
    /// <returns>A parenthesised note, or an empty string when the name says it all.</returns>
    /// <remarks>
    /// <c>allow</c> is the only mode with a scope worth stating: it lasts until the process exits and is
    /// deliberately never written to the settings file, so the note says both things where the developer
    /// chose it rather than burying them in the documentation.
    /// </remarks>
    internal static string Describe(ApprovalMode mode, AnsiTheme theme) => mode switch
    {
        ApprovalMode.AllowAll => theme.Dim(" (until this session exits; not saved)"),
        ApprovalMode.ReadOnly => theme.Dim(" (read-only tools only)"),
        _ => theme.Dim(" (destructive tools ask first)"),
    };
}
