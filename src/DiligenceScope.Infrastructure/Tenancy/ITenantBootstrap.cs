namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// The one way to set a tenant for a request that has none: registration creating a new Organization (decision
/// H7, ADR 0002 section 5). Internal, so only code in this assembly (<see cref="OrganizationOnboarding"/>) can use it.
/// </summary>
internal interface ITenantBootstrap
{
    /// <summary>Sets <paramref name="orgId"/> as the tenant. Throws if a tenant is already set.</summary>
    void Begin(Guid orgId);
}
