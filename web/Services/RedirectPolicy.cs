using LicenseValidator.Core;
using System.Text.RegularExpressions;

namespace LicensePortal.Services;

public sealed class RedirectPolicy
{
    private static readonly Regex WindowsPathPattern = new(@"^[A-Za-z]:\\", RegexOptions.Compiled);
    private static readonly string[] BlockedSchemes = ["file", "javascript", "data", "vbscript"];

    public string? Resolve(string? template, LicensePayload payload)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var value = template
            .Replace("{licenseNumber}", Uri.EscapeDataString(payload.LicenseNumber), StringComparison.Ordinal)
            .Replace("{userId}", Uri.EscapeDataString(payload.AssignedUserId.ToString("D")), StringComparison.Ordinal)
            .Replace("{productCode}", Uri.EscapeDataString(payload.ProductCode), StringComparison.Ordinal);

        if (IsLocalDesktopPath(value)) return null;
        if (Uri.TryCreate(value, UriKind.Relative, out _) && value.StartsWith('/') && !value.StartsWith("//"))
            return value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var absolute)) return null;
        return IsAllowedAbsoluteScheme(absolute.Scheme)
            ? absolute.ToString()
            : null;
    }

    public bool IsSafeTemplate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)) return true;
        var sample = template
            .Replace("{licenseNumber}", "PQ-EJEMPLO", StringComparison.Ordinal)
            .Replace("{userId}", Guid.Empty.ToString("D"), StringComparison.Ordinal)
            .Replace("{productCode}", "PRODUCTO", StringComparison.Ordinal);

        if (IsLocalDesktopPath(sample)) return true;
        if (Uri.TryCreate(sample, UriKind.Relative, out _) && sample.StartsWith('/') && !sample.StartsWith("//"))
            return true;
        return Uri.TryCreate(sample, UriKind.Absolute, out var absolute)
            && IsAllowedAbsoluteScheme(absolute.Scheme);
    }

    private static bool IsLocalDesktopPath(string value) =>
        WindowsPathPattern.IsMatch(value) || value.StartsWith(@"\\", StringComparison.Ordinal);

    private static bool IsAllowedAbsoluteScheme(string scheme) =>
        !BlockedSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
}
