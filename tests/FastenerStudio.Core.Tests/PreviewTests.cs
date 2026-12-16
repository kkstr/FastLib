using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Preview;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

public class PreviewTests
{
    [Fact]
    public void Cylinder_mesh_is_exact_and_within_bounds()
    {
        var mesh = RecipeMesher.FromRecipe(TestParts.Cylinder(20, 50));
        Assert.False(mesh.Approximate);
        Assert.Equal(0, mesh.Indices.Length % 3);
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, (mesh.Positions.Length / 3) - 1));
        var zs = mesh.Positions.Where((_, i) => i % 3 == 2).ToList();
        Assert.Equal(0, zs.Min());
        Assert.Equal(50, zs.Max());
    }

    [Fact]
    public void Bolt_mesh_is_approximate_and_spans_head_to_tip()
    {
        var recipe = HexHeadRecipe.Build(HexFasteners.Evaluate(new FastenerRequest("iso4014", "M10", Length: 60)));
        var mesh = RecipeMesher.FromRecipe(recipe);
        Assert.True(mesh.Approximate); // thread and chamfers are left out
        var zs = mesh.Positions.Where((_, i) => i % 3 == 2).ToList();
        Assert.Equal(-60, zs.Min(), precision: 4);
        Assert.Equal(6.4, zs.Max(), precision: 4);
        var xs = mesh.Positions.Where((_, i) => i % 3 == 0).ToList();
        Assert.Equal(16 / Math.Sqrt(3), xs.Max(), precision: 4);
    }
}
