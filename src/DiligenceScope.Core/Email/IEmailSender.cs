namespace DiligenceScope.Core.Email;

/// <summary>Sends an email. Which implementation is used depends on the environment (decision H4, N38).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>A plain-text email.</summary>
/// <param name="To">Recipient address.</param>
/// <param name="Subject">Subject line.</param>
/// <param name="Body">Plain-text body. May contain links with tokens, so it is never logged.</param>
public sealed record EmailMessage(string To, string Subject, string Body);
