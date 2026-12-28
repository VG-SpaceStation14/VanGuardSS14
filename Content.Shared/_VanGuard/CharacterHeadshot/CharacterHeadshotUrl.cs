using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Shared._VanGuard.CharacterHeadshot;

/// <summary>
/// Shared validation and normalization for character headshot source URLs.
/// Network access and the exact host allowlist are deliberately server-side concerns.
/// </summary>
public static class CharacterHeadshotUrl
{
    public const int MaxLength = 512;

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
            return false;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return false;

        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return false;

        if (!uri.IsDefaultPort)
            return false;

        if (uri.HostNameType != UriHostNameType.Dns || string.IsNullOrWhiteSpace(uri.Host))
            return false;

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty,
        };

        normalized = builder.Uri.AbsoluteUri;
        return normalized.Length <= MaxLength;
    }

    public static IReadOnlyList<string> ParseAllowedHosts(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Array.Empty<string>();

        return value
            .Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(host => host.TrimEnd('.').ToLowerInvariant())
            .Where(host => host.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool IsAllowedHost(string url, IReadOnlyList<string> allowedHosts)
    {
        if (!TryNormalize(url, out var normalized))
            return false;

        if (allowedHosts.Count == 0)
            return false;

        var uri = new Uri(normalized, UriKind.Absolute);
        var host = uri.IdnHost.TrimEnd('.');

        foreach (var allowed in allowedHosts)
        {
            if (host.Equals(allowed, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
