using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Drawing;
using FastenerStudio.Core.Gears;
using FastenerStudio.Core.Recipes;

namespace FastenerStudio.App;

/// <summary>The Gears page. The kinds of gear, the values each asks for and everything worked out from them come
/// from the core.</summary>
internal static class GearApi
{
    public static void MapGears(this RouteGroupBuilder api)
    {
        api.MapGet("/gears", () => Results.Ok(new
        {
            Types = GearData.Types.Select(type => new
            {
                type.Id,
                type.Label,
                type.ShortName,
                type.Group,
                type.Fields,
                Materials = type.Materials.Select(m => new { m.Id, m.Label }),
                // A rack is one extrusion; the others need their teeth cut
                NeedsTeethCut = type.Kind != GearKind.Rack,
            }),
        }));

        api.MapPost("/gears/check", (GearRequest request, CadWorker cad) =>
        {
            var evaluation = GearEvaluator.Evaluate(request);
            return new { evaluation = Summary(evaluation, cad.PartExtension), sheet = evaluation.IsValid ? GearDrawingSheet.Build(evaluation) : null };
        });

        api.MapPost("/gears/build", async (GearRequest request, CadWorker cad) =>
        {
            var evaluation = GearEvaluator.Evaluate(request);
            if (!evaluation.IsValid)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["gear"] = [.. evaluation.Problems] });
            }

            if (evaluation.Type!.Kind != GearKind.Rack && !cad.SupportsGearTeeth)
            {
                return ApiSupport.CadProblem(new CadException("build", "Gear teeth can't be cut in this CAD system yet: build it in SOLIDWORKS."));
            }

            var recipe = GearRecipe.Build(evaluation);
            try
            {
                var result = await cad.Invoke(a => a.Build(recipe));
                var checks = recipe.Expected is not null && result.Measured is not null
                    ? GeometryCheck.Compare(recipe.Expected, result.Measured)
                    : [];
                return Results.Ok(new
                {
                    document = result.DocumentTitle,
                    fileName = evaluation.FileStem + cad.PartExtension,
                    checks,
                    warnings = result.Warnings,
                    featureTree = result.FeatureTree,
                });
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
        });
    }

    private static object Summary(GearEvaluation e, string extension) => new
    {
        valid = e.IsValid,
        e.Problems,
        e.Deviations,
        e.Designation,
        e.Standard,
        fileName = e.FileStem.Length > 0 ? e.FileStem + extension : "",
        material = e.MaterialLabel,
        cadMaterial = e.Material,
        Data = e.Data.Select(d => new { d.Label, d.Value }),
        Properties = e.Properties.Select(p => new { name = p.Key, value = p.Value }),
    };
}
