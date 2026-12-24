using System.ComponentModel.DataAnnotations;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DiligenceScope.Web.Pages.Account;

[SignedOutOnly]
public sealed class LoginWith2faModel(SignInManager<ApplicationUser> signInManager, AuditedSignIn audited) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool RememberMe { get; private set; }

    public string? ReturnUrl { get; private set; }

    public async Task<IActionResult> OnGetAsync(bool rememberMe, string? returnUrl = null)
    {
        // Only reachable after a correct password: Identity keeps that user in a short-lived two-factor cookie.
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            return RedirectToPage("./Login", new { returnUrl });
        }

        RememberMe = rememberMe;
        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(bool rememberMe, string? returnUrl = null)
    {
        RememberMe = rememberMe;
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { } user)
        {
            return RedirectToPage("./Login", new { returnUrl });
        }

        var code = Input.TwoFactorCode.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);

        var result = await audited.RunAsync(
            async events =>
            {
                // Failed codes count towards lockout.
                var r = await signInManager.TwoFactorAuthenticatorSignInAsync(code, rememberMe, Input.RememberBrowser);
                await events.RecordAsync(user.Id, r switch
                {
                    { Succeeded: true } => AuditActions.TwoFactorSignInSucceeded,
                    { IsLockedOut: true } => AuditActions.SignInLockedOut,
                    _ => AuditActions.TwoFactorSignInFailed,
                });
                return r;
            },
            HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            return LocalRedirect(ReturnUrls.Safe(Url, returnUrl));
        }

        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }

        ModelState.AddModelError(nameof(Input) + "." + nameof(InputModel.TwoFactorCode), "That code isn't valid.");
        return Page();
    }

    public sealed class InputModel
    {
        [Required]
        [StringLength(7, MinimumLength = 6)]
        [DataType(DataType.Text)]
        [Display(Name = "Authenticator code")]
        public string TwoFactorCode { get; set; } = string.Empty;

        [Display(Name = "Remember this browser for 14 days")]
        public bool RememberBrowser { get; set; }
    }
}
