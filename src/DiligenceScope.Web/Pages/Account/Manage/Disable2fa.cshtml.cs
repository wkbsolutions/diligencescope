using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Turns two-factor sign-in off. The authenticator key stays, so turning it back on doesn't need a new scan. The
/// MFA requirement for Owners and Advisors comes with the engagement pages (finding F2, #3).
/// </summary>
public sealed class Disable2faModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager) : PageModel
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

        await users.SetTwoFactorEnabledAsync(user, false);
        await signInManager.RefreshSignInAsync(user); // the security stamp changed
        TempData.SetAlert(AlertKind.Warning, "Two-factor authentication is off.");
        return RedirectToPage("./TwoFactor");
    }
}
