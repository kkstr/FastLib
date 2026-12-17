using System.Globalization;
using FastenerStudio.Core.Bearings;
using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Gears;
using FastenerStudio.Core.Misc;
using FastenerStudio.Core.Profiles;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Drawing;

/// <summary>
/// What goes in the treatment and finished weight boxes of the title block. A box says N/A when the standard
/// asks for nothing or nothing is known; an estimated weight says so.
/// </summary>
internal static class TitleData
{
    public const string NotApplicable = "N/A";

    private const string QuenchedAndTempered = "QUENCHED AND TEMPERED";
    private const double AluminiumDensity = 2700;

    /// <summary>kg/m³, from the SOLIDWORKS material library.</summary>
    private static readonly Dictionary<string, double> Densities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Plain Carbon Steel"] = 7800,
        ["Alloy Steel"] = 7700,
        ["AISI 1020"] = 7900,
        ["AISI 1045 Steel, cold drawn"] = 7850,
        ["AISI 4340 Steel, normalized"] = 7850,
        ["7075-T6 (SN)"] = 2810,
        ["Tin Bearing Bronze"] = 8300,
        ["POM Acetal Copolymer"] = 1390,
        ["AISI 304"] = 8000,
        ["AISI 316 Stainless Steel Sheet (SS)"] = 8000,
        ["Ductile Iron"] = 7100,
        ["Gray Cast Iron"] = 7200,
        ["6061 Alloy"] = AluminiumDensity,
        ["6063-T5"] = AluminiumDensity,
        ["Brass"] = 8500,
        ["Copper"] = 8900,
        ["Nylon 6/10"] = 1400,
        ["Rubber"] = 1000,
        ["VITON"] = 1931.3,
        ["EPDM"] = 900,
        ["Silicon Rubber"] = 1246.5,
        ["NEOPRENE"] = 1292,
    };

    // ---------------------------------------------------------------- fasteners

    /// <summary>By property class: ISO 898-1 (screws), 898-2 (nuts), 898-5 (set screws), ISO 7089 (300 HV
    /// washers) and ISO 8734 (hardened pins). Stainless grades are not heat treated.</summary>
    public static string HeatTreatment(IFastenerSpec spec) => spec.Grade switch
    {
        "8.8" or "10.9" or "12.9" or "45H" or "05" or "10" or "12" or "300 HV" => QuenchedAndTempered,
        // Class 8 nuts of style 1: only over M16 or with a fine thread
        "8" when spec.Type.Id is "iso4032" or "iso7040" && (spec.Size.D > 16 || !spec.IsCoarse) => QuenchedAndTempered,
        "A-St" => "THROUGH HARDENED",
        "B-St" => "CASE HARDENED",
        "C1" => "HARDENED AND TEMPERED",
        _ => NotApplicable,
    };

    /// <summary>The model's volume times the material's density, whichever way its thread is drawn.</summary>
    public static string Weight(FastenerEvaluation evaluation)
    {
        // A thread has to be in the recipe to be taken off the volume
        IFastenerSpec? threaded = evaluation.Spec switch
        {
            HexFastenerSpec s => s with { ThreadMode = ThreadMode.Cosmetic },
            SocketScrewSpec s => s with { ThreadMode = ThreadMode.Cosmetic },
            SetScrewSpec s => s with { ThreadMode = ThreadMode.Cosmetic },
            NutSpec s => s with { ThreadMode = ThreadMode.Cosmetic },
            var other => other,
        };
        var bodies = RecipeVolume.Measure(FastenerCatalog.BuildRecipe(evaluation with { Spec = threaded }));
        var total = 0.0;
        foreach (var body in bodies)
        {
            if (body.Material is null || !Densities.TryGetValue(body.Material, out var density))
            {
                return NotApplicable; // a material typed by hand, of unknown density
            }

            total += body.VolumeMm3 * 1e-9 * density;
        }

        return Grams(total);
    }

    // ---------------------------------------------------------------- bearings

    /// <summary>A simplified bearing: its solid envelope, which is heavier than the real one with its gaps.</summary>
    public static string Weight(BearingEvaluation evaluation, RevolveProfile envelope) =>
        Densities.TryGetValue(evaluation.Material, out var density) ? "\u2264" + Grams(envelope.Volume() * 1e-9 * density) + " EST."
        : NotApplicable;

    /// <summary>A catalogue bearing: the catalogue's own mass, else the modelled solid's.</summary>
    public static string Weight(double? catalogueKg, double volumeMm3, string material) =>
        catalogueKg is { } mass ? Grams(mass)
        : Densities.TryGetValue(material, out var density) ? Grams(volumeMm3 * 1e-9 * density) + " EST."
        : NotApplicable;

    // ---------------------------------------------------------------- gears

    public static string Weight(GearEvaluation evaluation, double volumeMm3) =>
        Densities.TryGetValue(evaluation.Material, out var density) ? Grams(volumeMm3 * 1e-9 * density) : NotApplicable;

    // ---------------------------------------------------------------- misc

    /// <summary>A standard circlip in spring steel: the standard's own mass. Otherwise the model's volume times the
    /// density; the seal's section is simplified (no metal insert or spring), so its weight is an estimate.</summary>
    public static string Weight(MiscEvaluation evaluation, double volumeMm3)
    {
        if (evaluation.Type!.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip && !evaluation.IsCustom
            && evaluation.Material == evaluation.Type.Materials[0].CadName)
        {
            return Grams(evaluation.Size!["mass"] / 1000);
        }

        return Densities.TryGetValue(evaluation.Material, out var density)
            ? Grams(volumeMm3 * 1e-9 * density) + (evaluation.Type.Kind == MiscKind.ShaftSeal ? " EST." : "")
            : NotApplicable;
    }

    /// <summary>DIN 471 / 472 rings are hardened spring steel.</summary>
    public static string HeatTreatment(MiscEvaluation evaluation) =>
        evaluation.Type!.Kind is MiscKind.ShaftCirclip or MiscKind.BoreCirclip ? "HARDENED AND TEMPERED" : NotApplicable;

    // ---------------------------------------------------------------- profiles

    public static string Material(ProfileType type, string grade)
    {
        if (type.Shape == "TIMBER" || type.Key.Contains("IJOIST", StringComparison.Ordinal))
        {
            return grade == "Typical" ? "TIMBER" : "TIMBER " + grade;
        }

        if (grade.Equals("Aluminium", StringComparison.OrdinalIgnoreCase))
        {
            return "ALUMINIUM";
        }

        if (type.IsAluminium)
        {
            return "ALUMINIUM " + grade;
        }

        if (grade.Contains("stainless", StringComparison.OrdinalIgnoreCase))
        {
            return "STAINLESS STEEL " + grade.Replace("stainless", "", StringComparison.OrdinalIgnoreCase).Trim();
        }

        // Coatings go in the surface treatment box
        return grade.Contains("galvani", StringComparison.OrdinalIgnoreCase) ? "STEEL" : "STEEL " + grade.Split(" Z")[0];
    }

    /// <summary>Aluminium has a temper in its grade; the steel and timber sections have no heat treatment.</summary>
    public static string HeatTreatment(ProfileType type, string grade)
    {
        var temper = grade.LastIndexOf("-T", StringComparison.Ordinal);
        return type.IsAluminium && temper >= 0 ? "TEMPER " + grade[(temper + 1)..] : NotApplicable;
    }

    public static string SurfaceTreatment(ProfileType type, string grade)
    {
        if (grade.StartsWith("Hot-dip", StringComparison.OrdinalIgnoreCase))
        {
            return "HOT-DIP GALVANISED";
        }

        if (grade.StartsWith("Pre-galvani", StringComparison.OrdinalIgnoreCase))
        {
            return "PRE-GALVANISED";
        }

        if (grade.Equals("Galvanised steel", StringComparison.OrdinalIgnoreCase))
        {
            return "GALVANISED";
        }

        var coating = grade.LastIndexOf(" Z", StringComparison.Ordinal);
        if (coating >= 0)
        {
            return "GALVANISED " + grade[(coating + 1)..];
        }

        // DuraGal sections are supplied galvanised
        return type.Key is "AU_CFA" or "AU_CFC" && !grade.Contains("stainless", StringComparison.OrdinalIgnoreCase)
            ? "GALVANISED"
            : NotApplicable;
    }

    /// <summary>Per metre, as a profile has no length of its own. Where the evaluation gives no mass (timber
    /// varies, the T-slot outline is simplified) it is estimated from the area and a typical density.</summary>
    public static string Weight(ProfileType type, ProfileEvaluation evaluation)
    {
        if (evaluation.MassPerMetreKg is { } mass)
        {
            return Grams(mass, "g/m");
        }

        var density = type.Shape == "TSLOT" ? AluminiumDensity
            : type.Key.Contains("F17", StringComparison.Ordinal) ? 900      // seasoned hardwood
            : type.Key.Contains("LVL", StringComparison.Ordinal) || type.Key.Contains("IJOIST", StringComparison.Ordinal) ? 600
            : 500;                                                          // softwood
        return Grams(evaluation.AreaMm2 * 1e-6 * density, "g/m") + " EST.";
    }

    /// <summary>A mass in kg shown in grams: three significant figures (whole grams from 100 g up), without
    /// rounding a small part away to nothing.</summary>
    private static string Grams(double kg, string unit = "g")
    {
        var g = kg * 1000;
        if (!(g > 0))
        {
            return NotApplicable;
        }

        var decimals = Math.Max(0, 2 - (int)Math.Floor(Math.Log10(g)));
        var text = g.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return (decimals > 0 ? text.TrimEnd('0').TrimEnd('.') : text) + " " + unit;
    }
}
