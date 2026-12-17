using SharpCoreAgent.Domain.Agents;

namespace SharpCoreAgent.Application.Transcript;

/// <summary>
/// Everything a status bar needs, in one record, so no surface invents its own numbers.
/// </summary>
/// <remarks>
/// The values come from the session and the last report, not from the renderer. A terminal and a browser
/// that compute "tokens left" independently will disagree the first time one of them rounds, and the
/// developer will not know which one to believe.
/// </remarks>
public sealed record SessionStatus
{
    /// <summary>Gets the workspace the session runs against.</summary>
    public required string Workspace { get; init; }

    /// <summary>Gets the <c>provider:model</c> serving the session.</summary>
    public required string ModelId { get; init; }

    /// <summary>Gets the current Plan/Act mode.</summary>
    public required AgentMode Mode { get; init; }

    /// <summary>Gets how much the session asks before a destructive tool runs.</summary>
    public required ApprovalMode Approval { get; init; }

    /// <summary>Gets the tokens the session has spent.</summary>
    public long TokensSpent { get; init; }

    /// <summary>Gets the session's ceiling; <see cref="long.MaxValue"/> means unlimited.</summary>
    public long TokenCeiling { get; init; } = long.MaxValue;

    /// <summary>Gets the cost of the session, or <see langword="null"/> when no line could be priced.</summary>
    public decimal? CostUsd { get; init; }

    /// <summary>Gets the estimated prompt size of the last request, when the loop reported one.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>Gets the model's context window, when the descriptor declares one.</summary>
    public int? ContextWindow { get; init; }

    /// <summary>Gets the current branch, when the workspace is a repository.</summary>
    public string? Branch { get; init; }

    /// <summary>Gets how many files the session has changed.</summary>
    public int FilesChanged { get; init; }

    /// <summary>Gets the lines added, when the workspace reports them.</summary>
    public int Additions { get; init; }

    /// <summary>Gets the lines removed, when the workspace reports them.</summary>
    public int Deletions { get; init; }

    /// <summary>Gets how many rule files are in force.</summary>
    public int RulesLoaded { get; init; }

    /// <summary>Gets how many skills the session can load.</summary>
    public int SkillsAvailable { get; init; }

    /// <summary>Gets a value indicating whether the session is waiting for the developer to continue after a budget pause.</summary>
    public bool Paused { get; init; }

    /// <summary>Gets a value indicating whether every destructive tool runs without asking.</summary>
    public bool AutoApproveAll => Approval == ApprovalMode.AllowAll;

    /// <summary>Gets how much of the context window the last request used, between 0 and 1, when both numbers are known.</summary>
    public double? ContextFraction => ContextTokens is > 0 && ContextWindow is > 0
        ? Math.Min(1d, ContextTokens.Value / (double)ContextWindow.Value)
        : null;

    /// <summary>Gets how much of the token ceiling is spent, between 0 and 1, or <see langword="null"/> when unlimited.</summary>
    public double? BudgetFraction => TokenCeiling is > 0 and < long.MaxValue
        ? Math.Min(1d, TokensSpent / (double)TokenCeiling)
        : null;
}
