using System.Globalization;
using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The console loop's budget rules, without the console: which spend ends a request, when to warn before it
/// does, and what a developer's answer to the offer means.
/// </summary>
/// <remarks>
/// <para>
/// These three decisions used to live inside <c>ChatCommand</c>, tangled with the writers that printed them.
/// They are pure — a report, two numbers and a line of input — so they can be tested in a way the loop around
/// them cannot: the rule that an iteration budget is <em>not</em> a token budget is the difference between
/// offering more tokens and looping forever, and that deserves a test rather than a comment.
/// </para>
/// <para>
/// The threshold is four fifths on purpose: late enough that a short session never sees it, early enough that
/// the developer can act before the request that matters is refused.
/// </para>
/// </remarks>
internal static class ChatBudgetPolicy
{
    /// <summary>The share of the ceiling at which the loop warns once.</summary>
    public const double WarnFraction = 0.8;

    /// <summary>
    /// The smallest ceiling a developer may set, in tokens.
    /// </summary>
    /// <remarks>
    /// A ceiling below the cost of one request is a session that cannot answer anything, which reads as a bug
    /// rather than a limit. The command line's <c>--max-total-tokens</c> and <c>/budget</c> share this floor,
    /// so the two ways of saying "spend at most this" cannot disagree.
    /// </remarks>
    public const long MinimumCeiling = 1_000;

    /// <summary>
    /// Answers whether a turn stopped because the <em>session's token</em> budget ran out.
    /// </summary>
    /// <param name="report">The turn's report.</param>
    /// <returns>Whether more tokens would let the same request run.</returns>
    /// <remarks>
    /// The outcome alone is not enough: an iteration budget and a wall-clock timeout report the same
    /// <see cref="AgentOutcome.BudgetExhausted"/>, and offering tokens for those would loop forever. The detail
    /// is the only place the loop names which budget it spent.
    /// </remarks>
    public static bool IsSessionBudgetSpent(AgentReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return report.Outcome == AgentOutcome.BudgetExhausted
            && report.Detail?.Contains("session token budget", StringComparison.Ordinal) == true;
    }

    /// <summary>
    /// Answers whether the loop should warn that the budget is nearly spent.
    /// </summary>
    /// <param name="spent">Tokens spent so far.</param>
    /// <param name="ceiling">The session ceiling, or null when the command line's default applies.</param>
    /// <param name="defaultCeiling">The ceiling a session without one falls back to.</param>
    /// <param name="alreadyWarned">Whether a warning was printed since the last raise.</param>
    /// <param name="quiet">Whether the session asked for less output.</param>
    /// <returns>Whether to warn now.</returns>
    /// <remarks>
    /// No ceiling and an unlimited ceiling are the same answer: nothing to be close to. Beyond the ceiling the
    /// warning still fires once — the honest message there is that the next request is refused, which the
    /// caller words differently.
    /// </remarks>
    public static bool ShouldWarn(long spent, long? ceiling, long defaultCeiling, bool alreadyWarned, bool quiet)
    {
        if (alreadyWarned || quiet)
        {
            return false;
        }

        var limit = ceiling ?? defaultCeiling;
        if (limit <= 0 || limit == long.MaxValue)
        {
            return false;
        }

        return (double)spent / limit >= WarnFraction;
    }

    /// <summary>
    /// Words the warning.
    /// </summary>
    /// <param name="spent">Tokens spent so far.</param>
    /// <param name="ceiling">The session ceiling in force.</param>
    /// <param name="step">How much <c>/budget +step</c> would add.</param>
    /// <returns>The sentence, without colour.</returns>
    public static string Warn(long spent, long ceiling, long step) => spent >= ceiling
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"! the session budget is spent ({spent:n0} of {ceiling:n0} tokens); the next request needs '/budget +{step:n0}'")
        : string.Create(
            CultureInfo.InvariantCulture,
            $"! {(int)((double)spent / ceiling * 100)}% of the session budget is spent ({spent:n0} of {ceiling:n0} tokens); '/budget +{step:n0}' raises it");

    /// <summary>
    /// Answers whether a typed answer means "yes".
    /// </summary>
    /// <param name="answer">What was typed, or null when the input ended.</param>
    /// <returns>Whether the request should run again.</returns>
    /// <remarks>
    /// Enter answers yes: a developer whose request was interrupted mid-work meant to finish it, and the guard
    /// exists to stop a runaway spend rather than to make them retype.
    /// </remarks>
    public static bool IsYes(string? answer)
    {
        if (answer is null)
        {
            return false;
        }

        var trimmed = answer.Trim();
        return trimmed.Length == 0
            || string.Equals(trimmed, "y", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
    }
}
