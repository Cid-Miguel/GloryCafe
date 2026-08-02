using GloryCafe.Application.Common.Interfaces;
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
        _logger.LogInformation(
            "Email (logging mode) — to {To} | subject: {Subject}\n{Text}",
            message.To,
            message.Subject,
            message.TextBody);
        return Task.CompletedTask;
    }
}
