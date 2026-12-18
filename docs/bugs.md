# Known bugs and doubts

Reported by the owner, not yet looked into. Remove an entry when it is fixed or shown to be right.

## Bearing masses in the catalogue lists look too high (2026-12-18)

The owner doubts the masses the SKF list shows (a screenshot of the list sorted by mass, in grams: 0.03, 0.1, 0.1,
0.1, 0.2, 0.3 ... 1.5 g for the lightest rows, with W 618/1 at the top of the drawing). The masses come from the
catalogue's mass column (`CatalogueIndex`, `CatalogueReader`, `TableReader`), stored in kg and shown in grams.

To check when it is picked up:
- compare a handful of bearings with SKF's own pages (figures from the owner's copy, never from memory);
- the unit conversion: a column printed in `g` is divided by 1000 when read, a `kg` column is kept as is; a
  table whose unit line was misread (kg vs g) would be off by 1000, and a misplaced decimal comma by 10 or 100;
- NSK's `Grams` / `ClosedGrams` columns (kind "grams", unit "kg") go through a separate path in `NskReader`;
- the drawing's title block and weight use the same figure, so they would be wrong too.
