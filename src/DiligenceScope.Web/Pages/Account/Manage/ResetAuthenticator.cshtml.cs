using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Replaces the authenticator key and turns two-factor off until the new key is verified. This browser forgets "Remember
/// this browser" at once; the changed security stamp ends it on every other browser, and signs other browsers out, at
/// their next stamp check: within 5 minutes (tested in SessionLifetimeTests).
/// </summary>
public sealed class ResetAuthenticatorModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IAccountAuditor auditor) : PageModel
{
    public async Task<IActionResult> OnPostAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        await auditor.RunAsync(
            async events =>
            {
                await users.SetTwoFactorEnabledAsync(user, false);
                await users.ResetAuthenticatorKeyAsync(user);
                await events.RecordAsync(user.Id, AuditActions.TwoFactorReset);
                return true;
            },
            HttpContext.RequestAborted);
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user);
        TempData.SetAlert(AlertKind.Warning, "Your authenticator key was reset. Set up your app again with the new key.");
        return RedirectToPage("./EnableAuthenticator");
    }
}
