using System.Net;

namespace DiligenceScope.Core.Auditing;

/// <summary>Argument checks shared by the two audit entities.</summary>
internal static class AuditGuard
{
    /// <summary>
    /// Room for any address in canonical form: the longest, eight IPv6 groups with a scope id, is 50 characters.
    /// </summary>
    public const int IpAddressMaxLength = 64;

    public static string Action(string? action, IReadOnlySet<string> allowed, string paramName) =>
        action is not null && allowed.Contains(action)
            ? action
            : throw new ArgumentException("Must be one of the fixed audit actions.", paramName);

    /// <summary>
    /// Null (no request) or an IP address, stored in canonical form, so the column never holds other text and every
    /// value fits it.
    /// </summary>
    public static string? IpAddress(string? ipAddress, string paramName)
    {
        if (ipAddress is null)
        {
            return null;
        }

        return IPAddress.TryParse(ipAddress, out var parsed)
            ? parsed.ToString()
            : throw new ArgumentException("Must be an IP address.", paramName);
    }
}
