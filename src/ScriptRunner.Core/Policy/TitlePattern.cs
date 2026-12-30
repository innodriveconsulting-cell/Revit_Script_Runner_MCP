using System.Text.RegularExpressions;

namespace ScriptRunner.Core.Policy;

/// <summary>Matches document titles against <c>*</c> / <c>?</c> patterns, ignoring case.</summary>
public static class TitlePattern
{
    /// <summary>Checks a title against a pattern.</summary>
    /// <param name="pattern">The pattern, for example <c>Reference Model*</c>.</param>
    /// <param name="title">The document title.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    public static bool Matches(string pattern, string title)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(title);
        string regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal).Replace("\\?", ".", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(title, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    /// <summary>Returns the first pattern a title matches, or <see langword="null"/>.</summary>
    /// <param name="patterns">The patterns.</param>
    /// <param name="title">The document title.</param>
    /// <returns>The matching pattern.</returns>
    public static string? FirstMatch(IEnumerable<string> patterns, string title)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        return patterns.FirstOrDefault(p => Matches(p, title));
    }
}
