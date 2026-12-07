using Microsoft.AspNetCore.DataProtection;

namespace DiligenceScope.Web.Security;

/// <summary>
/// Data Protection keys protect the auth cookies and Identity tokens (decision N18). The key folder comes from
/// <c>DataProtection:KeysPath</c> (environment variable <c>DataProtection__KeysPath</c>), so IIS and later Azure can keep
/// keys across restarts and redeploys. The application name is fixed, so moving the publish folder keeps the key ring.
/// </summary>
public static class DataProtectionSetup
{
    public const string KeysPathKey = "DataProtection:KeysPath";
    public const string ApplicationName = "DiligenceScope";

    // Reads configuration before the host is built; tests override it with an environment variable (CLAUDE.md 7c).
    public static IServiceCollection AddAppDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var builder = services.AddDataProtection().SetApplicationName(ApplicationName);

        if (configuration[KeysPathKey] is { Length: > 0 } keysPath)
        {
            builder.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }
        else if (environment.IsProduction())
        {
            throw new InvalidOperationException(
                $"'{KeysPathKey}' must be set in Production, or every restart signs all users out.");
        }

        return services;
    }
}
