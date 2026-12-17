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
}

internal sealed record MacroRunRequest(Dictionary<string, string>? Values = null);
