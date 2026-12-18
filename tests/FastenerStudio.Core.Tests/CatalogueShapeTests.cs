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

    private static List<string> Names(CatalogueModel model)
    {
        Assert.False(model.Envelope);
        Assert.Empty(model.Recipe.Validate());
        return [.. Bodies(model).Select(b => b.Name)];
    }

    [Fact]
    public void AnInsertBearingHasASpheredOuterRingAndItsInnerRingOffset()
    {
        var model = CatalogueShape.Build(Detail("999", "2.3",
            ("d1", "28"), ("d2", "33"), ("B", "20"), ("B1", "27"), ("C", "12"), ("s1", "17")))!;

        Assert.Equal(["Inner Ring", "Outer Ring", "Seal Back", "Seal Front", "Locking Collar"], Names(model));
        var (inner, outer, collar) = (Bodies(model)[0], Bodies(model)[1], Bodies(model)[4]);
        // B1 = 27 overall, s1 = 17 of it on the locking side of the raceway
        Assert.Equal((-10, 10), (inner.Points.Min(p => p.Z), inner.Points.Max(p => p.Z)));
        Assert.Equal((10, 17), (collar.Points.Min(p => p.Z), collar.Points.Max(p => p.Z)));
        Assert.Equal(25, outer.Outline(64).Max(p => p.R), 6);
        Assert.Equal(Math.Sqrt((25 * 25) - (6 * 6)), outer.Points.Max(p => p.R), 9);
    }

    [Fact]
    public void ACamFollowerIsAStudWithItsRoller()
    {
        // Bore is the stud (20), outside the roller (50), B overall (16)
        var model = CatalogueShape.Build(Detail("999", "16.1", ("B", "30"), ("C", "10")))!;

        Assert.Equal(["Stud", "Roller"], Names(model));
        var stud = Bodies(model)[0];
        Assert.Equal(30, stud.Points.Max(p => p.Z) - stud.Points.Min(p => p.Z), 9);
    }

    [Fact]
    public void ANeedleBearingIsAFlangedRingAndItsInnerRingWhereItHasOne()
    {
        Assert.Equal(["Outer Ring"], Names(CatalogueShape.Build(Detail("999", "7.3"))!));
        Assert.Equal(["Drawn Cup"], Names(CatalogueShape.Build(Detail("999", "7.2"))!));

        var ringed = CatalogueShape.Build(Detail("999", "7.4", ("F", "28")))!;
        Assert.Equal(["Outer Ring", "Inner Ring"], Names(ringed));
        Assert.Equal(14, Bodies(ringed)[1].Points.Max(p => p.R));
    }

    [Fact]
    public void RollerThrustWashersAreAsThickAsB()
    {
        var model = CatalogueShape.Build(Detail("999", "11.1", ("d1", "48"), ("D1", "22"), ("B", "4")))!;

        Assert.Equal(["Shaft Washer", "Housing Washer"], Names(model));
        Assert.Equal(-4, Bodies(model)[0].Points.Max(p => p.Z));
        Assert.Equal(4, Bodies(model)[1].Points.Min(p => p.Z));
    }

    [Fact]
    public void ASleeveUnitIsTheBasicBearingOnASleeve()
    {
        var unit = Detail("999 K", "9.3", ("B2", "24"));
        var basic = new CatalogueDetail(unit.Bearing with { Section = "9.1", Bore = 30 }, "Basic", 1,
            [new CatalogueFigure("d1", "d1", "mm", "36"), new CatalogueFigure("D1", "D1", "mm", "43")], []);

        var model = CatalogueShape.Build(unit, basic)!;

        Assert.Equal(["Inner Ring", "Outer Ring", "Sleeve"], Names(model));
        var sleeve = Bodies(model)[2];
        Assert.Equal((10, 15), (sleeve.Points.Min(p => p.R), sleeve.Points.Max(p => p.R)));
        Assert.Equal((-8, 16), (sleeve.Points.Min(p => p.Z), sleeve.Points.Max(p => p.Z)));
        // Without the basic bearing's line there is nothing to draw it from
        Assert.True(CatalogueShape.Build(unit)!.Envelope);
    }

    [Theory]
    [InlineData("999/DF")]
    [InlineData("999/DB")]
    public void AMatchedPairIsTwoBearingsWithinT(string designation)
    {
        // The set is 40 wide, each bearing 16: there is room between them
        var set = Detail(designation, "8.4") with { };
        set = set with { Bearing = set.Bearing with { Width = 40 } };
        var basic = Detail("999", "8.1", ("d1", "34"), ("B", "15"), ("C", "12"), ("e", "0,3"));

        var model = CatalogueShape.Build(set, basic)!;

        Assert.Contains("Left Cup", Names(model));
        Assert.Contains("Cup Spacer", Names(model));
        Assert.Contains("Cone Spacer", Names(model));
        Assert.Equal(-20, model.Recipe.Expected!.BoundsMm!.MinY, 9);
        Assert.Equal(20, model.Recipe.Expected.BoundsMm!.MaxY, 9);
    }

    [Theory]
    [InlineData("32007 X/DF", "32007 X")]
    [InlineData("32210T67.5/DB", "32210")]
    [InlineData("22210 EK", "22210 EK")]
    public void FindsTheBasicDesignation(string set, string basic) =>
        Assert.Equal(basic, CatalogueShape.BasicDesignation(set));

    [Theory]
    [InlineData("32008T41.5 X/DB", "32008 X")]
    [InlineData("32038 X/L4BDF", "32038 X")]
    [InlineData("T7FC 045T62/DTC10", "T7FC 045")]
    [InlineData("32260/DF", "32260")]
    public void FindsTheBasicDesignationOfEverySetKind(string set, string basic) =>
        Assert.Equal(basic, CatalogueShape.BasicDesignation(set));

    [Theory]
    [InlineData("8.7")]
    [InlineData("8.8")]
    public void ADoubleRowTaperedBearingIsTwoRowsWithinT(string section)
    {
        // 20 x 50 x 16 here; the table gives e, the rib and the cone width, and for TDO the cup width
        var model = CatalogueShape.Build(Detail("999", section, ("d1", "34"), ("B", "15"), ("C", "12"), ("e", "0,3")))!;

        Assert.Contains("Left Cup", Names(model));
        Assert.Contains("Right Cone", Names(model));
        Assert.Equal(-8, model.Recipe.Expected!.BoundsMm!.MinY, 9);
        Assert.Equal(8, model.Recipe.Expected.BoundsMm!.MaxY, 9);
    }

    [Fact]
    public void AFlangedCupStandsOutByTheTablesFlange()
    {
        var model = CatalogueShape.Build(Detail("999 R", "8.3", ("d1", "34"), ("B", "15"), ("C", "12"), ("e", "0,3"), ("D1", "56"), ("C1", "3")))!;

        var cup = Bodies(model).Single(b => b.Name == "Cup");
        Assert.Equal(28, cup.Points.Max(p => p.R));
        Assert.Equal(5, Seat(model, "Housing"));
        Assert.Empty(model.Recipe.Validate());
    }

    [Theory]
    [InlineData("7.5")]
    [InlineData("7.6")]
    [InlineData("7.7")]
    public void AlignmentAndCombinedNeedleBearingsHaveTheirOuterRing(string section)
    {
        var model = CatalogueShape.Build(Detail("999", section, ("F", "26")))!;

        Assert.Contains("Outer Ring", Names(model));
    }

    [Fact]
    public void ANeedleThrustBearingHasItsShaftWasherAtOneEnd()
    {
        var model = CatalogueShape.Build(Detail("999", "7.9", ("C1", "9"), ("C2", "6,5")))!;

        Assert.Equal(["Outer Ring", "Thrust Washer"], Names(model));
        Assert.Equal(8, Bodies(model)[1].Points.Max(p => p.Z));
        Assert.Equal(1.5, Bodies(model)[1].Points.Min(p => p.Z), 9);
    }

    [Fact]
    public void ANeedleThrustAssemblyIsItsCageAndNeedles()
    {
        var model = CatalogueShape.Build(Detail("999 TN", "12.1", ("Dw", "2"), ("Ea min", "26"), ("Eb max", "44")), null, options: new CatalogueOptions(true, false))!;

        Assert.False(model.Envelope);
        Assert.Contains("Cage", Bodies(model).Select(b => b.Name));
        Assert.Contains(model.Recipe.Operations.OfType<PatternedRevolve>(), p => p.CutsFrom is null);
    }

    [Fact]
    public void AnEncoderUnitHasItsSensorRingOverTheFace()
    {
        var model = CatalogueShape.Build(Detail("999", "17.1", ("d1", "28"), ("D1", "42"), ("D2", "46"), ("B1", "22")))!;

        Assert.Contains("Sensor Ring", Names(model));
        Assert.Equal(14, model.Recipe.Expected!.BoundsMm!.MaxY, 9);
    }

    [Fact]
    public void AnOilSealedUnitHasItsSealRingBeyondTheFace()
    {
        var model = CatalogueShape.Build(Detail("999", "1.2", ("d1", "29"), ("D1", "40"), ("D2", "46"), ("C", "20")))!;

        Assert.Contains("Oil Seal Unit", Names(model));
        Assert.Equal(12, model.Recipe.Expected!.BoundsMm!.MaxY, 9);
    }

    [Fact]
    public void AnInsertBearingOnASleeveAndAnExtendedInnerRingAreBuilt()
    {
        Assert.Contains("Inner Ring", Names(CatalogueShape.Build(Detail("999", "2.7", ("d1", "28"), ("B", "24"), ("C", "15"), ("B1", "35"), ("s1", "20,5")))!));
        var extended = CatalogueShape.Build(Detail("999 ETN9", "4.3", ("d1", "28"), ("B", "40"), ("C", "14")))!;
        Assert.Equal(["Inner Ring", "Outer Ring"], Names(extended));
    }

    [Fact]
    public void OtherStylesAreTheBoundaryRing()
    {
        var model = CatalogueShape.Build(Detail("999", "7.9"))!;

        Assert.True(model.Envelope);
        Assert.Single(Bodies(model));
        Assert.Empty(model.Recipe.Validate());
        Assert.Equal("SKF_NU_204_ECP-C3", CatalogueShape.FileStem("NU 204 ECP/C3"));
    }
}
