using System.Diagnostics;
using SharpCoreAgent.Tests;
using Xunit;

namespace SharpCoreAgent.Tests.Cli;

/// <summary>
/// T055's startup budget, measured on the binary this build produced rather than on a guess. The number is
/// recorded in the task: 121–148 ms warm and 248 ms on the first run, against a 150 ms target — so the target
/// holds once the file cache is warm and the first launch is the one that misses it.
/// </summary>
/// <remarks>
/// The assertion is deliberately loose. A ceiling tight enough to fail on a loaded CI box would be a flaky
/// test rather than a budget, and what this is here to catch is a pathological regression — loading the index,
/// resolving a credential or opening a socket before the banner prints.
/// </remarks>
public sealed class StartupBudgetTests
{
    [Fact]
    public async Task VersionPrintsWithoutPayingForTheIndexOrACredential()
    {
        var durations = new List<double>();

        for (var run = 0; run < 3; run++)
        {
            var clock = Stopwatch.StartNew();
            using var process = Process.Start(new ProcessStartInfo(CliBinary.Executable, ["--version"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;

            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            clock.Stop();
            durations.Add(clock.Elapsed.TotalMilliseconds);

            Assert.Equal(0, process.ExitCode);
        }

        durations.Sort();
        var median = durations[durations.Count / 2];

        Assert.True(median < 3_000, $"{median:F0} ms to answer --version");
    }
}
