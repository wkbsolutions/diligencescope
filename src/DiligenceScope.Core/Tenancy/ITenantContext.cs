namespace DiligenceScope.Core.Tenancy;

/// <summary>
/// The signed-in user and active Organization for the current request (ADR 0002). Read-only here: only the
/// infrastructure layer can set the values, and only after checking them. A null <see cref="OrgId"/> means "no
/// tenant", and every tenant query then returns nothing (fail closed).
/// </summary>
public interface ITenantContext
{
    Guid? UserId { get; }

    Guid? OrgId { get; }

    /// <summary>True while registration is creating a new Organization (ADR 0002, section 5).</summary>
    bool IsBootstrapping { get; }
}
