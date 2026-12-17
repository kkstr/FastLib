namespace FastenerStudio.Core.Bearings.Catalogue;

// The owner's own copy of the SKF catalogue, as read from it. It stays on their computer: nothing here is
// part of the program or its repository.

public sealed record CatalogueColumn(string Symbol, string Unit, string Title);

/// <summary>A bearing printed on a row. Popular = marked with the catalogue's triangle. Column is the table
/// column it came from, whose title says which variant it is ("tapered bore", "with a snap ring").</summary>
public sealed record CatalogueDesignation(string Name, bool Popular, int Column);

/// <summary>One line of a table: the bearings on it and the figure under each column (null if none).</summary>
public sealed record CatalogueRow(int Page, IReadOnlyList<CatalogueDesignation> Designations, IReadOnlyList<string?> Values);

/// <summary>A style of bearing, e.g. section "1.3", "Single row deep groove ball bearings with a snap ring
/// groove". A section has more than one table if its pages have different columns.</summary>
public sealed record CatalogueTable(
    string Section, string Title, IReadOnlyList<CatalogueColumn> Columns, IReadOnlyList<CatalogueRow> Rows);

public sealed record BearingCatalogue(IReadOnlyList<CatalogueTable> Tables)
{
    /// <summary>The number of designations, not of rows.</summary>
    public int Count() => Tables.Sum(t => t.Rows.Sum(r => r.Designations.Count));
}
