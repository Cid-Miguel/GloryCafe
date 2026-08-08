using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GloryCafe.Infrastructure.Email;

/// <summary>
/// Sends transactional email through Resend's HTTP API. Registered as
/// a typed HttpClient so connection pooling and retry policies can be
/// added later from a single place.
/// </summary>
public class ResendEmailSender : IEmailSender
{
    private const string EndpointUrl = "https://api.resend.com/emails";

    // Resend's API uses lowercase JSON property names — the built-in
    // PostAsJsonAsync defaults to PascalCase and would 422 every call.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly EmailSettings _settings;
    private readonly ILogger<ResendEmailSender> _logger;

    public ResendEmailSender(
        HttpClient http,
        IOptions<EmailSettings> settings,
        ILogger<ResendEmailSender> logger)
    {
        _http = http;
        _settings = settings.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
            throw new InvalidOperationException(
                "Email:ApiKey is missing. Either provide it via User Secrets / env var, " +
                "or switch Email:Provider to \"log\" while testing locally.");

        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var payload = new ResendPayload(
            From: _settings.FromAddress,
            To: new[] { message.To },
            Subject: message.Subject,
            Html: message.HtmlBody,
            Text: message.TextBody);

        using var response = await _http.PostAsJsonAsync(EndpointUrl, payload, JsonOptions, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // The body is logged here once, at Error, because diagnosing a
            // provider rejection needs it. It is deliberately kept OUT of
            // the exception message: that exception is caught and logged
            // again by CreateOrderCommandHandler, where the recipient is
            // masked — echoing the body there would leak the address back
            // into the very line that masks it. (GC-007 · S8)
            _logger.LogError(
                "Resend rejected the message (status {Status}): {Body}",
                (int)response.StatusCode,
                body);
            throw new InvalidOperationException(
                $"Resend API returned {(int)response.StatusCode}.");
        }
    }

    // The wire format Resend expects. Property names are lowercase
    // because Resend's API is camelCase / lowercase friendly.
    private record ResendPayload(
        string From,
        string[] To,
        string Subject,
        string Html,
        string Text);
}
