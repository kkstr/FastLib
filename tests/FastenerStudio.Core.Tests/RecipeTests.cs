using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class RecipeTests
{
    [Fact]
    public void Cylinder_recipe_is_valid_and_expects_pi_r2_l()
    {
        var recipe = TestParts.Cylinder(20, 50);

        Assert.Empty(recipe.Validate());
        Assert.NotNull(recipe.Expected);
        Assert.Equal(Math.PI * 10 * 10 * 50, recipe.Expected.VolumeMm3!.Value, precision: 6);
        Assert.Equal(new Box3(-10, -10, 0, 10, 10, 50), recipe.Expected.BoundsMm);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(-5, 50)]
    [InlineData(20, 0)]
    [InlineData(double.NaN, 50)]
    [InlineData(20, TestParts.MaxLengthMm + 1)]
    public void Cylinder_rejects_bad_sizes(double d, double l)
    {
        Assert.NotEmpty(TestParts.ValidateCylinder(d, l));
        Assert.Throws<ArgumentException>(() => TestParts.Cylinder(d, l));
    }

    [Fact]
    public void Revolve_volume_matches_cone_formula()
    {
        // Cone: radius 6 at Z=0 tapering to a point at Z=9 -> (1/3)πr²h
        var cone = new RevolveProfile("Cone", [new(0, 0), new(9, 0), new(0, 6)]);
        Assert.Equal(Math.PI * 36 * 9 / 3, cone.Volume(), precision: 9);
    }

    [Fact]
    public void Revolve_volume_ignores_winding_direction()
    {
        ProfilePoint[] ccw = [new(0, 0), new(10, 0), new(10, 4), new(0, 4)];
        var a = new RevolveProfile("A", ccw);
        var b = new RevolveProfile("B", ccw.Reverse().ToArray());
        Assert.Equal(a.Volume(), b.Volume(), precision: 9);
    }

    [Fact]
    public void Revolve_rejects_negative_radius_and_degenerate_profiles()
    {
        Assert.NotEmpty(new RevolveProfile("Neg", [new(0, 0), new(5, -1), new(0, 3)]).Validate());
        Assert.NotEmpty(new RevolveProfile("Flat", [new(0, 0), new(5, 0), new(10, 0)]).Validate());
        Assert.NotEmpty(new RevolveProfile("Two", [new(0, 0), new(5, 1)]).Validate());
        Assert.NotEmpty(new RevolveProfile("Dup", [new(0, 0), new(0, 0), new(5, 1), new(0, 3)]).Validate());
    }

    [Fact]
    public void Recipe_rejects_duplicate_operation_names()
    {
        var op = new RevolveProfile("Body", [new(0, 0), new(5, 0), new(0, 3)]);
        var recipe = new PartRecipe("X", [op, op], new Dictionary<string, string>());
        Assert.Contains(recipe.Validate(), e => e.Contains("more than once", StringComparison.Ordinal));
    }

    [Fact]
    public void Geometry_check_passes_exact_and_flags_wrong_side()
    {
        var expected = TestParts.Cylinder(20, 50).Expected!;
        var exact = new MeasuredGeometry(expected.VolumeMm3!.Value, expected.BoundsMm, 1, 1);
        Assert.All(GeometryCheck.Compare(expected, exact), c => Assert.True(c.Pass, c.Name));

        // Built along -Z instead of +Z: same volume, wrong place
        var flipped = exact with { BoundsMm = new Box3(-10, -10, -50, 10, 10, 0) };
        var failed = GeometryCheck.Compare(expected, flipped).Where(c => !c.Pass).Select(c => c.Name).ToList();
        Assert.Equal(["Z min (mm)", "Z max (mm)"], failed);

        // A socket cut the wrong way ends up sealed inside: same volume, same extents, one more surface
        var buried = exact with { ShellCount = 2 };
        Assert.Equal(["Sealed cavities"], GeometryCheck.Compare(expected, buried).Where(c => !c.Pass).Select(c => c.Name));
    }
}
