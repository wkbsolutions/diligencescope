using DiligenceScope.Core.Common;

namespace DiligenceScope.Core.Organizations;

/// <summary>
/// A user's membership of an Organization. Tenant-owned; may be removed outright (CLAUDE.md section 1a).
/// </summary>
public sealed class Membership : ITenantOwned
{
    public Membership(Guid userId, MembershipRole role, DateTimeOffset createdAtUtc)
    {
        UserId = Guard.NotEmpty(userId, nameof(userId));
        Role = Enum.IsDefined(role) ? role : throw new ArgumentOutOfRangeException(nameof(role));
        CreatedAtUtc = Guard.Utc(createdAtUtc, nameof(createdAtUtc));
    }

    public Guid Id { get; } = Guid.CreateVersion7();

    public Guid OrgId { get; }

    public Guid UserId { get; }

    public MembershipRole Role { get; }

    public DateTimeOffset CreatedAtUtc { get; }
}
