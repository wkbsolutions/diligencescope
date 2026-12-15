namespace DiligenceScope.Core.Findings;

/// <summary>Status of a finding. The Finding entity comes with its own issue.</summary>
public enum FindingStatus
{
    Draft,
    Accepted,
    Resolved,
    Dismissed,
}
