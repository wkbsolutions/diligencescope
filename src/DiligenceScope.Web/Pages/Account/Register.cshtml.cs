using System.ComponentModel.DataAnnotations;
using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Tenancy;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

/// <summary>
/// Creates a user, their Organization and their Owner membership (decision H5). An email that already has an account
/// gets the same "check your email" page and a notice by email, so the page never reveals which addresses have
/// accounts (decision H12 B).
/// </summary>
[SignedOutOnly]
public sealed class RegisterModel(OrganizationOnboarding onboarding, AccountEmails emails) : PageModel
{
    private static readonly string[] DuplicateCodes =
    [
        nameof(IdentityErrorDescriber.DuplicateEmail),
        nameof(IdentityErrorDescriber.DuplicateUserName),
    ];

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }

    public void OnGet(string? returnUrl = null) => ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync(string? returnUrl, CancellationToken cancellationToken)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
        {
            return Page();
        }

        // The Organization rules trim the name; check the trimmed length here so the form shows the error.
        var organizationName = Input.OrganizationName.Trim();
        if (organizationName.Length is < Organization.NameMinLength or > Organization.NameMaxLength)
        {
            ModelState.AddModelError(
                nameof(Input) + "." + nameof(InputModel.OrganizationName),
                $"Enter between {Organization.NameMinLength} and {Organization.NameMaxLength} characters.");
            return Page();
        }

        // Identity checks the password before the email, so a weak password is reported the same way whether or not
        // the address has an account.
        var result = await onboarding.RegisterOwnerAsync(Input.Email, Input.Password, organizationName, cancellationToken);

        if (result.Succeeded)
        {
            await emails.SendConfirmationAsync(result.User!, cancellationToken);
            return RedirectToPage("./RegisterConfirmation");
        }

        if (result.IdentityResult.Errors.Any(e => DuplicateCodes.Contains(e.Code)))
        {
            await emails.SendRegistrationAttemptAsync(Input.Email, cancellationToken);
            return RedirectToPage("./RegisterConfirmation");
        }

        foreach (var error in result.IdentityResult.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return Page();
    }

    public sealed class InputModel
    {
        [Required]
        [StringLength(Organization.NameMaxLength, MinimumLength = Organization.NameMinLength)]
        [Display(Name = "Organization name")]
        public string OrganizationName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 12, ErrorMessage = "The {0} must be at least {2} characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
