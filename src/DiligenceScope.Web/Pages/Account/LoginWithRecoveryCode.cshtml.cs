using System.ComponentModel.DataAnnotations;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

[SignedOutOnly]
public sealed class LoginWithRecoveryCodeModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users,
    AuditedSignIn audited) : PageModel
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

        var code = Input.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal);
        var outcome = await audited.RunAsync(
            async events =>
            {
                var attempt = await TrySignInAsync(user, code);
                await events.RecordAsync(user.Id, attempt switch
                {
                    Outcome.SignedIn => AuditActions.RecoveryCodeSignInSucceeded,
                    Outcome.LockedOut => AuditActions.SignInLockedOut,
                    _ => AuditActions.RecoveryCodeSignInFailed,
                });
                return attempt;
            },
            HttpContext.RequestAborted);

        switch (outcome)
        {
            case Outcome.SignedIn:
                return LocalRedirect(ReturnUrls.Safe(Url, returnUrl));
            case Outcome.LockedOut:
                return RedirectToPage("./Lockout");
            default:
                ModelState.AddModelError(nameof(Input) + "." + nameof(InputModel.RecoveryCode), "That recovery code isn't valid.");
                return Page();
        }
    }

    private async Task<Outcome> TrySignInAsync(ApplicationUser user, string code)
    {
        // Identity's recovery-code sign-in doesn't check lockout; a locked account can't use one.
        if (await users.IsLockedOutAsync(user))
        {
            return Outcome.LockedOut;
        }

        // Each recovery code works once.
        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync(code);

        if (result.Succeeded)
        {
            return Outcome.SignedIn;
        }

        if (result.IsLockedOut)
        {
            return Outcome.LockedOut;
        }

        // Identity doesn't count a wrong recovery code; count it here, so it shares the 5-attempt lockout with passwords
        // and authenticator codes.
        await users.AccessFailedAsync(user);
        return await users.IsLockedOutAsync(user) ? Outcome.LockedOut : Outcome.Failed;
    }

    private enum Outcome
    {
        Failed,
        SignedIn,
        LockedOut,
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
