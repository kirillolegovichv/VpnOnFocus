namespace VpnOnFocus;

internal static class SiteRules
{
    public static string? ReadDomain(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
            return null;

        var value = address.Trim();
        if (value.Contains('\\'))
            return null;

        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        var hostEnd = value.IndexOfAny(['/', '?', '#']);
        if (scheme < 0 || (hostEnd >= 0 && hostEnd < scheme))
            value = $"https://{value}";

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.HostNameType != UriHostNameType.Dns || uri.UserInfo.Length != 0)
            return null;

        try
        {
            var domain = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

            while (domain.StartsWith("www.", StringComparison.Ordinal) && domain.AsSpan(4).Contains('.'))
                domain = domain[4..];

            return domain.Contains('.') ? domain : null;
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    public static VpnAction? Match(Settings settings, string domain)
    {
        while (true)
        {
            if (settings.DisconnectDomains.Contains(domain, StringComparer.OrdinalIgnoreCase))
                return VpnAction.Disconnect;
            if (settings.ConnectDomains.Contains(domain, StringComparer.OrdinalIgnoreCase))
                return VpnAction.Connect;

            var dot = domain.IndexOf('.');
            if (dot < 0)
                return null;

            domain = domain[(dot + 1)..];
        }
    }
}
