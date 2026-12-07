using DiligenceScope.Core.Common;
using DiligenceScope.Core.Tenancy;

namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// Per-request tenant state (scoped). The setters are internal: only the tenant middleware, the claims-principal
/// factory and onboarding (all in this assembly) can change it, and each rule below is enforced here (ADR 0002,
/// section 1).
/// </summary>
public sealed class TenantContext : ITenantContext, ITenantBootstrap
{
    public Guid? UserId { get; private set; }

    public Guid? OrgId { get; private set; }

    public bool IsBootstrapping { get; private set; }

    /// <summary>
    /// Sets the signed-in user, once per request: setting the same user again is allowed (a cookie refresh does
    /// this), a different user throws. Signed-in users can't reach the pages that sign someone in, so a second user
    /// never appears in a request (decision H10 D, ADR 0002 section 1).
    /// </summary>
    internal void SetUser(Guid userId)
    {
        Guard.NotEmpty(userId, nameof(userId));
        if (UserId is not null && UserId != userId)
        {
            throw new TenantIsolationException("The user can't change during a request.");
        }

        UserId = userId;
    }

    /// <summary>
    /// Sets the active organization, after the caller has checked the user's membership. Needs a user, and can't
    /// change to a different organization during the request.
    /// </summary>
    internal void SetOrganization(Guid orgId)
    {
        Guard.NotEmpty(orgId, nameof(orgId));
        if (UserId is null)
        {
            throw new TenantIsolationException("An organization can only be set for a signed-in user.");
        }

        if (OrgId is not null && OrgId != orgId)
        {
            throw new TenantIsolationException("The organization can't change during a request.");
        }

        OrgId = orgId;
    }

    void ITenantBootstrap.Begin(Guid orgId)
    {
        Guard.NotEmpty(orgId, nameof(orgId));
        if (OrgId is not null)
        {
            throw new TenantIsolationException("Bootstrapping is only allowed when no organization is set.");
        }

        OrgId = orgId;
        IsBootstrapping = true;
    }
}
