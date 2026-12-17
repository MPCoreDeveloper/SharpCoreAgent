namespace SharpCoreAgent.Cli.Sessions;

/// <summary>
/// The sentences both surfaces say, in one place.
/// </summary>
/// <remarks>
/// The console and the full-screen session answer the same commands, and each one had written these lines out
/// again: seven sentences existed twice, which is what SonarCloud's duplications-on-new-code metric counts and
/// what a five-year-old bug looks like when one copy is edited and the other is not. They live here now, and
/// the tests on both surfaces are what keeps them honest — a change is a change in one file, and each surface's
/// own case still asserts the words.
/// </remarks>
internal static class SessionMessages
{
    /// <summary>The answer to <c>/session</c> when <c>--no-session</c> turned saving off.</summary>
    internal const string NoSession = "session saving is off (--no-session)";

    /// <summary>The answer to <c>/compact</c> when there is nothing old enough to drop.</summary>
    internal const string NothingToCompact = "nothing to compact: the transcript already fits";

    /// <summary>The answer to <c>/usage</c> before any model reported tokens.</summary>
    internal const string NoUsage = "no usage reported yet";

    /// <summary>The answer to <c>/cost</c> before any model reported tokens.</summary>
    internal const string NoCost = "no usage reported yet, so no cost is known";

    /// <summary>The answer to <c>/files</c> before the first turn.</summary>
    internal const string NoTurn = "no turn has run yet";

    /// <summary>The answer to <c>/undo</c> when no completed turn in this process changed a file.</summary>
    internal const string NothingToUndo = "undo: nothing to undo; no completed turn in this process changed a file";

    /// <summary>
    /// Says where the transcript is being written.
    /// </summary>
    /// <param name="path">The transcript path.</param>
    /// <returns>The line both surfaces print after a save.</returns>
    internal static string SessionAt(string path) => $"session: {path}";
}
