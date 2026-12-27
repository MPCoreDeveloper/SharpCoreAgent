using System.Text.Json;
using SharpCoreAgent.Application;
using SharpCoreAgent.Domain;
using SharpCoreAgent.Domain.Agents;
using SharpCoreAgent.Domain.Errors;
using SharpCoreAgent.Domain.Model;
using SharpCoreAgent.Domain.Sessions;
using SharpCoreAgent.Infrastructure.Providers;

namespace SharpCoreAgent.Cli;

/// <summary>What one request to resume a stored session produced.</summary>
/// <param name="Detail">The transcript to draw, when the session was resumed.</param>
/// <param name="Error">Why it was not, when it was refused; <see langword="null"/> means "there is no such session".</param>
/// <remarks>
/// Three outcomes rather than two, because "not found" and "found but cannot be continued here" want different answers
/// and different words: a 404 tells a client its list is stale, a 409 tells the developer which key or workspace is in
/// the way. Flattening them into one null would make the window guess.
/// </remarks>
internal sealed record ResumeOutcome(SessionDetail? Detail, string? Error)
{
    /// <summary>Gets the outcome for a session id that is not in the archive.</summary>
    internal static ResumeOutcome Missing { get; } = new(null, null);

    /// <summary>Records why a session that exists cannot be continued.</summary>
    /// <param name="error">The sentence the window shows.</param>
    /// <returns>The refused outcome.</returns>
    internal static ResumeOutcome Refused(string error) => new(null, error);

    /// <summary>Records a session that is now the live conversation.</summary>
    /// <param name="detail">The transcript of the session that was resumed.</param>
    /// <returns>The resumed outcome.</returns>
    internal static ResumeOutcome Resumed(SessionDetail detail) => new(detail, null);

    /// <summary>Gets a value indicating whether the session was not in the archive at all.</summary>
    internal bool IsMissing => Detail is null && Error is null;
}
