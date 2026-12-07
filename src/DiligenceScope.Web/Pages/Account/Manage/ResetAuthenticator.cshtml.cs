using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Replaces the authenticator key and turns two-factor off until the new key is verified. Changing the security stamp
/// also ends "Remember this browser" on every browser (decision H13 B) and signs out other browsers within 5 minutes.
/// </summary>
public sealed class ResetAuthenticatorModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    public async Task<IActionResult> OnPostAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user);
        TempData.SetAlert(AlertKind.Warning, "Your authenticator key was reset. Set up your app again with the new key.");
        return RedirectToPage("./EnableAuthenticator");
    }
}
