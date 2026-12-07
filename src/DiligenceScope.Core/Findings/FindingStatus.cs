namespace DiligenceScope.Core.Findings;

/// <summary>Status of a finding (CLAUDE.md sections 4 and 7b). The Finding entity comes with its own issue.</summary>
public enum FindingStatus
{
    Draft,
    Accepted,
    Resolved,
    Dismissed,
}
