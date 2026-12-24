using DiligenceScope.Core.Common;

namespace DiligenceScope.Core.Auditing;

/// <summary>
/// Something that happened to a person's account: sign-in, two-factor, recovery codes, password, email confirmation.
/// Owned by the user, not by an organization, because a user in several organizations signs in once. Append-only;
/// kept for 12 months.
/// </summary>
public sealed class AccountSecurityEvent : IAppendOnly
{
    public const int IpAddressMaxLength = AuditGuard.IpAddressMaxLength;

    public AccountSecurityEvent(Guid userId, string action, DateTimeOffset timestampUtc, string? ipAddress)
    {
        UserId = Guard.NotEmpty(userId, nameof(userId));
        Action = AuditGuard.Action(action, AuditActions.Account, nameof(action));
        TimestampUtc = Guard.Utc(timestampUtc, nameof(timestampUtc));
        IpAddress = AuditGuard.IpAddress(ipAddress, nameof(ipAddress));
    }

    public Guid Id { get; } = Guid.CreateVersion7();

    public Guid UserId { get; }

    public string Action { get; }

    public DateTimeOffset TimestampUtc { get; }

    public string? IpAddress { get; }
}
