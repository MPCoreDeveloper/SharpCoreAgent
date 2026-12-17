using Xunit;

namespace SharpCoreAgent.Tests.Support;

/// <summary>
/// Tests that write process environment variables, kept apart from everything else.
/// </summary>
/// <remarks>
/// <c>Environment.SetEnvironmentVariable</c> changes the whole process, and xUnit runs classes in parallel:
/// a class that sets <c>SHARPCOREAGENT_TEST_API_KEY</c> and a class that asserts that name is unset are
/// reading and writing the same slot from two threads. That is not a flaky test, it is two tests sharing
/// state — so the classes that do it join one collection whose parallelization is off. The list is short on
/// purpose: a new test that needs the environment is a new member here, not a new exception somewhere else.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection
{
    private ProcessEnvironmentCollection()
    {
    }

    /// <summary>The collection name every environment-writing test class joins.</summary>
    public const string Name = "process-environment";
}
