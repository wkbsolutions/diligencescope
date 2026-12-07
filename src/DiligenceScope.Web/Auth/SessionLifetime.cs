using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace DiligenceScope.Web.Auth;

/// <summary>
/// How long a sign-in lasts (decision H14 C, to be revisited: finding F9). Without "Remember me" the cookie ends with
/// the browser and expires after <see cref="IdleTimeout"/> without use. With "Remember me" it survives browser
/// restarts for at most <see cref="RememberMeLimit"/> from sign-in, however often it is used.
/// </summary>
public static class SessionLifetime
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(8);
    public static readonly TimeSpan RememberMeLimit = TimeSpan.FromDays(7);
    public static readonly TimeSpan StampCheckInterval = TimeSpan.FromMinutes(5);

    /// <summary>Decision H13 B (to be revisited: finding F9).</summary>
    public static readonly TimeSpan RememberBrowserLifetime = TimeSpan.FromDays(14);

    /// <summary>Auth-ticket item holding the absolute end of a "Remember me" sign-in (round-trip format, UTC).</summary>
    internal const string AbsoluteExpiryItem = ".ds.remember-me-ends";

    /// <summary>
    /// Adds the "Remember me" limit to the cookie events. Identity's security-stamp check, already set on
    /// <paramref name="events"/>, still runs after it.
    /// </summary>
    public static void Attach(CookieAuthenticationEvents events)
    {
        var validateStamp = events.OnValidatePrincipal;

        events.OnSigningIn = context =>
        {
            if (context.Properties.IsPersistent)
            {
                // Set once, at the first sign-in; a refresh (password change, stamp check) keeps the original end.
                var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
                var end = ReadAbsoluteExpiry(context.Properties) ?? now.Add(RememberMeLimit);
                context.Properties.Items[AbsoluteExpiryItem] = end.ToString("O", CultureInfo.InvariantCulture);
                context.Properties.ExpiresUtc = end;
            }

            return Task.CompletedTask;
        };

        events.OnValidatePrincipal = async context =>
        {
            var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            if (ReadAbsoluteExpiry(context.Properties) is { } end && now >= end)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            await validateStamp(context);
        };
    }

    private static DateTimeOffset? ReadAbsoluteExpiry(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(AbsoluteExpiryItem, out var value)
        && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var end)
            ? end
            : null;
}
