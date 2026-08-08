using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Logging;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Infrastructure.Email;

/// <summary>
/// No-op sender used when <c>Email:Provider</c> is anything other than
/// a real provider. Writes the rendered email to the application log
/// so a developer can verify the template without configuring an
/// account.
/// </summary>
public class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        // Information carries neither the body nor the raw recipient: both
        // are customer PII, and this is the DEFAULT provider — a
        // misconfigured production deploy would otherwise write customer
        // names, order contents and email addresses straight into the
        // application log. (GC-007 · S8)
        _logger.LogInformation(
            "Email (logging mode) — to {Recipient} | subject: {Subject} | {BodyLength} chars",
            Redact.Email(message.To),
            message.Subject,
            message.TextBody.Length);

        // Debug keeps the real address and body: it is off by default and
        // must be turned on deliberately, and a developer verifying the
        // template needs the actual rendered output. This is the one place
        // customer data is written verbatim, and it is opt-in.
        _logger.LogDebug(
            "Email (logging mode) — recipient: {To}\n{Text}",
            message.To,
            message.TextBody);

        return Task.CompletedTask;
    }
}
