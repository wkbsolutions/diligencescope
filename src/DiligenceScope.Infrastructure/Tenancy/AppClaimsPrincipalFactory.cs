using System.Security.Claims;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// Builds the auth cookie's claims at sign-in and on security-stamp refresh, adding the <c>org_id</c> claim: the
/// user's oldest membership (ADR 0002, section 2). Runs only after Identity has verified the user.
/// </summary>
public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    IOptions<IdentityOptions> optionsAccessor,
    TenantContext tenant,
    AppDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser>(userManager, optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // There is no cookie yet, so the middleware hasn't set the user; set it so the Membership filter shows this
        // user's own memberships (decision N19).
        tenant.SetUser(user.Id);

        var orgId = await db.Memberships
            .AsNoTracking()
            .Where(m => m.UserId == user.Id)
            .OrderBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.Id)
            .Select(m => (Guid?)m.OrgId)
            .FirstOrDefaultAsync();

        if (orgId is { } id)
        {
            identity.AddClaim(new Claim(TenantClaimTypes.OrgId, id.ToString()));
        }

        return identity;
    }
}
