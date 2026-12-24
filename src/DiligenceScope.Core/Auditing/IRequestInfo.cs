namespace DiligenceScope.Core.Auditing;

/// <summary>What audit rows record about the current request.</summary>
public interface IRequestInfo
{
    /// <summary>The client's IP address, or null outside a request.</summary>
    string? IpAddress { get; }
}
