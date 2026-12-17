using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.Core.Tests;

/// <summary>A modelled thread must not cut away the circle under the head that the mate reference uses.</summary>
public class MateStepTests
{
    private static PartRecipe Recipe(string type, double length, ThreadMode thread) =>
        FastenerCatalog.BuildRecipe(FastenerCatalog.Evaluate(new FastenerRequest(type, "M10", Length: length, ThreadMode: thread)));

    [Theory]
    [InlineData("iso4017", 40)] // hex screw, threaded all the way
    [InlineData("iso4762", 20)] // socket head, short enough to be threaded all the way
    public void Full_length_modelled_threads_get_the_step_after_the_thread(string type, double length)
    {
        var ops = Recipe(type, length, ThreadMode.Modelled).Operations.ToList();
        var thread = ops.FindIndex(o => o is ThreadFeature);
        var step = Assert.IsType<RevolveProfile>(ops[thread + 1]);

        Assert.Equal("Mate Step", step.Name);
        Assert.False(step.IsCut);
        Assert.Equal(-HexHeadRecipe.MateStepMm, step.Points.Min(p => p.Z));
        Assert.Equal(0, step.Points.Max(p => p.Z));
        Assert.Equal(5 + HexHeadRecipe.MateStepLipMm, step.Points.Max(p => p.R), 6);
    }

    [Theory]
    [InlineData("iso4014", 80, ThreadMode.Modelled)] // partial thread: the shank under the head is whole
    [InlineData("iso4017", 40, ThreadMode.Cosmetic)]
    [InlineData("iso4017", 40, ThreadMode.None)]
    [InlineData("iso10642", 20, ThreadMode.Modelled)] // countersunk: it mates on the top
    public void No_step_where_the_thread_leaves_the_head_alone(string type, double length, ThreadMode thread) =>
        Assert.DoesNotContain(Recipe(type, length, thread).Operations, o => o.Name == "Mate Step");
}
