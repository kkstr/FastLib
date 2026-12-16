using System.Globalization;

namespace FastenerStudio.Core.Recipes;

/// <summary>Simple parts for proving the CAD connection (Stage 1).</summary>
public static class TestParts
{
    public const double MaxDiameterMm = 2000;
    public const double MaxLengthMm = 5000;

    public static IReadOnlyList<string> ValidateCylinder(double diameterMm, double lengthMm)
    {
        var errors = new List<string>();
        if (!double.IsFinite(diameterMm) || diameterMm <= 0 || diameterMm > MaxDiameterMm)
        {
            errors.Add($"Diameter must be more than 0 and at most {MaxDiameterMm} mm.");
        }

        if (!double.IsFinite(lengthMm) || lengthMm <= 0 || lengthMm > MaxLengthMm)
        {
            errors.Add($"Length must be more than 0 and at most {MaxLengthMm} mm.");
        }

        return errors;
    }

    /// <summary>Solid cylinder on model Z from 0 to <paramref name="lengthMm"/>.</summary>
    /// <exception cref="ArgumentException">Size is out of range; see <see cref="ValidateCylinder"/>.</exception>
    public static PartRecipe Cylinder(double diameterMm, double lengthMm)
    {
        var errors = ValidateCylinder(diameterMm, lengthMm);
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", errors));
        }

        var r = diameterMm / 2;
        var body = new RevolveProfile("Body",
        [
            new ProfilePoint(0, 0),
            new ProfilePoint(lengthMm, 0),
            new ProfilePoint(lengthMm, r),
            new ProfilePoint(0, r),
        ]);

        var size = string.Create(CultureInfo.InvariantCulture, $"D{diameterMm:0.###} x {lengthMm:0.###}");
        return new PartRecipe(
            "Test cylinder",
            [body],
            new Dictionary<string, string>
            {
                ["Description"] = $"TEST CYLINDER {size}",
                ["Size"] = size,
                ["GeneratedBy"] = "FastenerStudio",
            },
            new ExpectedGeometry(body.Volume(), body.Bounds()));
    }
}
