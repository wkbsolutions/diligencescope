using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Web.Ui;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;

namespace DiligenceScope.Web.Pages.Account.Manage;

/// <summary>
/// Authenticator setup. The QR code is a PNG made on the server from the user's own saved key, served by
/// <c>?handler=QrCode</c> with no caching. The key is also shown as text for manual entry.
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EnableAuthenticatorModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IAccountAuditor auditor) : PageModel
{
    private const string Issuer = "DiligenceScope";

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string SharedKey { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        await LoadSharedKeyAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnGetQrCodeAsync()
    {
        if (await users.GetUserAsync(User) is not { } user
            || await users.GetAuthenticatorKeyAsync(user) is not { Length: > 0 } key)
        {
            return NotFound();
        }

        var uri = AuthenticatorUri(user.Email!, key);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(data);
        return File(qrCode.GetGraphic(5), "image/png");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            await LoadSharedKeyAsync(user);
            return Page();
        }

        var code = Input.Code.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        var valid = await users.VerifyTwoFactorTokenAsync(
            user, users.Options.Tokens.AuthenticatorTokenProvider, code);
        if (!valid)
        {
            ModelState.AddModelError(nameof(Input) + "." + nameof(InputModel.Code), "That code isn't valid. Try the current one.");
            await LoadSharedKeyAsync(user);
            return Page();
        }

        // Turning two-factor on, and the first recovery codes, commit together with their events.
        var codes = await auditor.RunAsync<string[]?>(
            async events =>
            {
                await users.SetTwoFactorEnabledAsync(user, true);
                await events.RecordAsync(user.Id, AuditActions.TwoFactorEnabled);

                if (await users.CountRecoveryCodesAsync(user) != 0)
                {
                    return null;
                }

                var generated = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, ShowRecoveryCodesModel.CodeCount);
                await events.RecordAsync(user.Id, AuditActions.RecoveryCodesGenerated);
                return generated?.ToArray() ?? [];
            },
            HttpContext.RequestAborted);
        await signInManager.RefreshSignInAsync(user); // the security stamp changed

        if (codes is not null)
        {
            TempData[ShowRecoveryCodesModel.TempDataKey] = codes;
            return RedirectToPage("./ShowRecoveryCodes");
        }

        TempData.SetAlert(AlertKind.Success, "Your authenticator app is set up.");
        return RedirectToPage("./TwoFactor");
    }

    private async Task LoadSharedKeyAsync(ApplicationUser user)
    {
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            await signInManager.RefreshSignInAsync(user); // the security stamp changed
            key = await users.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        }

        SharedKey = FormatKey(key);
    }

    private static string FormatKey(string key)
    {
        var result = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            if (i > 0)
            {
                result.Append(' ');
            }

            result.Append(key.AsSpan(i, Math.Min(4, key.Length - i)));
        }

        return result.ToString().ToLower(CultureInfo.InvariantCulture);
    }

    private static string AuthenticatorUri(string email, string key) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(email)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6");

    public sealed class InputModel
    {
        [Required]
        [StringLength(7, MinimumLength = 6)]
        [DataType(DataType.Text)]
        [Display(Name = "Verification code")]
        public string Code { get; set; } = string.Empty;
    }
}
