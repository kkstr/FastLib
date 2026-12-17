using FastenerStudio.Core.Bearings.Catalogue;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>The figures here are made up.</summary>
public class CatalogueShapeTests
{
    private static CatalogueDetail Detail(
        string designation, string section = "1.3", params (string Symbol, string Value)[] figures) =>
        new(new CatalogueItem(0, 0, 0, designation, false, section, 20, 50, 16, null, null, null, 0.1,
                CatalogueIndex.Closure(designation), designation.EndsWith("NR", StringComparison.Ordinal) || designation.EndsWith(" N", StringComparison.Ordinal)),
            "Test bearings", 1, [.. figures.Select(f => new CatalogueFigure(f.Symbol, f.Symbol, "mm", f.Value))], []);

    private static readonly (string, string)[] Figures =
        [("d1", "29"), ("D2", "42"), ("D1", "40"), ("r1,2 min", "1"), ("D3", "47"), ("b", "1,5"), ("C", "2,5"), ("r0 max", "0,4"), ("D4", "55"), ("f", "1,2")];

    private static List<RevolveProfile> Bodies(CatalogueModel model) => [.. model.Recipe.Operations.OfType<RevolveProfile>()];

    [Fact]
    public void AnOpenBearingIsTwoRings()
    {
        var model = CatalogueShape.Build(Detail("999", figures: Figures))!;

        Assert.False(model.Envelope);
        Assert.Empty(model.Recipe.Validate());
        Assert.Equal(["Inner Ring", "Outer Ring"], Bodies(model).Select(b => b.Name));
        Assert.Equal(2, model.Recipe.Expected!.Bodies);
        // Shoulders from the table: d1 = 29, D1 = 40
        Assert.Equal(14.5, Bodies(model)[0].Points.Max(p => p.R));
        Assert.Equal(20, Bodies(model)[1].Points.Min(p => p.R));
        Assert.Equal(new Box3(-25, -8, -25, 25, 8, 25), model.Recipe.Expected.BoundsMm);
    }

    [Fact]
    public void ShieldsSitInTheRecessesAndTheGrooveHasItsRing()
    {
        var model = CatalogueShape.Build(Detail("999-2ZNR", figures: Figures))!;
        var bodies = Bodies(model);

        Assert.Empty(model.Recipe.Validate());
        Assert.Equal(["Inner Ring", "Outer Ring", "Shield Back", "Shield Front", "Snap Ring"], bodies.Select(b => b.Name));
        // The shields reach the recess D2, not the shoulder D1
        Assert.Equal(21, bodies[2].Points.Max(p => p.R));
        // The groove: 2,5 in from the +Y face, 1,5 wide, down to 47
        var groove = bodies[1].Points.Where(p => p.R < 23.95 && p.R >= 23.5).ToList();
        Assert.Equal(4.0, groove.Min(p => p.Z), 9);
        Assert.Equal(5.5, groove.Max(p => p.Z), 9);
        Assert.Equal(27.5, bodies[4].Points.Max(p => p.R));
        Assert.Equal(new Box3(-27.5, -8, -27.5, 27.5, 8, 27.5), model.Recipe.Expected!.BoundsMm);
        Assert.Equal(bodies.Sum(b => b.Volume()), model.Recipe.Expected.VolumeMm3);
    }

    [Fact]
    public void TheSnapRingClearsTheGrooveCorners()
    {
        var model = CatalogueShape.Build(Detail("999 NR", figures: Figures))!;
        var bodies = Bodies(model);
        var (ring, outer) = (bodies.Single(b => b.Name == "Snap Ring"), bodies.Single(b => b.Name == "Outer Ring"));

        // No point of the ring's section is inside the outer ring's metal
        var metal = outer.Outline(256);
        Assert.All(ring.Outline(1), p => Assert.False(Inside(metal, new ProfilePoint(p.Z, p.R + 1e-6)) && p.R < 25 - 1e-6));
    }

    private static bool Inside(IReadOnlyList<ProfilePoint> polygon, ProfilePoint p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if (a.R > p.R != b.R > p.R && p.Z < ((b.Z - a.Z) * (p.R - a.R) / (b.R - a.R)) + a.Z)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    [Fact]
    public void OneShieldGoesOppositeTheGroove()
    {
        var model = CatalogueShape.Build(Detail("999-ZNR", figures: Figures))!;

        var shield = Bodies(model).Single(b => b.Name == "Shield Side");
        Assert.All(shield.Points, p => Assert.True(p.Z < 0));
    }

    [Fact]
    public void SaysWhatItHadToEstimate()
    {
        var model = CatalogueShape.Build(Detail("999-2RS1", "1.1"))!;

        Assert.Empty(model.Recipe.Validate());
        Assert.Contains(model.Notes, n => n.Contains("estimated", StringComparison.Ordinal));
        Assert.Equal(["Inner Ring", "Outer Ring", "Seal Back", "Seal Front"], Bodies(model).Select(b => b.Name));
    }

    private static double Seat(CatalogueModel model, string name) =>
        model.Recipe.Operations.OfType<MateReference>().Single(m => m.Name == name).SeatingFaceZ!.Value;

    [Fact]
    public void AThrustBearingIsAShaftWasherAndAHousingWasher()
    {
        var model = CatalogueShape.Build(Detail("999", "5.1", ("d1", "49"), ("D1", "22"), ("r1,2 min", "0,6")))!;
        var bodies = Bodies(model);

        Assert.False(model.Envelope);
        Assert.Empty(model.Recipe.Validate());
        Assert.Equal(["Shaft Washer", "Housing Washer"], bodies.Select(b => b.Name));
        Assert.Equal((10, 24.5), (bodies[0].Points.Min(p => p.R), bodies[0].Points.Max(p => p.R)));
        Assert.Equal((11, 25), (bodies[1].Points.Min(p => p.R), bodies[1].Points.Max(p => p.R)));
        Assert.True(bodies[0].Points.Max(p => p.Z) < bodies[1].Points.Min(p => p.Z));
        // The washers seat at opposite ends
        Assert.Equal((-8, 8), (Seat(model, "Shaft"), Seat(model, "Housing")));
        Assert.Equal(new Box3(-25, -8, -25, 25, 8, 25), model.Recipe.Expected!.BoundsMm);
    }

    [Fact]
    public void ASpheredWasherIsFlatToD2ThenFallsAwayOnTheRadius()
    {
        var model = CatalogueShape.Build(Detail("999", "5.2", ("d1", "49"), ("D1", "22"), ("D2", "36"), ("R", "40")))!;
        var washer = Bodies(model)[1];

        Assert.Empty(model.Recipe.Validate());
        Assert.NotNull(washer.Arcs);
        Assert.Contains(new ProfilePoint(8, 18), washer.Points);
        var rim = washer.Points.Where(p => p.R == 25).Max(p => p.Z);
        Assert.Equal(8 - (Math.Sqrt((40 * 40) - (18 * 18)) - Math.Sqrt((40 * 40) - (25 * 25))), rim, 9);
    }

    [Fact]
    public void ADoubleDirectionBearingHasItsShaftWasherInTheMiddle()
    {
        var model = CatalogueShape.Build(Detail("999", "5.3", ("D1", "28"), ("B", "6")))!;
        var bodies = Bodies(model);

        Assert.Empty(model.Recipe.Validate());
        Assert.Equal(["Shaft Washer", "Housing Washer Back", "Housing Washer Front"], bodies.Select(b => b.Name));
        Assert.Equal((-3, 3), (bodies[0].Points.Min(p => p.Z), bodies[0].Points.Max(p => p.Z)));
        Assert.Equal((-3, 8), (Seat(model, "Shaft"), Seat(model, "Housing")));
    }

    [Fact]
    public void ATaperedBearingIsAConeInsideACup()
    {
        var model = CatalogueShape.Build(Detail("999", "8.1",
            ("d1", "34"), ("B", "15"), ("C", "12"), ("e", "0,3"), ("r1,2 min", "1"), ("r3,4 min", "1")))!;
        var bodies = Bodies(model);
        var (cone, cup) = (bodies.Single(b => b.Name == "Cone"), bodies.Single(b => b.Name == "Cup"));

        Assert.False(model.Envelope);
        Assert.Empty(model.Recipe.Validate());
        Assert.Equal((-8, 7), (cone.Points.Min(p => p.Z), cone.Points.Max(p => p.Z)));
        Assert.Equal((-4, 8), (cup.Points.Min(p => p.Z), cup.Points.Max(p => p.Z)));
        Assert.Equal(17, cone.Points.Max(p => p.R));
        var metal = cup.Outline(64);
        Assert.All(cone.Outline(64), p => Assert.False(Inside(metal, p)));
        Assert.Equal((-8, 8), (Seat(model, "Shaft"), Seat(model, "Housing")));
    }

    [Fact]
    public void ATaperedBearingWithoutItsContactAngleIsTheBoundaryRing()
    {
        var model = CatalogueShape.Build(Detail("999", "8.1", ("d1", "34"), ("B", "15"), ("C", "12")))!;

        Assert.True(model.Envelope);
        Assert.Single(Bodies(model));
    }

    [Fact]
    public void OtherStylesAreTheBoundaryRing()
    {
        var model = CatalogueShape.Build(Detail("999", "7.3"))!;

        Assert.True(model.Envelope);
        Assert.Single(Bodies(model));
        Assert.Empty(model.Recipe.Validate());
        Assert.Equal("SKF_NU_204_ECP-C3", CatalogueShape.FileStem("NU 204 ECP/C3"));
    }
}
