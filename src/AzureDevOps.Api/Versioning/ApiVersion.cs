namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Globalization;

/// <summary>
/// An Azure DevOps api-version, comparable.
/// </summary>
/// <remarks>
/// The wire format is <c>major.minor</c> with an optional preview suffix:
/// <c>7.1</c>, <c>5.1-preview.1</c>, <c>6.1-preview.2</c>. Only the numeric part
/// orders a version against the <c>minVersion</c> and <c>releasedVersion</c> a
/// server reports, because the server reports those without any suffix.
/// <para>
/// A preview sorts <em>below</em> its own release: <c>5.1-preview.1</c> is not
/// 5.1, it is a candidate that preceded it. Sorting it as equal would let a
/// preview satisfy a released-version ceiling it does not actually meet.
/// </para>
/// </remarks>
public readonly record struct ApiVersion(int Major, int Minor, int Preview) : IComparable<ApiVersion>
{
    /// <summary>Not a preview.</summary>
    public const int Released = int.MaxValue;

    public bool IsPreview => this.Preview != Released;

    /// <summary>
    /// Parses <c>7.1</c> or <c>5.1-preview.1</c>. Returns <see langword="false"/>
    /// rather than throwing: an unparseable version from a server is data, not a
    /// programming error, and the caller classifies it.
    /// </summary>
    public static bool TryParse(string? value, out ApiVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var span = value.Trim();
        var preview = Released;

        var dash = span.IndexOf("-preview", StringComparison.OrdinalIgnoreCase);
        if (dash >= 0)
        {
            var tail = span[(dash + "-preview".Length)..].TrimStart('.');
            // "-preview" with no number is preview 1, which is how the server
            // writes the first preview of a version.
            preview = tail.Length == 0 ? 1
                : int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n
                : 1;
            span = span[..dash];
        }

        var dot = span.IndexOf('.');
        if (dot < 0)
        {
            return int.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out var onlyMajor)
                && Set(onlyMajor, 0, preview, out version);
        }

        return int.TryParse(span[..dot], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(span[(dot + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minor)
            && Set(major, minor, preview, out version);

        static bool Set(int major, int minor, int preview, out ApiVersion result)
        {
            result = new ApiVersion(major, minor, preview);
            return true;
        }
    }

    public int CompareTo(ApiVersion other)
    {
        var byMajor = this.Major.CompareTo(other.Major);
        if (byMajor != 0)
        {
            return byMajor;
        }

        var byMinor = this.Minor.CompareTo(other.Minor);
        return byMinor != 0 ? byMinor : this.Preview.CompareTo(other.Preview);
    }

    public static bool operator <(ApiVersion a, ApiVersion b) => a.CompareTo(b) < 0;

    public static bool operator >(ApiVersion a, ApiVersion b) => a.CompareTo(b) > 0;

    public static bool operator <=(ApiVersion a, ApiVersion b) => a.CompareTo(b) <= 0;

    public static bool operator >=(ApiVersion a, ApiVersion b) => a.CompareTo(b) >= 0;

    public override string ToString() =>
        this.IsPreview
            ? $"{this.Major}.{this.Minor}-preview.{this.Preview}"
            : $"{this.Major}.{this.Minor}";
}
