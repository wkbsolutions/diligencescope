using System.ComponentModel.DataAnnotations;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>
/// The link from the reset email. An unknown address and a bad or expired link get the same message, so the page
/// doesn't reveal which addresses have accounts. Identity checks the token before the new password, so password
/// rules are only shown to someone holding a valid link.
/// </summary>
public sealed class ResetPasswordModel(UserManager<ApplicationUser> users, IAccountAuditor auditor) : PageModel
{
    private const string InvalidLinkMessage =
        "This reset link isn't valid for that email address, or it has expired. Ask for a new link.";

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool HasCode { get; private set; }

    public void OnGet(string? code = null)
    {
        HasCode = !string.IsNullOrEmpty(code);
        Input.Code = code ?? string.Empty;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        HasCode = true;
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var token = AccountEmails.DecodeToken(Input.Code);
        var user = await users.FindByEmailAsync(Input.Email);
        if (token is null || user is null)
        {
            ModelState.AddModelError(string.Empty, InvalidLinkMessage);
            return Page();
        }

        var result = await auditor.RunAsync(
            async events =>
            {
                var r = await users.ResetPasswordAsync(user, token, Input.Password);
                if (r.Succeeded)
                {
                    await events.RecordAsync(user.Id, AuditActions.PasswordReset);
                }

                return r;
            },
            HttpContext.RequestAborted);
        if (result.Succeeded)
        {
            return RedirectToPage("./ResetPasswordConfirmation");
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(
                string.Empty,
                error.Code == nameof(IdentityErrorDescriber.InvalidToken) ? InvalidLinkMessage : error.Description);
        }

        return Page();
    }

    public sealed class InputModel
    {
        [Required]
        public string Code { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 12, ErrorMessage = "The {0} must be at least {2} characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "New password")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "Confirm new password")]
        [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
