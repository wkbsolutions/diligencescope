using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Turns two-factor sign-in off. The authenticator key stays, so turning it back on doesn't need a new scan. The
/// MFA requirement for Owners and Advisors comes with the engagement pages.
/// </summary>
public sealed class Disable2faModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IAccountAuditor auditor) : PageModel
{
    public async Task<IActionResult> OnGetAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        return await users.GetTwoFactorEnabledAsync(user) ? Page() : RedirectToPage("./TwoFactor");
    }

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
                await events.RecordAsync(user.Id, AuditActions.TwoFactorDisabled);
                return true;
            },
            HttpContext.RequestAborted);
        await signInManager.RefreshSignInAsync(user); // the security stamp changed
        TempData.SetAlert(AlertKind.Warning, "Two-factor authentication is off.");
        return RedirectToPage("./TwoFactor");
    }
}
