using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Shows new recovery codes once. They arrive through TempData (a Data Protection-encrypted cookie, removed once read).
/// Identity's default store keeps the codes unencrypted in <c>AspNetUserTokens</c> (finding F10).
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShowRecoveryCodesModel : PageModel
{
    public const string TempDataKey = "RecoveryCodes";
    public const int CodeCount = 10;

    public IReadOnlyList<string> RecoveryCodes { get; private set; } = [];

    public IActionResult OnGet()
    {
        if (TempData[TempDataKey] is not string[] { Length: > 0 } codes)
        {
            return RedirectToPage("./TwoFactor");
        }

        RecoveryCodes = codes;
        return Page();
    }
}
