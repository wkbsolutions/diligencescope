using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace DiligenceScope.Web.Auth;

/// <summary>
/// The only list of pages that don't need a signed-in user (decision N8). Every other page falls under the fallback
/// policy. An integration test compares the app's anonymous endpoints with its own copy of this list, so adding a
/// page here also means changing that test.
/// </summary>
public static class AnonymousPages
{
    public static readonly IReadOnlyList<string> Paths =
    [
        "/Account/Login",                       // signing in
        "/Account/LoginWith2fa",                // second step of signing in
        "/Account/LoginWithRecoveryCode",       // second step, with a recovery code
        "/Account/Lockout",                     // shown after too many failed attempts
        "/Account/Register",                    // creating an account (H5)
        "/Account/RegisterConfirmation",        // "check your email"
        "/Account/ConfirmEmail",                // link from the confirmation email
        "/Account/ResendEmailConfirmation",     // new confirmation link
        "/Account/ForgotPassword",              // asking for a reset link
        "/Account/ForgotPasswordConfirmation",  // "check your email"
        "/Account/ResetPassword",               // link from the reset email
        "/Account/ResetPasswordConfirmation",   // "password changed"
        "/Error",                               // error page, shown to anyone
    ];

    public static void Configure(PageConventionCollection conventions)
    {
        foreach (var path in Paths)
        {
            conventions.AllowAnonymousToPage(path); // REVIEWED: the pages in the list above are the only anonymous pages (N8)
        }
    }
}
