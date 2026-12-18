using System.Text;
using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Macros;

namespace FastenerStudio.App;

/// <summary>
/// The macro library. Only its own macros are run, named by id: the page sends setting values, never code or
/// paths, and every value is checked before it goes into the macro.
/// </summary>
internal static class MacroApi
{
    public static void MapMacros(this RouteGroupBuilder api)
    {
        MapNativeMacros(api);

        api.MapGet("/macros", () => new { MacroLibrary.Date, macros = MacroLibrary.All });

        api.MapGet("/macros/{id}", (string id) => MacroLibrary.Find(id) is { } macro
            ? Results.Ok(new { macro, settings = MacroLibrary.Settings(id), source = MacroLibrary.Source(id) })
            : Results.NotFound());

        api.MapPost("/macros/{id}/run", async (string id, MacroRunRequest request, CadWorker cad) =>
        {
            if (MacroLibrary.Find(id) is not { } macro)
            {
                return Results.NotFound();
            }

            if (!cad.SupportsMacros)
            {
                return Results.Problem(title: "Not available", detail: $"These are SOLIDWORKS macros: {cad.AdapterName} can’t run them.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var made = MacroLibrary.Text(id, request.Values);
            if (made.Text is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["macro"] = [.. made.Problems] });
            }

            // A new folder each time, so two runs never share a file
            var folder = Directory.CreateTempSubdirectory("FastLib-macro-").FullName;
            var path = Path.Combine(folder, macro.Id + ".swb");
            try
            {
                await File.WriteAllTextAsync(path, made.Text, Encoding.Latin1);
                await cad.Invoke(a =>
                {
                    a.RunMacro(path, FolderPicker.Bring);
                    return true;
                });
                return Results.Ok(new { ran = true });
            }
            catch (CadException ex)
            {
                return ApiSupport.CadProblem(ex);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Still in use: the macro hasn't finished. Windows clears its temporary folder in time
                }
            }
        });
    }

    /// <summary>The macros of the CAD system the request names, written for it and run by its adapter.</summary>
    private static void MapNativeMacros(RouteGroupBuilder api)
    {
        api.MapGet("/cad-macros", (CadWorker cad) => new
        {
            credit = "Ported from CodeStack’s SOLIDWORKS macros (Xarial, MIT licence)",
            macros = cad.NativeMacros.Select(m => m.Entry),
        });

        api.MapGet("/cad-macros/{id}", (string id, CadWorker cad) => cad.NativeMacros.FirstOrDefault(m => m.Entry.Id == id) is { } macro
            ? Results.Ok(new { macro = macro.Entry, settings = macro.Settings, source = "" })
            : Results.NotFound());

        api.MapPost("/cad-macros/{id}/run", async (string id, MacroRunRequest request, CadWorker cad) =>
        {
            if (cad.NativeMacros.FirstOrDefault(m => m.Entry.Id == id) is not { } macro)
            {
                return Results.NotFound();
            }

            var (values, problems) = macro.Resolve(request.Values);
            if (values is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["macro"] = [.. problems] });
            }

            try
            {
                var report = await cad.Invoke(a => a.RunNativeMacro(id, values, FolderPicker.Bring));
                return Results.Ok(new { ran = true, report });
            }
            catch (CadException ex)
            {
                // What the macro couldn't do (nothing selected, the wrong document) reads better without the step
                return ex.Step == "run macro"
                    ? Results.Problem(title: macro.Entry.Name, detail: ex.Message, statusCode: StatusCodes.Status400BadRequest)
                    : ApiSupport.CadProblem(ex);
            }
        });
    }
}

internal sealed record MacroRunRequest(Dictionary<string, string>? Values = null);
