using System.Security.Claims;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// Sets the request's tenant after checking the signed-in user is still a member of the organization in their
/// cookie (decision H6, ADR 0002 section 2). Every signed-in request is checked, whatever the endpoint
/// (decision H11 B). Runs after authentication and before authorization.
/// </summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        TenantContext tenant,
        AppDbContext db,
        IOptions<IdentityOptions> identityOptions,
        SignInManager<ApplicationUser> signInManager)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var userId = ParseGuid(context.User.FindFirstValue(identityOptions.Value.ClaimsIdentity.UserIdClaimType));
        var orgId = ParseGuid(context.User.FindFirstValue(TenantClaimTypes.OrgId));
        if (userId is null || orgId is null)
        {
            await RejectAsync(context, signInManager);
            return;
        }

        tenant.SetUser(userId.Value);

        // One indexed lookup on (UserId, OrgId). The Membership filter shows the user's own memberships.
        var isMember = await db.Memberships
            .AsNoTracking()
            .AnyAsync(m => m.UserId == userId && m.OrgId == orgId, context.RequestAborted);
        if (!isMember)
        {
            await RejectAsync(context, signInManager);
            return;
        }

        tenant.SetOrganization(orgId.Value);
        await next(context);
    }

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;

    // Membership gone or claims unusable: sign out and send the user to sign in again (fail closed, decision N20).
    private static async Task RejectAsync(HttpContext context, SignInManager<ApplicationUser> signInManager)
    {
        await signInManager.SignOutAsync();
        await context.ChallengeAsync(IdentityConstants.ApplicationScheme);
    }
}

/// <summary>Registers <see cref="TenantResolutionMiddleware"/> in the request pipeline.</summary>
public static class TenantResolutionMiddlewareExtensions
{
    /// <summary>Call after <c>UseAuthentication()</c> and before <c>UseAuthorization()</c>.</summary>
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<TenantResolutionMiddleware>();
}
