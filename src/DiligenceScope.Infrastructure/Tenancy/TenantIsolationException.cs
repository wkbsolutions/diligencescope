namespace DiligenceScope.Infrastructure.Tenancy;

/// <summary>
/// Thrown when code tries to read or write outside the current tenant. Always a bug: it is never caught in
/// application code, and the request fails (ADR 0002, section 4). Messages name the entity type and state but never
/// IDs or data.
/// </summary>
public sealed class TenantIsolationException(string message) : InvalidOperationException(message);
