namespace SharpCoreAgent.Tests.Support;

/// <summary>
/// A clock the test moves by hand, so a tool's measured duration is a number the test chose instead of a
/// number the machine happened to produce. It is a <see cref="TimeProvider"/> rather than a timing helper so
/// the code under test is the shipped code path.
/// </summary>
public sealed class ManualTimeProvider : TimeProvider
{
    private long _timestamp;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());

    /// <summary>Moves the clock forward.</summary>
    /// <param name="by">How far to move it; fractions of a second are kept.</param>
    public void Advance(TimeSpan by) =>
        Interlocked.Add(ref _timestamp, (long)(by.TotalSeconds * TimestampFrequency));
}
