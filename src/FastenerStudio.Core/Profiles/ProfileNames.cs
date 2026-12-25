using System.Text.RegularExpressions;

namespace FastenerStudio.Core.Profiles;

/// <summary>
/// A profile's file name: the size, the type and the standard, as in <c>26.9x2.0_CHS_AS-NZS1163</c>. A vault holds each
/// name once, and SOLIDWORKS shows it as the size of a structural member. The type is left out where the size says it
/// already, as in <c>150UB14.0_AS-NZS3679.1</c>.
/// </summary>
public static partial class ProfileNames
{
    public static string Stem(ProfileType type, string size)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(size);
        var standard = Standard(type);
        if (size.EndsWith("_" + standard, StringComparison.OrdinalIgnoreCase))
        {
            return size; // the owner's own size, with a whole name of its own
        }

        var words = type.Folder.Split([' ', '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        bool Said(string word)
        {
            var longer = char.IsDigit(word[0]) ? "[0-9]" : "[A-Za-z]"; // C is in C10010, but not in CC
            return Regex.IsMatch(size, $"(?<!{longer}){Regex.Escape(word)}(?!{longer})", RegexOptions.CultureInvariant);
        }

        var kind = words.Length > 0 && Said(words[0]) ? "" : string.Join('-', words.Where(w => !Said(w)));
        return ProfileEvaluator.SafeName(string.Join('_', new[] { size, kind, standard }.Where(p => p.Length > 0)));
    }

    /// <summary>
    /// The standard as a file name can have it: "AS/NZS 4600 (Lysaght)" is <c>AS-NZS4600</c> and "AISC (ASTM A6)" is
    /// <c>ASTM-A6</c>. Where there is none to name ("Unistrut type"), the folder of the region.
    /// </summary>
    public static string Standard(ProfileType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var parts = Bracketed().Match(type.Standard);
        var (outside, inside) = (parts.Groups[1].Value.Trim(), parts.Groups[2].Value.Trim());
        var name = !outside.Any(char.IsDigit) && inside.Any(char.IsDigit) ? inside : outside;
        if (name.Length == 0 || LowerCaseWord().IsMatch(name))
        {
            return type.RegionFolder;
        }

        return ProfileEvaluator.SafeName(BeforeNumber().Replace(name, "").Replace(' ', '-'));
    }

    [GeneratedRegex(@"^([^(]*)(?:\(([^)]*)\))?")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"\b[A-Z]?[a-z]{2,}\b")]
    private static partial Regex LowerCaseWord();

    [GeneratedRegex(@" +(?=\d)")]
    private static partial Regex BeforeNumber();
}
