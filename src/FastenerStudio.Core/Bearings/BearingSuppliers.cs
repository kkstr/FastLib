using System.Globalization;

namespace FastenerStudio.Core.Bearings;

/// <param name="Id">"open", "shields", "seals" or "noncontact".</param>
/// <param name="Suffix">What the supplier adds to the designation.</param>
/// <param name="Property">The "Seals" custom property.</param>
public sealed record BearingClosure(string Id, string Label, string Suffix, string Property);

/// <summary>
/// How one supplier writes its designations. Boundary dimensions are ISO and shared; load ratings, speeds
/// and mass come from the owner's <see cref="SupplierCatalogue"/> file, never from here.
/// </summary>
/// <param name="Spaced">"7204 B" and "NU 204" (SKF), or "7204B" and "NU204" (NSK).</param>
/// <param name="Closures">Deep groove ball bearings only.</param>
public sealed record BearingSupplier(string Id, string Name, bool Spaced, IReadOnlyList<BearingClosure> Closures)
{
    private static readonly BearingClosure Open = new("open", "Open", "", "Open");

    public static IReadOnlyList<BearingSupplier> All { get; } =
    [
        new("skf", "SKF", Spaced: true,
        [
            Open,
            new("shields", "2Z (metal shields)", "-2Z", "2Z (shields)"),
            new("seals", "2RS1 (contact seals)", "-2RS1", "2RS1 (contact seals)"),
        ]),
        new("nsk", "NSK", Spaced: false,
        [
            Open,
            new("shields", "ZZ (metal shields)", "ZZ", "ZZ (shields)"),
            new("seals", "DDU (contact seals)", "DDU", "DDU (contact seals)"),
            new("noncontact", "VV (non-contact seals)", "VV", "VV (non-contact seals)"),
        ]),
    ];

    public static BearingSupplier? Find(string? id) =>
        All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The closures a type is offered with: only deep groove bearings are shielded or sealed.</summary>
    public IReadOnlyList<BearingClosure> ClosuresFor(BearingType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.Kind == BearingKind.DeepGroove ? Closures : [Open];
    }

    public string Designation(BearingType type, BearingSeries series, int boreCode, BearingClosure closure)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(closure);
        var basic = series.Key + boreCode.ToString("00", CultureInfo.InvariantCulture);
        var space = Spaced ? " " : "";
        return type.Kind switch
        {
            BearingKind.AngularContact => basic + space + "B",
            BearingKind.CylindricalRoller => "NU" + space + basic,
            BearingKind.DeepGroove => basic + closure.Suffix,
            _ => basic,
        };
    }
}
