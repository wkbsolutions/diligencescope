namespace DiligenceScope.Web.Security;

/// <summary>
/// Security headers on every response, including error pages and static files (decision N17, CLAUDE.md section 5).
/// No 'unsafe-inline' anywhere: no inline script or style is allowed in the app. <c>data:</c> images are allowed for Bootstrap's
/// built-in icons (checkbox tick, close button, form icons; decision H17 A); they can't run script.
/// </summary>
public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; form-action 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'";

    public static readonly IReadOnlyDictionary<string, string> Values = new Dictionary<string, string>
    {
        ["Content-Security-Policy"] = ContentSecurityPolicy,
        ["X-Content-Type-Options"] = "nosniff",
        ["Referrer-Policy"] = "strict-origin-when-cross-origin",
        ["X-Frame-Options"] = "DENY",
        ["Cross-Origin-Opener-Policy"] = "same-origin",
        ["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()",
    };

    /// <summary>HSTS (Production only, see Program.cs): one year, no subdomains, no preload (decision N17).</summary>
    public static IServiceCollection AddAppHsts(this IServiceCollection services) =>
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = false;
            options.Preload = false;
        });

    /// <summary>
    /// Call first in the pipeline. Headers are added when the response starts, so they survive the exception
    /// handler, which clears headers before re-running the request for the error page.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            context.Response.OnStarting(
                static state =>
                {
                    var headers = ((HttpContext)state).Response.Headers;
                    foreach (var (name, value) in Values)
                    {
                        headers[name] = value;
                    }

                    return Task.CompletedTask;
                },
                context);
            return next(context);
        });
}
