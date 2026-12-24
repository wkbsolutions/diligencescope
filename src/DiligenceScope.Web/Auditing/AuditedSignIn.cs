using System.Security.Claims;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace DiligenceScope.Web.Auditing;

/// <summary>
/// Runs a sign-in step with its account event. Identity issues the sign-in cookie before the page learns the result,
/// so if the event can't be saved the user is signed out again and the request fails: no sign-in without its record.
/// </summary>
public sealed class AuditedSignIn(IAccountAuditor auditor, SignInManager<ApplicationUser> signInManager)
{
    public async Task<T> RunAsync<T>(Func<IAccountEvents, Task<T>> signIn, CancellationToken cancellationToken)
    {
        try
        {
            return await auditor.RunAsync(signIn, cancellationToken);
        }
        catch
        {
            await signInManager.SignOutAsync();

            // Identity's sign-in also makes the new user the request's user. Undo that too, so the rest of the request
            // (the error page) runs as the anonymous visitor it started as; otherwise the error page's antiforgery
            // check, made for that visitor, fails and the user gets an empty 400 instead of the error page.
            signInManager.Context.User = new ClaimsPrincipal(new ClaimsIdentity());
            throw;
        }
    }
}
