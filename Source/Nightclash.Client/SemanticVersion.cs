using System.Numerics;
using System.Text.RegularExpressions;

namespace Nightclash;

internal sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private static readonly Regex Pattern = new(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$", RegexOptions.CultureInvariant);
    private readonly BigInteger major, minor, patch;
    private readonly string[] prerelease;

    private SemanticVersion(BigInteger major, BigInteger minor, BigInteger patch, string[] prerelease)
    {
        this.major = major; this.minor = minor; this.patch = patch; this.prerelease = prerelease;
    }

    public static bool TryParse(string? value, out SemanticVersion version)
    {
        version = null!;
        if (value is null) return false;
        var match = Pattern.Match(value);
        if (!match.Success) return false;
        string[] identifiers = match.Groups[4].Success ? match.Groups[4].Value.Split('.') : [];
        if (identifiers.Any(part => part.Length > 1 && part[0] == '0' && part.All(char.IsAsciiDigit))) return false;
        version = new SemanticVersion(BigInteger.Parse(match.Groups[1].Value), BigInteger.Parse(match.Groups[2].Value), BigInteger.Parse(match.Groups[3].Value), identifiers);
        return true;
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        int result = major.CompareTo(other.major);
        if (result != 0) return result;
        result = minor.CompareTo(other.minor);
        if (result != 0) return result;
        result = patch.CompareTo(other.patch);
        if (result != 0) return result;
        if (prerelease.Length == 0 || other.prerelease.Length == 0)
            return prerelease.Length == other.prerelease.Length ? 0 : prerelease.Length == 0 ? 1 : -1;
        for (int i = 0; i < Math.Min(prerelease.Length, other.prerelease.Length); i++)
        {
            bool leftNumeric = prerelease[i].All(char.IsAsciiDigit);
            bool rightNumeric = other.prerelease[i].All(char.IsAsciiDigit);
            if (leftNumeric && rightNumeric) result = BigInteger.Parse(prerelease[i]).CompareTo(BigInteger.Parse(other.prerelease[i]));
            else if (leftNumeric != rightNumeric) result = leftNumeric ? -1 : 1;
            else result = string.CompareOrdinal(prerelease[i], other.prerelease[i]);
            if (result != 0) return result;
        }
        return prerelease.Length.CompareTo(other.prerelease.Length);
    }
}
