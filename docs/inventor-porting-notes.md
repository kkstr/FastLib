# Inventor adapter notes

Lessons from `src/FastenerStudio.Cad.Inventor`, checked against Inventor Professional 2027.1.

## API
- ProgID `Inventor.Application`; interop `Bin\Public Assemblies\Autodesk.Inventor.Interop.dll` (referenced
  from the install, never committed).
- **Units are centimetres** (volume cm³). Convert only in the adapter.
- Origin work planes and axes are found by number, so the language doesn't matter: planes 1 = YZ, 2 = XZ,
  3 = XY; axes 1 = X, 2 = Y, 3 = Z.
- Sketch points are placed with `ModelToSketchSpace`. Curves that share a `SketchPoint` form a closed loop;
  no coincident constraints are needed. `Profiles.AddForSolid` treats inner loops as holes.
- A boss or cut away from the XY plane is sketched on an offset work plane.
- `PreciseRangeBox` gives exact extents (`RangeBox` is loose); mass properties need
  `Accuracy = k_VeryHigh` to pass the 1e-4 volume check.
- Set `SilentOperation` while building and saving, and put it back afterwards.
- A document's `InternalName` identifies it; `DisplayName` is the title and can be set while unsaved.

## Differences from SOLIDWORKS
- **No modelled thread** in the API (no such member in the interop). Every thread is Inventor's thread
  feature, which only knows the sizes in its table: a non-standard pitch leaves a plain cylinder and a
  warning. The page doesn't offer "Modelled thread" (`ICadAdapter.SupportsModelledThreads`). A real one
  would have to be a coil cut.
- **Weldment profiles** are SOLIDWORKS library parts; Inventor's frame generator uses Content Center
  families instead. Not supported (`SupportsProfiles`), so the tab is hidden.
- **One material per part**: the nyloc insert keeps the nut's material and only takes its colour.
- **Material names** differ; `InventorMaterials` maps them. Inventor has no AISI 316, VITON, EPDM or
  neoprene, so a near one is used and the build says so. Names are the English library's.
- **Mate references** are iMates: an Insert on the circular edge at the seating face, else a face mate and
  an axis mate (composite), or the axis alone.
- Properties are written as user defined iProperties; `Description` and `PartNo` also fill Inventor's
  Description and Part Number.
- Replacing a saved file makes Inventor keep the previous one in an `OldVersions` folder (its own setting).

## Icons
`Bin\InvAIRLookImages.dll` (the white and grey ribbon set) and `InvAIRLookColorImages.dll` are .NET
assemblies holding one `.resources` blob of `.ico` files. `InventorIcons` reads the blob without loading
the assembly. They are Autodesk's artwork: never copy them into the repo or the program.
