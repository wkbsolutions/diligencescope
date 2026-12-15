using DiligenceScope.Core.Email;

namespace DiligenceScope.Infrastructure.Email;

/// <summary>
/// Used outside Development until a real email service is chosen as part of the deployment work. Fails loudly
/// rather than pretending an email was sent.
/// </summary>
internal sealed class UnconfiguredEmailSender : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No email sender is configured for this environment.");
}
