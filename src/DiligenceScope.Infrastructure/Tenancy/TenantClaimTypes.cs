namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>Claim types written to the auth cookie for tenancy (ADR 0002, section 2).</summary>
public static class TenantClaimTypes
{
    /// <summary>The active Organization's ID. Never trusted alone: checked against memberships on each request.</summary>
    public const string OrgId = "org_id";
}
