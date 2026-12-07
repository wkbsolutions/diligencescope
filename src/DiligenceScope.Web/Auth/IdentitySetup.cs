using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace DiligenceScope.Web.Auth;

/// <summary>ASP.NET Core Identity, cookies and the default authorization policy (CLAUDE.md section 5).</summary>
public static class IdentitySetup
{
    public static IServiceCollection AddAppIdentity(this IServiceCollection services)
    {
        services
            .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.SignIn.RequireConfirmedAccount = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.User.RequireUniqueEmail = true;

                // Decision N15: at least 12 characters, Identity's default complexity rules.
                options.Password.RequiredLength = 12;

                // Decision N15: 5 failed attempts (password or 2FA code) lock the account for 15 minutes.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

        // Decision H14 C: a password change or authenticator reset signs out other browsers within 5 minutes.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = SessionLifetime.StampCheckInterval);

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;

            // Decision H14 C: 8 hours without use, unless "Remember me" (see SessionLifetime).
            options.ExpireTimeSpan = SessionLifetime.IdleTimeout;
            options.SlidingExpiration = true;
            SessionLifetime.Attach(options.Events);
        });

        // Decision H13 B: "Remember this browser" skips the 2FA step for 14 days.
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, options =>
        {
            options.ExpireTimeSpan = SessionLifetime.RememberBrowserLifetime;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always);
        services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

        // Every page needs a signed-in user unless it is in AnonymousPages (CLAUDE.md section 5, decision N8).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddScoped<AccountEmails>();
        return services;
    }
}
