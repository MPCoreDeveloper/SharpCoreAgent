using SharpCoreAgent.Application.Transcript;
using SharpCoreAgent.Domain.Agents;
using Xunit;

namespace SharpCoreAgent.Tests.Architecture;

/// <summary>
/// The layer graph as a test. A reference that points the wrong way is a design defect that the compiler
/// happily accepts, so it is asserted here instead of being noticed in review.
/// </summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void TheDomainStandsAlone()
    {
        Assert.Empty(ProductReferences(typeof(AgentEvent).Assembly));
    }

    [Fact]
    public void TheApplicationDependsOnTheDomainAndNothingElseProduct()
    {
        Assert.Equal(["SharpCoreAgent.Domain"], ProductReferences(typeof(TranscriptBuilder).Assembly));
    }

    [Fact]
    public void TheApplicationDoesNotReachForTheNetworkOrTheConsole()
    {
        var references = typeof(TranscriptBuilder).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.DoesNotContain("System.Net.Http", references);
        Assert.DoesNotContain("System.Console", references);
    }

    [Fact]
    public void EveryTranscriptBlockLivesInThePresenterNamespace()
    {
        var strays = typeof(TranscriptItem).Assembly
            .GetTypes()
            .Where(type => typeof(TranscriptItem).IsAssignableFrom(type) && type != typeof(TranscriptItem))
            .Where(type => type.Namespace != typeof(TranscriptItem).Namespace)
            .Select(type => type.FullName)
            .ToArray();

        Assert.Empty(strays);
    }

    [Fact]
    public void ThePresenterImplementsTheObserverPortSoTheLoopNeedsNoUiBranch()
    {
        Assert.Contains(typeof(IAgentObserver), typeof(TranscriptBuilder).GetInterfaces());
    }

    private static string[] ProductReferences(System.Reflection.Assembly assembly) => assembly
        .GetReferencedAssemblies()
        .Select(reference => reference.Name ?? string.Empty)
        .Where(name => name.StartsWith("SharpCoreAgent.", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .ToArray();
}
