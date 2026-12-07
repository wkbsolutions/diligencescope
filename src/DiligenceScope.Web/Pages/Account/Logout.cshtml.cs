using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>Signing out is a POST with an antiforgery token; a GET only shows the confirmation button.</summary>
public sealed class LogoutModel(SignInManager<ApplicationUser> signInManager) : PageModel
{
    public async Task<IActionResult> OnPostAsync()
    {
        await signInManager.SignOutAsync();
        TempData.SetAlert(AlertKind.Success, "You've signed out.");
        return RedirectToPage("./Login");
    }
}
