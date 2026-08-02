namespace GloryCafe.Infrastructure.Email;

public class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>
    /// Selects the <c>IEmailSender</c> implementation. Supported values:
    /// <c>"log"</c> (writes the email to the application log — useful
    /// for local dev without an external account) and <c>"resend"</c>
    /// (sends through the Resend HTTP API).
    /// </summary>
    public string Provider { get; set; } = "log";

    /// <summary>Resend API key. Required when Provider == "resend".</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// "Display Name &lt;address@domain&gt;" — the verified sender address.
    /// Resend's sandbox accepts <c>onboarding@resend.dev</c> without
    /// domain verification, which is enough for the demo.
    /// </summary>
    public string FromAddress { get; set; } = "Glory Cafe <onboarding@resend.dev>";
}
