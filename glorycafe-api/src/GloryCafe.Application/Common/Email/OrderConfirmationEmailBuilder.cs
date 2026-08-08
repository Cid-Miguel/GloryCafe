using System.Globalization;
using System.Net;
using System.Text;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;

namespace GloryCafe.Application.Common.Email;

/// <summary>
/// Renders the order-confirmation email (subject + HTML + plain text)
/// from a fully-loaded <see cref="Order"/>. Keeping the template here
/// in Application land means the mail provider implementation stays
/// completely template-free — it only ships bytes.
/// </summary>
public class OrderConfirmationEmailBuilder
{
    private readonly IClock _clock;

    public OrderConfirmationEmailBuilder(IClock clock) => _clock = clock;

    public EmailMessage Build(Order order)
    {
        if (string.IsNullOrWhiteSpace(order.CustomerEmail))
            throw new InvalidOperationException(
                "Order has no customer email — guard at the call site.");

        var subject = $"Glory Cafe — Order #{order.DailyOrderNumber} confirmed";
        var firstName = order.CustomerFirstName.Trim();
        // Brisbane wall-clock time, not the server's. This previously used
        // ToLocalTime(), which was right only because the developer's
        // machine happens to be in Brisbane — on a UTC host every
        // confirmation would have quoted a pickup 10 hours off.
        // (GC-007 · C8)
        var pickupLocal = _clock.ToBusinessTime(order.EstimatedPickupTime);
        var pickupString = pickupLocal.ToString("dddd d MMM, h:mm tt", CultureInfo.InvariantCulture);

        return new EmailMessage(
            To: order.CustomerEmail,
            Subject: subject,
            HtmlBody: RenderHtml(order, firstName, pickupString),
            TextBody: RenderText(order, firstName, pickupString));
    }

    // ── HTML ──────────────────────────────────────────────────────────
    // Inline styles only — Gmail/Outlook strip <style> blocks. Tables
    // for layout because flexbox breaks in older Outlook. Brand
    // colours match the storefront so the email feels continuous.
    private static string RenderHtml(Order order, string firstName, string pickup)
    {
        var sb = new StringBuilder(2048);
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head>");
        sb.Append("<meta charset=\"UTF-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append("<title>Order confirmed</title></head>");
        sb.Append("<body style=\"margin:0;padding:0;background-color:#f5ebdc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#1c100b;\">");

        sb.Append("<table align=\"center\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" width=\"100%\" style=\"max-width:560px;margin:24px auto;background-color:#faf6ee;border:1px solid #e4d4ba;border-radius:16px;overflow:hidden;\">");

        // Header band
        sb.Append("<tr><td style=\"background-color:#1c100b;padding:24px;text-align:center;\">");
        sb.Append("<p style=\"margin:0;color:#f5ebdc;font-size:20px;font-weight:700;letter-spacing:0.05em;\">GLORY CAFE</p>");
        sb.Append("<p style=\"margin:4px 0 0;color:rgba(245,235,220,0.6);font-size:11px;letter-spacing:0.25em;\">SPECIALTY COFFEE · SOUTH BRISBANE</p>");
        sb.Append("</td></tr>");

        // Greeting
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "<tr><td style=\"padding:24px 24px 0;text-align:center;\"><h1 style=\"margin:0;color:#1c100b;font-size:22px;font-weight:600;\">Thanks, {0}!</h1>",
            HtmlEncode(firstName));
        sb.Append("<p style=\"margin:8px 0 0;color:#5a3a2a;font-size:14px;line-height:1.5;\">Your order is confirmed. Show this number at the counter when you collect.</p></td></tr>");

        // Daily order number (the hero)
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "<tr><td style=\"padding:16px 24px 8px;text-align:center;\"><div style=\"display:inline-block;padding:24px 40px;background:linear-gradient(135deg,rgba(199,106,79,0.12),rgba(239,227,208,1));border:2px solid rgba(199,106,79,0.3);border-radius:16px;\">" +
            "<p style=\"margin:0;color:#a8533c;font-size:11px;font-weight:600;letter-spacing:0.25em;text-transform:uppercase;\">Today's order number</p>" +
            "<p style=\"margin:4px 0 0;color:#1c100b;font-size:64px;font-weight:700;line-height:1;\">#{0}</p>" +
            "</div></td></tr>",
            order.DailyOrderNumber);

        // Pickup
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "<tr><td style=\"padding:8px 24px 16px;text-align:center;\"><p style=\"margin:0;color:#5a3a2a;font-size:13px;\"><strong style=\"color:#1c100b;\">Pickup:</strong> {0}</p></td></tr>",
            HtmlEncode(pickup));

        // Items table
        sb.Append("<tr><td style=\"padding:0 24px;\"><table cellpadding=\"0\" cellspacing=\"0\" border=\"0\" width=\"100%\" style=\"border-top:1px solid #e4d4ba;\">");
        foreach (var item in order.Items)
        {
            var lineTotal = item.UnitPrice * item.Quantity;
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<tr><td style=\"padding:12px 0;border-bottom:1px solid #e4d4ba;\">" +
                "<p style=\"margin:0;color:#1c100b;font-size:14px;font-weight:600;\">{0} × {1}</p>" +
                "<p style=\"margin:2px 0 0;color:#5a3a2a;font-size:12px;\">${2:F2} each</p>" +
                "</td>" +
                "<td style=\"padding:12px 0;border-bottom:1px solid #e4d4ba;text-align:right;color:#1c100b;font-size:14px;font-weight:600;\">${3:F2}</td></tr>",
                HtmlEncode(item.ProductNameSnapshot), item.Quantity, item.UnitPrice, lineTotal);
        }
        sb.Append("</table></td></tr>");

        // Total
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "<tr><td style=\"padding:16px 24px;\"><table cellpadding=\"0\" cellspacing=\"0\" border=\"0\" width=\"100%\"><tr>" +
            "<td style=\"color:#5a3a2a;font-size:14px;\">Total</td>" +
            "<td style=\"color:#1c100b;font-size:20px;font-weight:700;text-align:right;\">${0:F2}</td>" +
            "</tr></table></td></tr>",
            order.TotalAmount);

        // Payment-pending notice
        sb.Append("<tr><td style=\"padding:0 24px 16px;\"><div style=\"padding:12px 16px;background-color:rgba(199,106,79,0.08);border:1px solid rgba(199,106,79,0.2);border-radius:8px;\">" +
            "<p style=\"margin:0;color:#1c100b;font-size:13px;font-weight:600;\">Payment pending</p>" +
            "<p style=\"margin:4px 0 0;color:#5a3a2a;font-size:12px;line-height:1.5;\">Online payment is being added soon. Please pay at the counter when you collect your order.</p>" +
            "</div></td></tr>");

        // Footer
        sb.Append("<tr><td style=\"padding:16px 24px 24px;text-align:center;border-top:1px solid #e4d4ba;\">");
        sb.Append("<p style=\"margin:0;color:#5a3a2a;font-size:12px;\">56 Peel St, South Brisbane, QLD</p>");
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "<p style=\"margin:4px 0 0;color:rgba(90,58,42,0.7);font-size:11px;\">Reference #{0}</p></td></tr>",
            order.Id);

        sb.Append("</table></body></html>");
        return sb.ToString();
    }

    // ── Plain-text fallback ──────────────────────────────────────────
    private static string RenderText(Order order, string firstName, string pickup)
    {
        var sb = new StringBuilder(512);
        sb.AppendLine($"Glory Cafe — Order #{order.DailyOrderNumber} confirmed");
        sb.AppendLine();
        sb.AppendLine($"Thanks, {firstName}! Your order is confirmed.");
        sb.AppendLine($"Show #{order.DailyOrderNumber} at the counter when you collect.");
        sb.AppendLine();
        sb.AppendLine($"Pickup: {pickup}");
        sb.AppendLine();
        sb.AppendLine("Items:");
        foreach (var item in order.Items)
        {
            var lineTotal = item.UnitPrice * item.Quantity;
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "  - {0} x{1}  ${2:F2}",
                item.ProductNameSnapshot, item.Quantity, lineTotal));
        }
        sb.AppendLine();
        sb.Append(string.Format(
            CultureInfo.InvariantCulture,
            "Total: ${0:F2}",
            order.TotalAmount));
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine("Payment pending — please pay at the counter when you collect.");
        sb.AppendLine();
        sb.AppendLine("56 Peel St, South Brisbane, QLD");
        sb.AppendLine($"Reference #{order.Id}");
        return sb.ToString();
    }

    private static string HtmlEncode(string value) => WebUtility.HtmlEncode(value);
}
