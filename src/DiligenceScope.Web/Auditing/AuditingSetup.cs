using DiligenceScope.Core.Auditing;

namespace DiligenceScope.Web.Auditing;

public static class AuditingSetup
{
    /// <summary>The request-side parts of auditing; the auditor itself is registered with the infrastructure.</summary>
    public static IServiceCollection AddRequestAuditing(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IRequestInfo, RequestInfo>();
        services.AddScoped<AuditedSignIn>();
        return services;
    }
}
