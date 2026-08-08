namespace GloryCafe.Application.Common.Logging;

/// <summary>
/// Single place that decides how customer data is written to logs.
/// Application logs are shipped, aggregated and retained — an address
/// logged once at Error outlives the request by months. (GC-007 · S8)
/// </summary>
public static class Redact
{
    /// <summary>
    /// Keeps enough of an address to tell one record from another
    /// ("j***@gmail.com") without identifying the customer. Anything
    /// unparseable is masked entirely rather than leaked by fallback.
    /// </summary>
    public static string Email(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
            return "(none)";

        var at = address.IndexOf('@');
        if (at <= 0)
            return "***";

        return $"{address[0]}***{address[at..]}";
    }
}
