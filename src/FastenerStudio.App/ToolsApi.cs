using FastenerStudio.Core.Fasteners;
using FastenerStudio.Core.Search;
using FastenerStudio.Core.Tools;

namespace FastenerStudio.App;

/// <summary>The Tools page: calculators that need no CAD system. Everything shown comes from the core.</summary>
internal static class ToolsApi
{
    public static void MapTools(this RouteGroupBuilder api)
    {
        api.MapGet("/search", (string? q) => PartSearch.Find(q));

        api.MapGet("/tools/fits", () => Results.Ok(new
        {
            holeLetters = LimitsAndFits.HoleLetters,
            shaftLetters = LimitsAndFits.ShaftLetters,
            firstGrade = LimitsAndFits.FirstGrade,
            lastGrade = LimitsAndFits.LastGrade,
            maxSize = LimitsAndFits.MaxSize,
            common = LimitsAndFits.CommonFits.Select(f => new { f.Hole, f.Shaft }),
        }));

        api.MapPost("/tools/fits", (FitRequest request) => LimitsAndFits.Evaluate(request.Size, request.Hole ?? "", request.Shaft ?? ""));

        api.MapGet("/tools/holes", () => Results.Ok(new
        {
            sizes = HoleSizes.Sizes.Select(s => new
            {
                label = s.Label,
                coarse = s.CoarsePitch,
                fine = MetricData.FinePitches(s.Label),
            }),
        }));

        api.MapJoint();

        api.MapPost("/tools/holes", (HoleRequest request) =>
            HoleSizes.Answer(request.Size ?? "", request.Pitch) is { } answer ? Results.Ok(answer) : Results.NotFound());
    }

    private static void MapJoint(this RouteGroupBuilder api)
    {
        api.MapGet("/tools/joint", () => Results.Ok(new
        {
            sizes = HoleSizes.Sizes.Select(s => new { label = s.Label, coarse = s.CoarsePitch, fine = MetricData.FinePitches(s.Label) }),
            classes = JointCheck.Classes.Select(c => new { id = c.Id, minTensile = c.MinTensile, proof = c.Proof, testStress = c.TestStress, note = c.Note }),
            materials = JointCheck.TappedMaterials.Select(m => new { id = m.Id, label = m.Label, factor = m.Factor }),
            friction = JointCheck.FrictionPresets.Select(f => new { label = f.Label, k = f.K }),
        }));

        api.MapPost("/tools/joint", (JointRequest request) => JointCheck.Evaluate(request));
    }

    private sealed record FitRequest(double Size, string? Hole, string? Shaft);

    private sealed record HoleRequest(string? Size, double? Pitch);
}
