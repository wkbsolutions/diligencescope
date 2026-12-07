using System.Text;
using DiligenceScope.Core.Email;
using DiligenceScope.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace DiligenceScope.Web.Auth;

/// <summary>
/// The account emails: confirmation, password reset, and the "someone tried to register" notice (decision H12 B).
/// Links are built from <c>App:PublicBaseUrl</c>; only in Development and Testing may they fall back to the
/// request's host, because a forged Host header must never end up in an emailed link (decision N39).
/// </summary>
public sealed class AccountEmails(
    UserManager<ApplicationUser> users,
    IEmailSender sender,
    LinkGenerator links,
    IConfiguration configuration,
    IHostEnvironment environment,
    IHttpContextAccessor httpContextAccessor)
{
    public const string PublicBaseUrlKey = "App:PublicBaseUrl";

    public async Task SendConfirmationAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = PageUrl("/Account/ConfirmEmail", new { userId = user.Id, code = Encode(token) });
        await sender.SendAsync(
            new EmailMessage(
                user.Email!,
                "Confirm your DiligenceScope account",
                $"""
                Welcome to DiligenceScope.

                Confirm your email address to finish creating your account:
                {link}

                If you didn't create an account, you can ignore this email.
                """),
            cancellationToken);
    }

    public async Task SendPasswordResetAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = PageUrl("/Account/ResetPassword", new { code = Encode(token) });
        await sender.SendAsync(
            new EmailMessage(
                user.Email!,
                "Reset your DiligenceScope password",
                $"""
                Someone asked to reset the password for this DiligenceScope account.

                To choose a new password, open this link:
                {link}

                If it wasn't you, you can ignore this email; your password hasn't changed.
                """),
            cancellationToken);
    }

    /// <summary>Sent instead of an on-screen error when someone registers with an existing address (H12 B).</summary>
    public Task SendRegistrationAttemptAsync(string email, CancellationToken cancellationToken) =>
        sender.SendAsync(
            new EmailMessage(
                email,
                "Someone tried to create a DiligenceScope account with your email",
                $"""
                Someone tried to create a DiligenceScope account with this email address, which already has one.

                If it was you, sign in:
                {PageUrl("/Account/Login", null)}

                Forgot your password? Reset it:
                {PageUrl("/Account/ForgotPassword", null)}

                Never confirmed your account? Get a new confirmation link:
                {PageUrl("/Account/ResendEmailConfirmation", null)}

                If it wasn't you, you can ignore this email. No new account was created.
                """),
            cancellationToken);

    /// <summary>Decodes a token from an emailed link; null if it isn't valid Base64Url.</summary>
    public static string? DecodeToken(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private string PageUrl(string page, object? values)
    {
        var path = links.GetPathByPage(page, handler: null, values)
            ?? throw new InvalidOperationException($"No route for page {page}.");

        if (configuration[PublicBaseUrlKey] is { Length: > 0 } baseUrl)
        {
            return baseUrl.TrimEnd('/') + path;
        }

        if (!environment.IsDevelopmentOrTesting())
        {
            throw new InvalidOperationException($"'{PublicBaseUrlKey}' must be configured outside Development.");
        }

        var request = (httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("Account emails are sent during a request.")).Request;
        return $"{request.Scheme}://{request.Host}{request.PathBase}{path}";
    }
}
