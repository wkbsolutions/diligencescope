using System.ComponentModel.DataAnnotations;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

[SignedOutOnly]
public sealed class LoginWithRecoveryCodeModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            return RedirectToPage("./Login", new { returnUrl });
        }

        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { } user)
        {
            return RedirectToPage("./Login", new { returnUrl });
        }

        // Identity's recovery-code sign-in doesn't check lockout (found in step 5); a locked account can't use one.
        if (await users.IsLockedOutAsync(user))
        {
            return RedirectToPage("./Lockout");
        }

        var code = Input.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal);

        // Each recovery code works once.
        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync(code);

        if (result.Succeeded)
        {
            return LocalRedirect(ReturnUrls.Safe(Url, returnUrl));
        }

        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }

        // Identity doesn't count a wrong recovery code; count it here, so it shares the 5-attempt lockout with passwords
        // and authenticator codes (decision H16 B).
        await users.AccessFailedAsync(user);
        if (await users.IsLockedOutAsync(user))
        {
            return RedirectToPage("./Lockout");
        }

        ModelState.AddModelError(nameof(Input) + "." + nameof(InputModel.RecoveryCode), "That recovery code isn't valid.");
        return Page();
    }

    public sealed class InputModel
    {
        [Required]
        [StringLength(20)]
        [DataType(DataType.Text)]
        [Display(Name = "Recovery code")]
        public string RecoveryCode { get; set; } = string.Empty;
    }
}
