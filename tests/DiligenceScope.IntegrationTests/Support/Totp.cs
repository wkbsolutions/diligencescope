using System.Buffers.Binary;
using System.Security.Cryptography;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// Computes authenticator codes (RFC 6238: SHA-1, 30-second steps, 6 digits) from the key the setup page shows, the
/// way a phone app would, independently of Identity's own code.
/// </summary>
public static class Totp
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Code(string displayedKey, DateTimeOffset at)
    {
        var key = DecodeBase32(displayedKey.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant());
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, at.ToUnixTimeSeconds() / 30);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counter, hash); // RFC 6238 authenticator codes are defined with HMAC-SHA1
        var offset = hash[^1] & 0x0f;
        var value = (BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7fffffff) % 1_000_000;
        return value.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] DecodeBase32(string text)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text.TrimEnd('='))
        {
            buffer = (buffer << 5) | Base32Alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
                buffer &= (1 << bits) - 1;
            }
        }

        return [.. bytes];
    }
}
