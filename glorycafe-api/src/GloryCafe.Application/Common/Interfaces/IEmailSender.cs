namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// Sends a single transactional email. Implementations live in the
/// Infrastructure layer so the Application code never imports a
/// vendor SDK directly.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Plain DTO for an outgoing email. Always include a text fallback —
/// some clients render plain text only, and spam filters score
/// HTML-only mail more harshly.
/// </summary>
public record EmailMessage(
    string To,
    string Subject,
    string HtmlBody,
    string TextBody);
