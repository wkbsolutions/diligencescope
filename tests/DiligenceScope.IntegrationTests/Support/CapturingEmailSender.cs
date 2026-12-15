using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using DiligenceScope.Core.Email;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>Keeps every email the app sends, so tests can read links and tokens from them.</summary>
public sealed partial class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public IReadOnlyList<EmailMessage> Messages => [.. _messages];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address) =>
        [.. _messages.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase))];

    /// <summary>The first link in the latest email to <paramref name="address"/> whose path starts with the given page.</summary>
    public Uri LinkTo(string address, string pagePath)
    {
        var message = To(address).LastOrDefault(m => m.Body.Contains(pagePath, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No email to {address} with a link to {pagePath}.");
        var link = LinkPattern().Matches(message.Body)
            .Select(m => new Uri(m.Value))
            .First(uri => uri.AbsolutePath.StartsWith(pagePath, StringComparison.Ordinal));
        return link;
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkPattern();
}
