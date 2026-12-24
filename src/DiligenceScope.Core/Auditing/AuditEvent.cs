using DiligenceScope.Core.Common;

namespace DiligenceScope.Core.Auditing;

/// <summary>
/// Something that happened inside an organization (tenant-owned, append-only). Saved in the same transaction as the
/// change it records. Kept for the life of the organization.
/// </summary>
public sealed class AuditEvent : ITenantOwned, IAppendOnly
{
    public const int EntityTypeMaxLength = 100;

    public const int IpAddressMaxLength = AuditGuard.IpAddressMaxLength;

    public AuditEvent(
        Guid userId,
        string action,
        string entityType,
        Guid entityId,
        DateTimeOffset timestampUtc,
        string? ipAddress)
    {
        UserId = Guard.NotEmpty(userId, nameof(userId));
        Action = AuditGuard.Action(action, AuditActions.Organization, nameof(action));
        EntityType = Guard.RequiredText(entityType, 1, EntityTypeMaxLength, nameof(entityType));
        EntityId = Guard.NotEmpty(entityId, nameof(entityId));
        TimestampUtc = Guard.Utc(timestampUtc, nameof(timestampUtc));
        IpAddress = AuditGuard.IpAddress(ipAddress, nameof(ipAddress));
    }

    public Guid Id { get; } = Guid.CreateVersion7();

    public Guid OrgId { get; }

    public Guid UserId { get; }

    public string Action { get; }

    public string EntityType { get; }

    public Guid EntityId { get; }

    public DateTimeOffset TimestampUtc { get; }

    public string? IpAddress { get; }
}
