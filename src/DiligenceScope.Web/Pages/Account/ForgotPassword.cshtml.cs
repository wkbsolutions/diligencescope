using System.ComponentModel.DataAnnotations;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>
/// Sends a password reset link to a confirmed account. The next page is the same whether or not the address has an
/// account.
/// </summary>
public sealed class ForgotPasswordModel(UserManager<ApplicationUser> users, AccountEmails emails) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (await users.FindByEmailAsync(Input.Email) is { EmailConfirmed: true } user)
        {
            await emails.SendPasswordResetAsync(user, cancellationToken);
        }

        return RedirectToPage("./ForgotPasswordConfirmation");
    }

    public sealed class InputModel
    {
        [Required]
        [EmailAddress]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;
    }
}
