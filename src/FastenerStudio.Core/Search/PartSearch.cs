using System.Globalization;
using System.Text.RegularExpressions;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Misc;

namespace FastenerStudio.Core.Search;

/// <summary>One thing a search found: where to go and what to choose there.</summary>
public sealed record SearchResult(
    /// <summary>"fastener", "misc" or "tool".</summary>
    string Kind,
    /// <summary>The tab that has it: bolts, nuts, misc or tools.</summary>
    string Page,
    string TypeId,
    string Title,
    string Standard,
    string? Size,
    double? Length,
    double? Pitch,
    /// <summary>What the part would be called, such as "M8 × 30".</summary>
    string Detail);

/// <summary>
/// One search over the program's part families. Words match a type's name, standard and common names ("allen",
/// "grub", "nyloc"); a size is written M8, M8x30 or M8x1.25x30 (a pin: 6x30). Every word has to be found, and a
/// size has to exist for the type. The page then opens the part with that size and length chosen.
/// </summary>
public static partial class PartSearch
{
    public const int MaxResults = 12;

    // Names people use that the standards' names don't contain
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["iso4017"] = "hex head cap screw hexagon full thread machine",
        ["iso4014"] = "hex head cap screw hexagon bolt partial thread",
        ["iso4018"] = "hex head screw hexagon commercial",
        ["iso4016"] = "hex head bolt hexagon commercial",
        ["iso4762"] = "allen socket cap shcs hex socket",
        ["iso10642"] = "allen countersunk csk flat head flat socket",
        ["iso7380-1"] = "allen button bhcs low head",
        ["iso7380-2"] = "allen button bhcs collar flange",
        ["iso4026"] = "grub headless allen set screw",
        ["iso4027"] = "grub headless allen set screw",
        ["iso4028"] = "grub headless allen set screw",
        ["iso4029"] = "grub headless allen set screw",
        ["iso7040"] = "nyloc nylon insert lock locknut self-locking",
        ["iso10511"] = "nyloc nylon insert lock locknut self-locking thin",
        ["iso4161"] = "flange serrated",
        ["iso4162"] = "flange serrated",
        ["iso2338"] = "dowel pin parallel",
        ["iso8734"] = "dowel pin parallel hardened",
    };

    // Search words for the family a type belongs to
    private static string FamilyWords(FastenerType type) => type.Family switch
    {
        FastenerFamily.HexNut or FastenerFamily.HexFlangeNut or FastenerFamily.NylocNut => "nut",
        FastenerFamily.Washer => "washer flat",
        FastenerFamily.SetScrew or FastenerFamily.SocketHead or FastenerFamily.Countersunk or FastenerFamily.ButtonHead => "screw",
        FastenerFamily.HexHead or FastenerFamily.HexFlange => "screw bolt",
        _ => "pin",
    };

    private static readonly (string Id, string Page, string Title, string Words)[] Tools =
    [
        ("fit", "tools", "Limits & Fits (ISO 286)", "limits fits tolerance tolerances h7 g6 interference clearance shaft hole iso 286"),
        ("joint", "tools", "Joint Check", "joint torque preload tightening bolted stress area screw length engagement"),
        ("hole", "tools", "Holes (ISO 273, tapped)", "hole clearance tap drill tapped iso 273 minor diameter"),
    ];

    [GeneratedRegex(@"\b(?:m)?(?<d>\d+(?:[.,]\d+)?)\s*[x×*]\s*(?:(?<p>\d+[.,]\d+)\s*[x×*]\s*)?(?<l>\d+(?:[.,]\d+)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizeAndLength();

    [GeneratedRegex(@"\bm(?<d>\d+(?:[.,]\d+)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizeOnly();

    private static double Number(string text) => double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);

    private static string Pretty(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public static IReadOnlyList<SearchResult> Find(string? query)
    {
        var text = (query ?? "").Trim().ToLowerInvariant();
        if (text.Length is 0 or > 100)
        {
            return [];
        }

        double? diameter = null;
        double? length = null;
        double? pitch = null;
        var both = SizeAndLength().Match(text);
        if (both.Success)
        {
            diameter = Number(both.Groups["d"].Value);
            length = Number(both.Groups["l"].Value);
            pitch = both.Groups["p"].Success ? Number(both.Groups["p"].Value) : null;
            text = text.Remove(both.Index, both.Length);
        }
        else if (SizeOnly().Match(text) is { Success: true } only)
        {
            diameter = Number(only.Groups["d"].Value);
            text = text.Remove(only.Index, only.Length);
        }

        var words = text.Split([' ', ',', '-', '/'], StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(int Score, int Order, SearchResult Result)>();
        var order = 0;
        foreach (var type in FastenerTypes.All)
        {
            order++;
            var haystack = $"{type.Name} {type.CoarseStandard} {type.FineStandard} {type.Group} {FamilyWords(type)} {Aliases.GetValueOrDefault(type.Id)}".ToLowerInvariant();
            if (!words.All(w => haystack.Contains(w, StringComparison.Ordinal)))
            {
                continue;
            }

            var label = SizeLabel(type, diameter);
            if (diameter is not null && label is null)
            {
                continue;
            }

            var score = words.Sum(w => type.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || type.CoarseStandard.Contains(w, StringComparison.OrdinalIgnoreCase) ? 2 : 1);
            var size = label is null ? null : label;
            var useLength = length is not null && type.NeedsLength ? length : null;
            var detail = size is null ? type.CoarseStandard : $"{(size.StartsWith('M') ? size : $"⌀{size}")}{(useLength is null ? "" : $" × {Pretty(useLength.Value)}")}";
            var page = type.Group is "Nuts" or "Washers" ? "nuts" : type.Group == "Pins" ? "misc" : "bolts";
            scored.Add((score, order, new SearchResult("fastener", page, type.Id, type.Name, type.CoarseStandard, size, useLength, pitch is not null && type.HasThread ? pitch : null, detail)));
        }

        // Misc hardware has no size in the query: only words
        if (diameter is null && words.Length > 0)
        {
            foreach (var type in MiscData.Types)
            {
                var haystack = $"{type.Label} {type.Standard} {type.Group} {(type.Kind == MiscKind.ORing ? "o-ring oring seal" : type.Kind == MiscKind.ShaftSeal ? "oil seal lip rotary shaft" : "circlip retaining ring snap ring")}".ToLowerInvariant();
                if (words.All(w => haystack.Contains(w, StringComparison.Ordinal)))
                {
                    scored.Add((words.Length, 1000, new SearchResult("misc", "misc", type.Id, type.Label, type.Standard, null, null, null, type.Standard)));
                }
            }

            foreach (var (id, page, title, toolWords) in Tools)
            {
                if (words.All(w => $"{title} {toolWords}".Contains(w, StringComparison.OrdinalIgnoreCase)))
                {
                    scored.Add((words.Length, 2000, new SearchResult("tool", page, id, title, "", null, null, null, "Tools")));
                }
            }
        }

        // A size alone ("M8x30") lists the usual types first: the catalogue's order is that
        return [.. scored.OrderByDescending(s => s.Score).ThenBy(s => s.Order).Take(MaxResults).Select(s => s.Result)];
    }

    /// <summary>The label this type uses for a diameter ("M8", or "6" for a pin), or null where it has none.</summary>
    private static string? SizeLabel(FastenerType type, double? diameter)
    {
        if (diameter is null)
        {
            return null;
        }

        var wanted = Pretty(diameter.Value);
        foreach (var size in FastenerTypes.SizesFor(type))
        {
            if (size.Label.Equals($"M{wanted}", StringComparison.OrdinalIgnoreCase) || size.Label == wanted)
            {
                return size.Label;
            }
        }

        return null;
    }
}
