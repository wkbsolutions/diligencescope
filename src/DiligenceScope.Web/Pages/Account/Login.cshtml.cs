using System.ComponentModel.DataAnnotations;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace DiligenceScope.Web.Pages.Account;

[SignedOutOnly]
public sealed class LoginModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users,
    AuditedSignIn audited) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ReturnUrl { get; private set; }

    public void OnGet(string? returnUrl = null) => ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
        {
            return Page();
        }

        // The same lookup PasswordSignInAsync(string, ...) does (the user name is the email address), done here so the
        // event can name the user. An unknown email is not recorded: there is no account to attach it to.
        var user = await users.FindByNameAsync(Input.Email);
        var result = user is null
            ? SignInResult.Failed
            : await audited.RunAsync(
                async events =>
                {
                    // Failed passwords count towards lockout.
                    var r = await signInManager.PasswordSignInAsync(
                        user, Input.Password, Input.RememberMe, lockoutOnFailure: true);
                    await events.RecordAsync(user.Id, ActionFor(r));
                    return r;
                },
                HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            return LocalRedirect(ReturnUrls.Safe(Url, returnUrl));
        }

        if (result.RequiresTwoFactor)
        {
            return RedirectToPage("./LoginWith2fa", new { returnUrl, rememberMe = Input.RememberMe });
        }

        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }

        // Same message for a wrong password, an unknown email and an unconfirmed account, so the page doesn't reveal
        // which addresses have accounts.
        ModelState.AddModelError(string.Empty, "Invalid sign-in attempt.");
        return Page();
    }

    private static string ActionFor(SignInResult result) => result switch
    {
        { Succeeded: true } => AuditActions.SignInSucceeded,
        { RequiresTwoFactor: true } => AuditActions.SignInTwoFactorRequired,
        { IsLockedOut: true } => AuditActions.SignInLockedOut,
        { IsNotAllowed: true } => AuditActions.SignInNotAllowed,
        _ => AuditActions.SignInFailed,
    };

    public sealed class InputModel
    {
        [Required]
        [EmailAddress]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; } = string.Empty;

        // Keeps you signed in across browser restarts, for at most 7 days.
        [Display(Name = "Remember me for up to 7 days")]
        public bool RememberMe { get; set; }
    }
}
