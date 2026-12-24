using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>Replaces all recovery codes; the old ones stop working.</summary>
public sealed class GenerateRecoveryCodesModel(UserManager<ApplicationUser> users, IAccountAuditor auditor) : PageModel
{
    public async Task<IActionResult> OnGetAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        return await users.GetTwoFactorEnabledAsync(user) ? Page() : RedirectToTwoFactor();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        if (!await users.GetTwoFactorEnabledAsync(user))
        {
            return RedirectToTwoFactor();
        }

        var codes = await auditor.RunAsync<string[]>(
            async events =>
            {
                var generated = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, ShowRecoveryCodesModel.CodeCount);
                await events.RecordAsync(user.Id, AuditActions.RecoveryCodesGenerated);
                return generated?.ToArray() ?? [];
            },
            HttpContext.RequestAborted);
        TempData[ShowRecoveryCodesModel.TempDataKey] = codes;
        return RedirectToPage("./ShowRecoveryCodes");
    }

    private RedirectToPageResult RedirectToTwoFactor()
    {
        TempData.SetAlert(AlertKind.Info, "Turn on two-factor authentication first.");
        return RedirectToPage("./TwoFactor");
    }
}
