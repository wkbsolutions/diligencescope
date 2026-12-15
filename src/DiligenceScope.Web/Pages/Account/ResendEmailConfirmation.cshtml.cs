using System.ComponentModel.DataAnnotations;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>
/// Sends a new confirmation link. The page says the same thing whether or not the address has an unconfirmed
/// account, so it doesn't reveal which addresses are registered.
/// </summary>
public sealed class ResendEmailConfirmationModel(UserManager<ApplicationUser> users, AccountEmails emails) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool Sent { get; private set; }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (await users.FindByEmailAsync(Input.Email) is { EmailConfirmed: false } user)
        {
            await emails.SendConfirmationAsync(user, cancellationToken);
        }

        Sent = true;
        return Page();
    }

    public sealed class InputModel
    {
        [Required]
        [EmailAddress]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;
    }
}
