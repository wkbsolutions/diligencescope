using DiligenceScope.Core.Common;

namespace DiligenceScope.Core.Organizations;

/// <summary>
/// An advisory firm: the tenant. It has no OrgId of its own (its <see cref="Id"/> is the tenant ID), so it is not
/// <see cref="ITenantOwned"/>; the persistence layer guards its writes separately (ADR 0002, section 4).
/// </summary>
public sealed class Organization
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 200;

    public Organization(string name, DateTimeOffset createdAtUtc)
    {
        Name = Guard.RequiredText(name, NameMinLength, NameMaxLength, nameof(name));
        CreatedAtUtc = Guard.Utc(createdAtUtc, nameof(createdAtUtc));
    }

    public Guid Id { get; } = Guid.CreateVersion7();

    public string Name { get; }

    public DateTimeOffset CreatedAtUtc { get; }
}
