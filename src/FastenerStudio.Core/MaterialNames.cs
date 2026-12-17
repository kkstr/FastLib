namespace FastenerStudio.Core;

/// <summary>Materials typed or picked by name.</summary>
internal static class MaterialNames
{
    /// <summary>The longest name taken as a material's.</summary>
    public const int Longest = 80;

    private const int LongestTag = 30;

    /// <summary>A material name as part of a file name: letters, digits, dots and dashes, in capitals.</summary>
    public static string Tag(string name)
    {
        var plain = new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '.' ? char.ToUpperInvariant(c) : '-')]);
        var tag = string.Join('-', plain.Split('-', StringSplitOptions.RemoveEmptyEntries));
        return tag.Length > LongestTag ? tag[..LongestTag].TrimEnd('-') : tag.Length > 0 ? tag : "OTHER";
    }
}
