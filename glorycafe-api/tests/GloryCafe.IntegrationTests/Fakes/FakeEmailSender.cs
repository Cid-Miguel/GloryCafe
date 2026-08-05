using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.IntegrationTests.Fakes;

/// <summary>
/// Collects outgoing mail instead of delivering it. No external provider is
/// contacted from the integration suite.
/// </summary>
public sealed class FakeEmailSender : IEmailSender
{
    private readonly List<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToArray();
            }
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }

        return Task.CompletedTask;
    }
}
