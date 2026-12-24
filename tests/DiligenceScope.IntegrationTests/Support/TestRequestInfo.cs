using DiligenceScope.Core.Auditing;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>A fixed client IP for contexts the tests build themselves (from the documentation range, RFC 5737).</summary>
public sealed class TestRequestInfo(string? ipAddress = TestRequestInfo.ClientIp) : IRequestInfo
{
    public const string ClientIp = "203.0.113.10";

    public string? IpAddress => ipAddress;
}
