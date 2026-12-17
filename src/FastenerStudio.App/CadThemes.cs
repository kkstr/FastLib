using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using FastenerStudio.Cad.SolidWorks;

namespace FastenerStudio.App;

/// <summary>
/// The colours of each CAD system's own menus (tabs, ribbon, panel, status bar), read from the dark theme in
/// its install and handed to the page as CSS variables. The page's own style sheets hold stand-ins for a
/// computer without that install. SOLIDWORKS keeps its theme as a text file inside its style library,
/// Inventor as XML, NX as style sheets whose values refer to one another.
/// </summary>
public sealed partial class CadThemes(SolidWorksIcons solidWorks)
{
    private readonly ConcurrentDictionary<string, string?> _sheets = new(StringComparer.Ordinal);

    // Each page variable, then the name each program gives that colour.
    private static readonly (string Variable, string Key)[] SolidWorksKeys =
    [
        ("title-bg", "captionBar_back_clr"), ("title-text", "main_filename_text_clr"),
        ("tabs-bg", "model_tabs_back_clr"), ("tab-bg", "tab_inactive_back_clr"), ("tab-text", "comman_tab_inactive_text_clr"),
        ("tab-active-bg", "tab_active_back_clr"), ("tab-active-text", "comman_tab_active_text_clr"),
        ("tab-line", "tab_border_clr"), ("tab-hover", "button_fill_hot"),
        ("ribbon", "commandMgr_buttons_back_clr"), ("ribbon-line", "commandMgr_border_clr"), ("sep", "separator_clr"),
        ("ribbon-text", "comman_text_clr"), ("caption", "disabled_text_clr"), ("disabled", "disabled_text_clr"),
        ("hover", "button_fill_hot"), ("hover-line", "button_border_hot_outer"),
        ("pressed", "button_fill_checked"), ("pressed-line", "button_border_checked_inner"),
        ("panel", "manager_back_clr"), ("panel-line", "manager_generic_border_clr"),
        ("section-bg", "pm_groupbox_title_back_clr"), ("section-line", "pm_groupbox_border_clr"),
        ("section-text", "pm_groupbox_title_text_clr"),
        ("field-bg", "pm_edit_box_back_clr"), ("field-text", "pm_edit_text_clr"),
        ("status-bg", "status_back_clr"), ("status-line", "status_border_clr"),
        ("chrome", "commandMgr_buttons_back_clr"), ("line", "separator_clr"),
    ];

    private static readonly (string Variable, string Key)[] InventorKeys =
    [
        ("title-bg", "AspectTabBottomBorder"), ("tabs-bg", "AspectTabBottomBorder"),
        ("tab-active-bg", "WidgetContainer1"), ("tab-hover", "AspectTabButtonHoverBackground"),
        ("ribbon", "WidgetContainer1"), ("ribbon-line", "HeaderBorderTop"),
        ("hover", "DropDownButtonHoverBackground"), ("hover-line", "DropDownButtonHoverBorder3"),
        ("pressed", "ClickContainer1"), ("pressed-line", "SearchBoxFocusedBorder"),
        ("panel", "WidgetContainer4"), ("panel-line", "HeaderBorderTop"),
        ("section-bg", "MBHeaderViewBackground"), ("section-line", "MBHeaderViewBorderColor"),
        ("field-bg", "AppearanceEditorBackground"), ("field-line", "WidgetContainer12"),
        ("status-bg", "WidgetContainer1"), ("status-line", "HeaderBorderTop"),
        ("chrome", "WidgetContainer1"), ("accent", "SearchBoxFocusedBorder"),
    ];

    private static readonly (string Variable, string Key)[] NxKeys =
    [
        ("title-bg", "mainFrameCaptionFillColor"), ("title-text", "ribbonTabTextColor"),
        ("tabs-bg", "mainFrameCaptionFillColor"), ("tab-text", "ribbonTabTextColor"),
        ("tab-active-text", "ribbonTabTextColorSelected"), ("tab-hover", "ribbonTabFillColorHot"),
        ("tab-mark", "ribbonTabBorderColorSelected"),
        ("ribbon", "ribbonGroupBackgroundColor"), ("ribbon-line", "ribbonTabBorderColor"),
        ("sep", "ribbonGroupBorderColor"), ("ribbon-text", "ribbonButtonTextColor"), ("caption", "ribbonGroupTextColor"),
        ("disabled", "ribbonButtonTextColorDisabled"),
        ("hover", "ribbonButtonFillColorHot"), ("hover-line", "ribbonTabBorderColor"),
        ("pressed", "ribbonButtonFillColorSelected"), ("pressed-line", "ribbonButtonBorderColorSelected"),
        ("panel", "dialogGroupLevel0BackgroundColor"), ("panel-line", "dialogBorderColor1"),
        ("section-line", "dialogGroupLevel0BorderColor"), ("section-text", "dialogGroupLevel0TextColor"),
        ("field-bg", "ribbonInputBoxFillColor"), ("field-line", "ribbonInputBoxBorderColor"),
        ("status-bg", "mainFrameCueStatusBarFillColor"), ("status-line", "mainFrameCueStatusBarBorderColor"),
        ("chrome", "ribbonGroupBackgroundColor"), ("accent", "ribbonTabBorderColorSelected"),
    ];

    /// <summary>A style sheet for "solidworks", "inventor" or "nx"; null when this computer doesn't have it.</summary>
    public string? Css(string look) => look switch
    {
        "solidworks" => _sheets.GetOrAdd(look, l => Sheet(l, SolidWorksKeys, SolidWorksColours())),
        "inventor" => _sheets.GetOrAdd(look, l => Sheet(l, InventorKeys, InventorColours())),
        "nx" => _sheets.GetOrAdd(look, l => Sheet(l, NxKeys, NxColours())),
        _ => null,
    };

    private static string? Sheet(string look, (string Variable, string Key)[] keys, Dictionary<string, string>? colours)
    {
        if (colours is null)
        {
            return null;
        }

        // Twice the class: it has to beat the stand-ins, which name the look once.
        var css = new StringBuilder($".app.app[data-look='{look}'] {{\n");
        foreach (var (variable, key) in keys)
        {
            // Only a plain colour goes into the page.
            if (colours.TryGetValue(key, out var colour) && CssColour().IsMatch(colour))
            {
                css.Append("  --").Append(variable).Append(": ").Append(colour).Append(";\n");
            }
        }

        return css.Append("}\n").ToString();
    }

    /// <summary>Lines such as "status_back_clr=73,73,73 // note".</summary>
    private Dictionary<string, string>? SolidWorksColours()
    {
        if (solidWorks.DarkTheme() is not { } text)
        {
            return null;
        }

        var colours = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match line in SolidWorksColour().Matches(text))
        {
            colours[line.Groups[1].Value] = $"rgb({line.Groups[2].Value},{line.Groups[3].Value},{line.Groups[4].Value})";
        }

        return colours;
    }

    /// <summary>&lt;Color name="..."&gt;&lt;hex value="#RRGGBB"/&gt; or with an alpha pair after it.</summary>
    private static Dictionary<string, string>? InventorColours()
    {
        if (CadLogos.InventorFolder() is not { } home || Load(Path.Combine(home, "Bin", "Themes", "darktheme.xbel")) is not { } theme)
        {
            return null;
        }

        var colours = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var colour in theme.Descendants("Color"))
        {
            if ((string?)colour.Attribute("name") is { } name && (string?)colour.Element("hex")?.Attribute("value") is { } value)
            {
                colours[name] = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? "#" + value[2..] : value;
            }
        }

        return colours;
    }

    /// <summary>The variables of NX's dark brand style sheet, with references to other variables followed.</summary>
    private static Dictionary<string, string>? NxColours()
    {
        if (CadLogos.NxFolder() is not { } home)
        {
            return null;
        }

        var menus = Path.Combine(home, "UGII", "menus");
        if (Load(Path.Combine(menus, "pl_brand_dark_style.ssx")) is not { } scheme)
        {
            return null;
        }

        // The scheme names the files that hold the variables, the later ones overriding the earlier.
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var reference in scheme.Descendants("Reference"))
        {
            var name = Path.GetFileName((string?)reference.Attribute("name") ?? "");
            if (name.Length == 0 || Load(Path.Combine(menus, "styles", name)) is not { } sheet)
            {
                continue;
            }

            foreach (var variable in sheet.Descendants("UIVariable"))
            {
                if ((string?)variable.Attribute("name") is { } key && (string?)variable.Attribute("value") is { } value)
                {
                    values[key.TrimStart('$')] = value;
                }
            }
        }

        string? Follow(string value, int depth) =>
            !value.StartsWith('$') ? value
            : depth < 16 && values.TryGetValue(value[1..], out var next) ? Follow(next, depth + 1)
            : null;

        return values.Keys.ToDictionary(k => k, k => Follow(values[k], 0) ?? "", StringComparer.Ordinal);
    }

    private static XDocument? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            // Inventor's file has a document type line: skipped, never fetched.
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^\s*([A-Za-z0-9_]+)\s*=\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})", RegexOptions.Multiline)]
    private static partial Regex SolidWorksColour();

    [GeneratedRegex(@"^(#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?|rgba?\([0-9., ]{5,30}\))$")]
    private static partial Regex CssColour();
}
