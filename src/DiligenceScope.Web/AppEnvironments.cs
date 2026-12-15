namespace DiligenceScope.Web;

/// <summary>Environment names beyond the built-in Development / Staging / Production.</summary>
public static class AppEnvironments
{
    /// <summary>Used by the integration and E2E test hosts.</summary>
    public const string Testing = "Testing";

    /// <summary>Development or Testing: DI validation on, request-based email links allowed.</summary>
    public static bool IsDevelopmentOrTesting(this IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment(Testing);
}
