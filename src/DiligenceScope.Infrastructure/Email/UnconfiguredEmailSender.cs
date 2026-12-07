using DiligenceScope.Core.Email;

namespace DiligenceScope.Infrastructure.Email;

/// <summary>
/// Used outside Development until a real email service is chosen (a human call, with deployment). Fails loudly
/// rather than pretending an email was sent (decision N38).
/// </summary>
internal sealed class UnconfiguredEmailSender : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No email sender is configured for this environment.");
}
