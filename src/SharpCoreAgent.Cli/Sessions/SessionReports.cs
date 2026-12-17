using System.Globalization;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Infrastructure.Providers;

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

    /// <summary>
    /// Prints <c>/usage</c>: every model the session spent tokens on, and the session's total.
    /// </summary>
    /// <param name="session">The conversation whose usage is reported.</param>
    /// <param name="theme">The palette the labels are rendered with.</param>
    /// <param name="output">Where the lines go.</param>
    /// <remarks>
    /// A model whose provider never reported tokens still gets a row, with the word "unknown" where the
    /// number would be: a zero there would read as a measurement.
    /// </remarks>
    internal static void PrintUsage(AgentSession session, AnsiTheme theme, TextWriter output)
    {
        var usage = session.UsageByModel;
        if (usage.Count == 0)
        {
            output.WriteLine(theme.Dim("no usage reported yet"));
            return;
        }

        foreach (var row in usage)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{theme.Strong(row.ModelId)}  {Count(row.InputTokens)} in / {Count(row.OutputTokens)} out  {theme.Dim(string.Create(CultureInfo.InvariantCulture, $"{row.Turns} turn(s)"))}"));
        }

        output.WriteLine($"{theme.Dim("total")}  {session.TotalUsage}");
    }

    /// <summary>
    /// Prints <c>/cost</c>: what the tokens reported so far would cost at the prices this build knows.
    /// </summary>
    /// <param name="session">The session whose per-model usage is priced.</param>
    /// <param name="theme">The palette the lines are rendered with.</param>
    /// <param name="output">Where the lines go.</param>
    /// <remarks>
    /// The as-of date is printed before any number, because the number is only as good as the table
    /// behind it. A line the build cannot price, and a line the provider never measured, say so in
    /// words: neither is ever rendered as <c>$0.00</c>, which would read as a measurement. The same
    /// rule applies to the total — it is printed as an amount only when at least one line could be
    /// priced and measured.
    /// </remarks>
    internal static void PrintCost(AgentSession session, AnsiTheme theme, TextWriter output)
    {
        var report = CostReport.Create(session.UsageByModel);
        if (report.Lines.Count == 0)
        {
            output.WriteLine(theme.Dim("no usage reported yet, so no cost is known"));
            return;
        }

        output.WriteLine(theme.Dim(string.Create(
            CultureInfo.InvariantCulture,
            $"prices as of {ModelPricing.AsOf:yyyy-MM-dd}, {ModelPricing.Currency} per million tokens; the peak rate is used where the provider publishes tiers")));

        foreach (var line in report.Lines)
        {
            var tokens = string.Create(
                CultureInfo.InvariantCulture,
                $"{Count(line.Usage.InputTokens)} in / {Count(line.Usage.OutputTokens)} out");

            output.WriteLine($"{theme.Strong(line.ModelId)}  {tokens}  {Amount(line, theme)}");
        }

        var total = report.Measured == 0
            ? $"{theme.Dim("total")}  {theme.Dim("unknown: no line could be priced and measured")}"
            : $"{theme.Dim("total")}  {Money(report.Total)}";

        if (!report.IsComplete)
        {
            total += theme.Dim(string.Create(
                CultureInfo.InvariantCulture,
                $"  partial: {report.Unpriced} model(s) unpriced, {report.UnknownUsage} without reported usage"));
        }

        output.WriteLine(total);
    }

    /// <summary>
    /// Renders one report line's money, or the reason there is none.
    /// </summary>
    /// <param name="line">The line to render.</param>
    /// <param name="theme">The palette the reason is rendered with.</param>
    /// <returns>The amount, or a dimmed explanation.</returns>
    private static string Amount(CostLine line, AnsiTheme theme)
    {
        if (!line.IsPriced)
        {
            return theme.Dim("no price known");
        }

        return line.Cost is { } value ? Money(value) : theme.Dim("cost unknown: the provider reported no usage");
    }

    /// <summary>
    /// Formats an amount in the table's currency, at the precision a cheap session needs.
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>Four decimals at most, without a trailing-zero tail.</returns>
    /// <remarks>
    /// A single turn on a small model costs well under a cent, so two decimals would print
    /// <c>$0.00</c> for a session that did cost something — the same lie the unknown paths avoid.
    /// </remarks>
    private static string Money(decimal value) =>
        "$" + value.ToString("0.00####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Prints <c>/files</c>: what the last turn touched, or why there is nothing to list.
    /// </summary>
    /// <param name="last">The last turn's report, or <see langword="null"/> before the first turn.</param>
    /// <param name="theme">The palette the labels are rendered with.</param>
    /// <param name="output">Where the lines go.</param>
    internal static void PrintFiles(AgentReport? last, AnsiTheme theme, TextWriter output)
    {
        if (last is null)
        {
            output.WriteLine(theme.Dim("no turn has run yet"));
            return;
        }

        var files = last.FilesTouched;
        var commands = last.CommandsRun;
        if (files.Count == 0 && commands.Count == 0)
        {
            output.WriteLine(theme.Dim("the last turn changed no files and ran no commands"));
            return;
        }

        foreach (var file in files)
        {
            output.WriteLine($"{theme.Dim("file   ")} {theme.Path(file)}");
        }

        foreach (var command in commands)
        {
            output.WriteLine($"{theme.Dim("command")} {command}");
        }
    }

    /// <summary>
    /// Formats a token count, or the word for one the provider never reported.
    /// </summary>
    /// <param name="value">The count, if known.</param>
    /// <returns>The number, or "unknown".</returns>
    private static string Count(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unknown";

    /// <summary>
    /// Runs <c>/budget</c>: reports the ceiling, or replaces or raises it for this session.
    /// </summary>
    /// <param name="argument">The text after the command; empty reports.</param>
    /// <param name="session">The conversation the ceiling belongs to.</param>
    /// <param name="cli">The command line, for the default ceiling and the step to raise by.</param>
    /// <param name="theme">The palette the confirmation is rendered with.</param>
    /// <param name="output">Where the answer goes.</param>
    /// <param name="error">Where a refusal or a warning goes; the console keeps stdout for answers.</param>
    /// <remarks>
    /// The value is not written to the settings file: a raised budget is a decision about this conversation, and
    /// persisting it would quietly authorise the next one too. Two writers, not one, because a refusal is not an
    /// answer: <c>/budget 5</c> below the floor and <c>/budget lots</c> both belong on stderr.
    /// </remarks>
    internal static void RunBudget(
        string argument,
        AgentSession session,
        CliOptions cli,
        AnsiTheme theme,
        TextWriter output,
        TextWriter error)
    {
        if (argument.Length == 0)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{theme.Dim("budget:")} {BudgetText(session.MaxTotalTokens ?? cli.MaxTotalTokens)} ({session.TokensSpent:n0} spent)"));
            return;
        }

        if (string.Equals(argument, "unlimited", StringComparison.OrdinalIgnoreCase))
        {
            session.MaxTotalTokens = long.MaxValue;
            output.WriteLine($"{theme.Dim("budget:")} unlimited for this session");
            return;
        }

        var raising = argument[0] == '+';
        var digits = raising ? argument[1..].Trim() : argument;
        if (long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0)
        {
            if (raising)
            {
                var raised = session.RaiseBudget(value, cli.MaxTotalTokens);
                output.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{theme.Dim("budget:")} {BudgetText(raised)}"));
                return;
            }

            if (value < ChatBudgetPolicy.MinimumCeiling)
            {
                error.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"budget: {value:n0} tokens would not pay for one request; the smallest ceiling is {ChatBudgetPolicy.MinimumCeiling:n0}"));
                return;
            }

            session.MaxTotalTokens = value;
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{theme.Dim("budget:")} {BudgetText(value)}"));

            if (value <= session.TokensSpent)
            {
                error.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"warning: {session.TokensSpent:n0} tokens are already spent, so the next turn stops as soon as it reports usage."));
            }

            return;
        }

        error.WriteLine("usage: /budget [<tokens>|+<tokens>|unlimited]");
    }

    /// <summary>
    /// Renders a ceiling the way the banner, the summary and <c>/budget</c> all say it.
    /// </summary>
    /// <param name="ceiling">The ceiling, or null when the session has none of its own.</param>
    /// <returns>The words for it.</returns>
    internal static string BudgetText(long? ceiling) => ceiling switch
    {
        null => "default",
        long.MaxValue => "unlimited",
        var limit => string.Create(CultureInfo.InvariantCulture, $"{limit:n0} tokens"),
    };
}
