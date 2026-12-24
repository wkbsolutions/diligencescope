using DiligenceScope.Core.Auditing;

namespace DiligenceScope.Web.Auditing;

/// <summary>
/// The client IP for audit rows: the connection's remote address, the same value the rate limiter partitions on.
/// Behind a reverse proxy this is the proxy's address until forwarded headers are configured with the deployment.
/// </summary>
public sealed class RequestInfo(IHttpContextAccessor httpContextAccessor) : IRequestInfo
{
    public string? IpAddress => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
