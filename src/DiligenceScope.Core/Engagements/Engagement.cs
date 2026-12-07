using DiligenceScope.Core.Common;

namespace DiligenceScope.Core.Engagements;

/// <summary>
/// An advisory engagement for a client. Day 1 keeps only what the tenancy and soft-delete tests need
/// (issue #1); status, dates and members come with the engagements issue.
/// </summary>
public sealed class Engagement : ITenantOwned, ISoftDeletable
{
    public const int ClientNameMinLength = 1;
    public const int ClientNameMaxLength = 200;

    public Engagement(string clientName)
    {
        ClientName = Guard.RequiredText(clientName, ClientNameMinLength, ClientNameMaxLength, nameof(clientName));
    }

    public Guid Id { get; } = Guid.CreateVersion7();

    public Guid OrgId { get; }

    public string ClientName { get; }

    public bool IsDeleted { get; }

    public DateTimeOffset? DeletedAtUtc { get; }

    public Guid? DeletedByUserId { get; }
}
