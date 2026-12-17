using Microsoft.Win32;

namespace FastenerStudio.App;

/// <summary>Where SOLIDWORKS says its things are.</summary>
internal static class SolidWorksRegistry
{
    private const string Root = @"SOFTWARE\SolidWorks";

    /// <summary>A text value under the newest installed release's key, e.g. "General" / "Toolbox Data
    /// Location". Null when no release has it.</summary>
    public static string? Newest(string subKey, string value)
    {
        using var root = Registry.LocalMachine.OpenSubKey(Root);
        return root?.GetSubKeyNames()
            .Where(n => n.StartsWith("SOLIDWORKS 2", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(release => Read($@"{Root}\{release}\{subKey}", value))
            .FirstOrDefault(found => !string.IsNullOrWhiteSpace(found));
    }

    private static string? Read(string key, string value)
    {
        using var opened = Registry.LocalMachine.OpenSubKey(key);
        return opened?.GetValue(value) as string;
    }
}
