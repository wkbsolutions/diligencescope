namespace DiligenceScope.Core.Auditing;

/// <summary>
/// An entity that is inserted and never changed or deleted. The persistence layer refuses to save a modified or
/// deleted one; the entities have no setters.
/// </summary>
public interface IAppendOnly;
