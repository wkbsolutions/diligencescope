namespace DiligenceScope.Infrastructure.Persistence;

/// <summary>Names of the EF Core named query filters.</summary>
public static class QueryFilterNames
{
    public const string Tenant = "Tenant";

    public const string SoftDelete = "SoftDelete";

    /// <summary>Rows owned by a user rather than a tenant: only the signed-in user's own.</summary>
    public const string User = "User";
}
