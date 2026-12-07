using System.Globalization;
using System.Text;
using DiligenceScope.Core.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DiligenceScope.Infrastructure.Email;

/// <summary>
/// Development only: writes each email to a <c>.eml</c> file instead of sending it, so confirmation and reset links
/// can be opened locally. The log line has a masked recipient and the file path, never the body, which holds tokens
/// (decision H4, CLAUDE.md section 5).
/// </summary>
internal sealed partial class DevFileEmailSender(
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DevFileEmailSender> logger) : IEmailSender
{
    /// <summary>Configuration key for the folder; the default is outside the repo.</summary>
    public const string FolderKey = "Email:DevFolder";

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var folder = configuration[FolderKey] is { Length: > 0 } configured
            ? configured
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DiligenceScope",
                "dev-email");
        Directory.CreateDirectory(folder);

        var now = timeProvider.GetUtcNow();
        var fileName = $"{now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}.eml";
        var path = Path.Combine(folder, fileName);

        var content = new StringBuilder()
            .Append("To: ").Append(SingleLine(message.To)).Append("\r\n")
            .Append("Subject: ").Append(SingleLine(message.Subject)).Append("\r\n")
            .Append("Date: ").Append(now.ToString("r", CultureInfo.InvariantCulture)).Append("\r\n")
            .Append("Content-Type: text/plain; charset=utf-8\r\n")
            .Append("\r\n")
            .Append(message.Body)
            .ToString();
        // No byte-order mark: it would sit in front of the first header and confuse mail clients.
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);

        var recipient = MaskAddress(message.To);
        LogEmailWritten(logger, recipient, path);
    }

    /// <summary>Keeps the first character of the local part: <c>a***@example.com</c>.</summary>
    internal static string MaskAddress(string address)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        return at <= 0 ? "***" : string.Concat(address.AsSpan(0, 1), "***", address.AsSpan(at));
    }

    // Header values come from our code or a validated form field; CR/LF are removed anyway so a value can't add headers.
    private static string SingleLine(string value) => value.Replace("\r", string.Empty, StringComparison.Ordinal)
        .Replace("\n", string.Empty, StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Development email to {Recipient} written to {Path}")]
    private static partial void LogEmailWritten(ILogger logger, string recipient, string path);
}
