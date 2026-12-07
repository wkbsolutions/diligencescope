using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Replaces the authenticator key and turns two-factor off until the new key is verified. This browser forgets "Remember
/// this browser" at once; the changed security stamp ends it on every other browser, and signs other browsers out, at
/// their next stamp check: within 5 minutes (decision H13 B, H14 C; tested in SessionLifetimeTests).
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
