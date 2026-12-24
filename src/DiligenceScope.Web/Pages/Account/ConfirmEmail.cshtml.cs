using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>The link from the confirmation email. Confirms the address; doesn't sign the user in.</summary>
public sealed class ConfirmEmailModel(UserManager<ApplicationUser> users, IAccountAuditor auditor) : PageModel
{
    public bool Confirmed { get; private set; }

    public async Task OnGetAsync(string? userId, string? code)
    {
        var token = AccountEmails.DecodeToken(code);
        if (token is null || string.IsNullOrEmpty(userId) || await users.FindByIdAsync(userId) is not { } user)
        {
            return;
        }

        Confirmed = await auditor.RunAsync(
            async events =>
            {
                var confirmed = (await users.ConfirmEmailAsync(user, token)).Succeeded;
                if (confirmed)
                {
                    await events.RecordAsync(user.Id, AuditActions.EmailConfirmed);
                }

                return confirmed;
            },
            HttpContext.RequestAborted);
    }
}
