using FastenerStudio.Core.Batch;

namespace FastenerStudio.Core.Profiles;

public enum ProfileBatchScope
{
    /// <summary>Every size of the chosen type.</summary>
    Type,

    /// <summary>Every type of the chosen type's standard.</summary>
    Region,

    All,
}

/// <param name="TypeKey">The chosen type.</param>
/// <param name="Grade">For the chosen type only; the others keep their usual grade (as in the macro).</param>
/// <param name="TestMembers">Insert each saved file as a structural member.</param>
public sealed record ProfileBatchRequest(string TypeKey, ProfileBatchScope Scope = ProfileBatchScope.Type, string? Grade = null,
    bool TestMembers = false);

/// <summary>The list of profiles in a batch: standard catalogue sizes only.</summary>
public static class ProfileBatchPlanner
{
    public const string Extension = ".SLDLFP";

    public static IReadOnlyList<BatchItem> Plan(ProfileBatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ProfileCatalogue.Find(request.TypeKey) is not { } chosen)
        {
            return [];
        }

        var types = request.Scope switch
        {
            ProfileBatchScope.Type => [chosen],
            ProfileBatchScope.Region => ProfileCatalogue.Types.Where(t => t.Region == chosen.Region),
            _ => ProfileCatalogue.Types,
        };

        return [.. types.SelectMany(type => type.Sizes.Select(size => Item(
            ProfileEvaluator.Evaluate(new ProfileRequest(type.Key, size.Label, type == chosen ? request.Grade : null)),
            request.TestMembers)))];
    }

    private static BatchItem Item(ProfileEvaluation e, bool test)
    {
        var folder = Path.Combine(e.RegionFolder, e.TypeFolder);
        var fileName = e.FileStem + Extension;
        return new BatchItem(Path.Combine(folder, fileName), fileName, e.Problems, () => ProfileRecipe.Build(e))
        {
            SubFolder = folder,
            TestMember = test,
            EarlierFileName = e.EarlierFileStem + Extension,
        };
    }
}
