using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Email;
using DiligenceScope.Core.Tenancy;
using DiligenceScope.Infrastructure.Auditing;
using DiligenceScope.Infrastructure.Email;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace DiligenceScope.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Name of the connection string (<c>ConnectionStrings:DiligenceScope</c>).</summary>
    public const string ConnectionStringName = "DiligenceScope";

    /// <summary>
    /// Registers persistence, tenancy and auditing. Identity itself (options, cookies, stores) is registered by the
    /// Web project's auth setup, and so is <see cref="IRequestInfo"/>, which needs the HTTP request.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        // One TenantContext per request, exposed read-only as ITenantContext and, inside this assembly, as
        // ITenantBootstrap.
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantBootstrap>(sp => sp.GetRequiredService<TenantContext>());

        // The connection string is read when a context is created, not at startup, so test hosts can override it
        // through configuration.
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured (user-secrets in Development, environment variable elsewhere).");
            options.UseNpgsql(connectionString);
        });

        services.AddScoped<IAccountAuditor, AccountAuditor>();

        services.AddScoped(sp => new OrganizationOnboarding(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<ITenantBootstrap>(),
            sp.GetRequiredService<TimeProvider>()));

        return services;
    }

    /// <summary>
    /// Registers the email sender: emails written to files in Development, a sender that refuses to
    /// send everywhere else until a real email service is chosen. Tests replace it.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IHostEnvironment environment)
    {
        services.TryAddSingleton(TimeProvider.System);
        if (environment.IsDevelopment())
        {
            services.AddSingleton<IEmailSender, DevFileEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, UnconfiguredEmailSender>();
        }

        return services;
    }
}
