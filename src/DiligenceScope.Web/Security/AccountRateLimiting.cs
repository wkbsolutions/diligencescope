using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace DiligenceScope.Web.Security;

/// <summary>Per-client-IP limits on the account POSTs (decision N16). Values can be changed in configuration.</summary>
public sealed class AccountRateLimitOptions
{
    public const string SectionName = "RateLimits:Account";

    public FixedWindow SignIn { get; set; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    public FixedWindow Register { get; set; } = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) };

    public FixedWindow AccountEmail { get; set; } = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) };

    public FixedWindow ResetPassword { get; set; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) };

    public sealed class FixedWindow
    {
        public int PermitLimit { get; set; }

        public TimeSpan Window { get; set; }
    }
}

/// <summary>
/// One global limiter: POSTs to the account pages below are counted per policy and client IP; everything else is
/// unlimited. The page is identified from the routed endpoint, not the raw URL, so case or trailing-slash variants of
/// a path can't get around it. Over the limit: HTTP 429.
/// </summary>
public static class AccountRateLimiting
{
    // Page → policy. Pages with the same policy share one count per client (e.g. the three sign-in steps).
    private static readonly Dictionary<string, string> PagePolicies = new(StringComparer.Ordinal)
    {
        ["/Account/Login"] = nameof(AccountRateLimitOptions.SignIn),
        ["/Account/LoginWith2fa"] = nameof(AccountRateLimitOptions.SignIn),
        ["/Account/LoginWithRecoveryCode"] = nameof(AccountRateLimitOptions.SignIn),
        ["/Account/Register"] = nameof(AccountRateLimitOptions.Register),
        ["/Account/ForgotPassword"] = nameof(AccountRateLimitOptions.AccountEmail),
        ["/Account/ResendEmailConfirmation"] = nameof(AccountRateLimitOptions.AccountEmail),
        ["/Account/ResetPassword"] = nameof(AccountRateLimitOptions.ResetPassword),
    };

    /// <summary>The pages with a POST limit, for tests and review.</summary>
    public static IReadOnlyCollection<string> LimitedPages => PagePolicies.Keys;

    private static AccountRateLimitOptions.FixedWindow WindowFor(string policy, AccountRateLimitOptions limits) =>
        policy switch
        {
            nameof(AccountRateLimitOptions.SignIn) => limits.SignIn,
            nameof(AccountRateLimitOptions.Register) => limits.Register,
            nameof(AccountRateLimitOptions.AccountEmail) => limits.AccountEmail,
            nameof(AccountRateLimitOptions.ResetPassword) => limits.ResetPassword,
            _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown rate-limit policy."),
        };

    public static IServiceCollection AddAccountRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AccountRateLimitOptions>(configuration.GetSection(AccountRateLimitOptions.SectionName));
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<AccountRateLimitOptions>>((options, limits) =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = CreateLimiter(limits.Value);
            });
        return services;
    }

    private static PartitionedRateLimiter<HttpContext> CreateLimiter(AccountRateLimitOptions limits) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            if (!HttpMethods.IsPost(context.Request.Method)
                || context.GetEndpoint()?.Metadata.GetMetadata<PageActionDescriptor>()?.ViewEnginePath is not { } page
                || !PagePolicies.TryGetValue(page, out var policy))
            {
                return RateLimitPartition.GetNoLimiter(string.Empty);
            }

            var window = WindowFor(policy, limits);
            var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(
                $"{policy}|{client}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = window.PermitLimit,
                    Window = window.Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
        });
}
