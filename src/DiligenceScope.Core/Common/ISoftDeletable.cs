namespace DiligenceScope.Core.Common;

/// <summary>
/// An entity that is never hard-deleted (CLAUDE.md section 1a). The persistence layer turns a delete into an update
/// of these properties, and a query filter hides deleted rows.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }

    DateTimeOffset? DeletedAtUtc { get; }

    Guid? DeletedByUserId { get; }
}
