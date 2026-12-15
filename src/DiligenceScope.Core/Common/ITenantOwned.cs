namespace DiligenceScope.Core.Common;

/// <summary>
/// An entity that belongs to one Organization (tenant). <see cref="OrgId"/> has no public setter: it is set only
/// by the persistence layer, from the tenant context, when the entity is first saved.
/// </summary>
public interface ITenantOwned
{
    Guid OrgId { get; }
}
