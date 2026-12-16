using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.App;

/// <summary>What the fastener and profile endpoints share.</summary>
internal static class ApiSupport
{
    /// <summary>A full folder path as typed or pasted (quotes and all), or null.</summary>
    public static string? CleanFolder(string? text)
    {
        var folder = text?.Trim().Trim('"') ?? "";
        return folder.Length > 0 && Path.IsPathFullyQualified(folder) ? folder : null;
    }

    public static IResult CadProblem(CadException ex) => Results.Problem(
        title: string.IsNullOrEmpty(ex.Step) ? "CAD operation failed" : $"CAD operation failed at: {ex.Step}",
        detail: ex.Message,
        statusCode: StatusCodes.Status502BadGateway);

    /// <summary>The items with the extension of the CAD system that will save them.</summary>
    public static IReadOnlyList<BatchItem> ForCad(IReadOnlyList<BatchItem> items, CadWorker cad) =>
        [.. items.Select(i => i.WithExtension(cad.PartExtension))];

    /// <returns>Whether the batch started, and otherwise why not.</returns>
    public static async Task<(bool Started, IResult? Problem)> StartBatch(CadWorker cad, BatchService batch,
        IReadOnlyList<BatchItem> items, string? folder, bool replaceExisting)
    {
        if (folder is null || !Directory.Exists(folder))
        {
            return (false, Results.ValidationProblem(new Dictionary<string, string[]> { ["folder"] = ["Enter the full path of an existing folder, e.g. C:\\Fasteners"] }));
        }

        if (items.Count == 0)
        {
            return (false, Results.ValidationProblem(new Dictionary<string, string[]> { ["batch"] = ["There is nothing to build."] }));
        }

        var status = await cad.Invoke(a => a.GetStatus());
        if (!status.IsConnected)
        {
            return (false, Results.Problem(title: "Not connected", detail: status.Message, statusCode: StatusCodes.Status409Conflict));
        }

        return batch.TryStart(new BatchJob(items, folder, replaceExisting), cad)
            ? (true, null)
            : (false, Results.Problem(title: "A batch is already running", statusCode: StatusCodes.Status409Conflict));
    }
}
