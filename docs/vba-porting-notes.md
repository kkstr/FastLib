# Porting notes from the VBA macros

The three macros in `reference/vba/` were built and debugged against real SOLIDWORKS use over many
iterations. They are the spec. This file records what they do and the lessons that cost time.

## 1. FastenerGenerator (most mature - port first)
- Metric ISO fasteners M2-M30, 26 types: hex screws/bolts (ISO 4017/4014/4018/4016, fine 8676/8765),
  flange bolt 4162, socket head 4762 (fine 12474), countersunk 10642, button head 7380-1/-2,
  set screws 4026-4029, nuts 4032/4035/4033/4034 (fine 8673/8675/8674), flange nut 4161,
  nyloc 7040 (fine 10512), washers 7089/7090/7092/7093-1/7094, dowel pins 2338 / 8734.
  A few of the macros' numbers were wrong and are not copied: nyloc heights from M10, three ISO 7093-1 washers and two
  thrust bearing corner radii. `MetricData` and `BearingData` say where the right ones come from.
- Pitch: coarse by default, +/- one step from the ISO 261 series offered; fine-pitch standards
  apply from M8 with ISO 261 pitches only; anything else is built and marked CUSTOM.
- Grades (8.8, 10.9, 12.9, A2-70, A4-80, nut class 8/10, 200 HV ...) in Description, a "Grade"
  property and the file name; stainless grades switch the material to AISI 304 / 316 unless the
  user chose another material.
- Basic/advanced: every standard dimension can be overridden; any change marks the part CUSTOM.
- Build order principle: threaded core first, then features that should bound it (head fills any
  groove past the shank end; tip/point chamfers and nut countersinks clip the thread ends).
- Modelled thread = SOLIDWORKS Thread feature (`CreateDefinition(swFmSweepThread)`), ending
  **up to the head's seating face** (not blind - blind crept into the head); cut type, Metric Die /
  Metric Tap, diameter and pitch overridden, offset for stop-short/overrun.
  Needs Tools > Options > File Locations > Thread Profiles to point at the .sldlfp thread profiles.
- Partially threaded bolts: thread length b per ISO 4014 rules; a **thread runout** cut along the
  thread end face (depth = sqrt((d/2)^2 - (0.95*d3/2)^2) + 0.2) finishes the thread; too-short
  partially threaded bolts offer the fully threaded screw instead.
- Hex heads: washer-face style - circular bearing face plus a revolved chamfer cut around the hex
  corners (both nut faces for nuts). Socket head: chamfer on the socket + fillet on the head edge.
- Nuts: thread runs through the whole nut; 120 deg countersinks both sides; optional washer face.
- Nyloc: nylon insert body coloured blue (appearance applied per body AND face, transparency 0),
  inside/outside diameters filleted on the nylon side.
- Mate reference "Fastener": coincident seating face + concentric thread/bore
  (enum names from swconst: `swMateReferenceType_default`, `swMateReferenceAlignment_Any`,
  `swMateReferenceAlignment_AntiAligned`).
- Custom properties: Description, Standard, Size, Grade, Pitch, Thread callout, ThreadType, Length,
  ThreadLength, Tolerance (pins m6), material.
- Single part: built, then asks "Save ...?" (never saves on its own). Batch: every size and standard
  length (+ optional fine pitches), skip or replace existing, read-only (PDM checked-in) files untouched.
- Latest addition: window with a 3D preview (scratch part + SaveBMP picture), "Build" keeps the
  preview part when settings are unchanged. The new app replaces this with the browser viewer.

## 2. BearingGenerator
- Deep groove 60/62/63 (open, 2Z, 2RS), angular contact 72B/73B, cylindrical roller NU2/NU3,
  thrust 511/512. ISO 15 / ISO 104 boundary dimensions (d, D, B, r), bore codes 00-20.
- Internal design: deep groove ball dia dw = 0.295(D-d) rounded to 0.05, capped at 0.62B;
  z = Int(0.62*pi*dm/dw) (0.78 for angular contact). 6204 -> 7.95 mm x 8 balls.
- Corners filleted (not chamfered); one ball/roller revolved then circular-patterned about an axis at
  Front ∩ Right planes (fallbacks: older pattern call, then individual revolves).
- Bodies coloured opaque (rollers were transparent until transparency was set to 0 per body + face).
- Optional simplified envelope; mate references "Shaft" and "Housing".
- Ported so far: the simplified envelope only. Differences: the supplier's designation suffixes, the supplier
  name in front of the file name (`SKF_6204-2Z_SIMPLE`), and a "Supplier" property.

## 3. ProfileGenerator (weldment profiles, newest, least tested in SOLIDWORKS)
- Saves `.SLDLFP` library feature parts in `<root>\<Standard>\<Type>\<Size>.SLDLFP`
  (select the profile sketch, then `SaveAs` .SLDLFP). 88 types / 1446 sizes: AU (AS/NZS), EU (EN),
  US (AISC/ASME), Aluminium. CHS/SHS/RHS, UB/UC/TFB/IPE/IPN/HEA/HEB/HEM/W, tees, channels, angles,
  cold-formed, C/Z purlins, strut, bars, timber/LVL/glulam/I-joist, ducts (round/rect/flat oval
  with insulation), T-slot (simplified).
- One closed sketch on the Front Plane; corners are tangent arcs computed in code (`LoopGeom`);
  origin at the bounding-box centre; extra sketch points for pierce points (bbox, centroid, shear centre).
- Section properties computed from the outline (polygon formulas with sampled arcs): A, Ix, Iy, Zx,
  Zy, rx, ry, principal values; checked against published tables (within ~1-2%).
- CSV import/export of the catalogue; experimental "one file per type, sizes as configurations"
  (separate sketches suppressed per configuration - unproven) and a structural-member test.
- Porting note: weldment profiles are SOLIDWORKS-specific; Inventor (Frame Generator / Content
  Center) and NX need their own approach - plan this per CAD system.

## SOLIDWORKS API lessons (apply in the C# adapter)
- API units are **metres** (macros use `MM = 0.001`).
- **Output arguments must be real typed variables** (VBA Error 13 on `Save3` / `SaveAs` when literals
  were passed). In C# use early-bound interop with `ref int errors, ref int warnings`.
- **Don't select by screen/model coordinates** ("could not select edge at coordinate" failures).
  Find edges/faces by topology instead (circular edge of a given radius, cylindrical face of a given
  radius, planar face at a given Z) - see `FindCircularEdge`, `FindCylFace`, `FindPlaneFaceAt`.
- Base planes found by **feature order** (1st/2nd/3rd RefPlane), not by name, so templates in other
  languages work.
- Sketch with `AddToDB = true` (no snapping/inference) and merge coincident end points explicitly.
- Template: remembered path; fall back to the SOLIDWORKS default part template preference.
- Files in a PDM vault are read-only when checked in: test attributes, never overwrite them, report.
  (`Dir()` in VBA missed read-only files - use attributes.)
- Check `IsOpenDoc` before replacing a file.
- Materials by SOLIDWORKS library name; warn (don't fail) if the name isn't found.
- Appearances: set colour per body and per face with transparency 0, or some show see-through.
- Revolve profiles are drawn on the Right Plane; fastener axis is model Z.
  The macro probes which way sketch X runs along model Z (`EnsureSide`, a throw-away cut). The C# adapter
  reads it from `Sketch.ModelToSketchTransform` instead (`SketchXPerModelZ`) - no probe feature.

## C# adapter lessons (new app)
- `Marshal.GetActiveObject` does not exist in .NET 5+; `ComInterop.GetActiveObject` calls
  `CLSIDFromProgID` + `GetActiveObject` directly. ProgID `SldWorks.Application` (version-independent).
- Interop DLLs are referenced with `EmbedInteropTypes=true`: use interfaces (`ISldWorks`, `ModelDoc2`),
  not coclasses. The compiler checks every API name and signature, so a clean build means the calls exist.
- `RevisionNumber()` "34.2.1" = SOLIDWORKS 2026 SP2.1 (major + 1992).
- Exact extents: `Body2.GetExtremePoint(dir)`; `GetBodyBox` can be loose on curved bodies.
- `InsertMateReference2` wants `Entity`: cast `Face2` with `(Entity)face` (COM QueryInterface).
- `InsertCosmeticThread3` end type has no swconst enum in the interop: 0 = blind (as in the macro).
- Thread feature: `CreateDefinition(swFmSweepThread)` -> `ThreadFeatureData`; setting `Type`/`Size` can
  throw if the profile name differs, so it is caught - diameter and pitch are overridden anyway.
  Worked first time on SOLIDWORKS 2026 with the default Thread Profiles location.
- Front Plane sketches: points are mapped through `ModelToSketchTransform`, and the extrude direction
  comes from the sketch normal, so template orientation doesn't matter.
- `FeatureCut4` cuts *against* the sketch normal by default (`FeatureExtrusion2` bosses go along it), so
  cuts pass the opposite `Dir`. Its start offset (`swStartOffset`) was measured along the normal. A cut
  going the wrong way can hide inside the part as a sealed cavity. Volume and extents can be identical to
  the right part (the countersunk socket was), so the check also counts face shells (`CountShells`).
- Set screws: the modelled thread runs one pitch past the point end (`ThreadFeature.OverrunMm`,
  `EndConditionOffsetReverse = false`), so it doesn't stop short of the point.
- Body materials: `IBody2.SetMaterialProperty` (and `SetMaterialIdName2`) report success on SOLIDWORKS 2026
  SP2.1 Student but apply nothing - name reads blank and the mass is unchanged. The colour (feature and
  face appearance) does apply. The adapter warns.
- Speed: redrawing the screen and feature tree made each feature take about 1 s. `QuietUpdates`
  (`CommandInProgress`, `EnableFeatureTree`, `EnableGraphicsUpdate`) brought it to about 0.25 s; always
  restore them, also when a build fails.
- Matching faces with `ISldWorks.IsSame` in a loop is very slow (5 s for a socket screw). Number them with
  `Face2.SetFaceId` and read the neighbour's `GetFaceId`.
- `ModelDoc2.SetTitle2` names a new, unsaved part (dots in the name are fine). Saving a part under a name
  works while another unsaved part is titled with that name; replacing a *file* that is open does not.
- `InsertMateReference2` returned nothing once in about eight identical M30 builds (cause unknown);
  the adapter rebuilds and tries once more before warning.
- **A mate reference with its own name only mates to the same name on the other part.** The macro's
  "Fastener" (and "Shaft" / "Housing") therefore snapped bolt to nut but did nothing on a plate (owner,
  2026-12-17). The adapter names it "Default" and gives it **only the circular edge on the seating face**,
  as the owner's working parts have it: dropped on a hole edge that gives concentric + coincident (peg in
  hole). A part without such an edge (a pin) gets its cylinder. Parts saved before this need building again.
- **`InsertMateReference2` ticks "Create mates only when names match"** (SOLIDWORKS 2026; the owner found it
  ticked), and there is no argument, property or user setting for that box. Such a reference mates to
  nothing on a plate. SOLIDWORKS' own command leaves it unticked, so the adapter preselects the edge and
  runs `swCommands_MateReference` then `swCommands_PmOK` (about 2 s a part, no pauses needed). The new part
  must be the active document, with screen updates back on. A ticked box doesn't carry over to the next one.
- **A modelled thread up to the head destroys that edge** (the M10 x 40 ISO 4017 was left with a cylinder
  and a face). The recipe puts a 0.1 mm "Mate Step" back under the head, 0.01 mm proud of the shank: at
  exactly the shank radius the thread's surface (about 0.001 mm proud) still left the circle broken.
- A SOLIDWORKS started over COM answers calls before it has finished loading and is not yet findable by
  `GetActiveObject` from another process: wait for `StartupProcessCompleted` after starting it.
- **Never hold COM references between calls** (`ISldWorks`, documents, features): an outside reference can
  keep SOLIDWORKS running after the user closes it. The adapter collects them after every operation and
  remembers built parts by process id + title.
- A crashed or half-closed SOLIDWORKS can stay running and still answer COM. Only attach to a process with
  a *titled* visible window (it can own a 0x0 "Internet Explorer_Hidden" window that counts as visible),
  and find it by its ROT moniker `SolidWorks_PID_<pid>` - `GetActiveObject` may return the hidden one.
- Cosmetic threads are sub-features of the feature that owns the edge, not top-level tree items.
- Name every sketch the code creates (`<feature> Sketch`), including the runout's convert-entities sketch.

- Weldment profiles (`.SLDLFP`): draw one sketch on the Front Plane, select it, `Extension.SaveAs` with the
  `.sldlfp` name. No "Material" link property. The structural member test
  (`InsertWeldmentFeature`, `CreateStructuralMemberGroup`, `InsertStructuralWeldment5`) works with the saved
  file still open; `StructuralMemberGroup.Segments` and the group list take `DispatchWrapper[]`.
- Check a profile sketch by curve count and total length (`SketchSegment.GetLength`), and the saved file by
  member volume = exact area x length.
- Merging sketch points: read each point's position once. Reading through COM inside the pair loop is slow
  on T-slot and strut outlines.

## Gears (learned in the C# port; no macro)
- A twisted tooth space is `InsertCutSwept5` along a straight path on the axis with
  `swTwistControlConstantTwistAlongPath` and the twist in radians. **It ignores the sign of the twist** (always
  right-handed): for a left hand, set `D1ReverseTwistDir` on the feature's `SweepFeatureData` afterwards and
  `ModifyDefinition`.
- The swept surface is approximated: allow about 0.1 % on volume and 0.01 mm on extents.
- A part with hundreds of faces is very slow to walk over COM unless `ISldWorks.CommandInProgress` is true
  (a gear's measurement: 14 s down to 0.4 s). Set it around searching and measuring, not only around building.

## Naming
- Fastener file stem is a **short code** (BT bolt / screw of any kind, NT nut, FW washer, PN pin), size, **pitch always**,
  length and grade: `BT_M10x1.5x50_8.8_HB` (a short type tag ends the name, so no two types share one). **Changed from the macro 2026-12-18 (owner)**: the macro started with the standard
  (`ISO4014_M10x1.5x50_8.8`); the standard was crowding the feature tree and is now in the Description property
  (`HEX HEAD BOLT M10 x 50 - 8.8 - ISO 4014`) and the Standard property. Files from the macro are not recognised as the
  same part. **Consequence**: parts of different standards with the same code, size, length and grade (a hex bolt and a
  socket cap screw M10x50 12.9) get the same file name.
- Profiles: `<size>_<type>_<standard>[_CUSTOM][_INS<n>].SLDLFP` in `<Standard folder>\<Type folder>\`, such as
  `26.9x2.0_CHS_AS-NZS1163`. **Changed from the macro 2026-12-25 (owner: "weldments include standard")**: 502 profiles shared a name
  with another. The type is left out when the size has it (`150UB14.0_AS-NZS3679.1`, `HSS2x1x0.125_ASTM-A500`), and strut and T-slot,
  which have no standard, get their region's folder (`41x41x2.5_Strut_AS-NZS`). `Core/Profiles/ProfileNames`; a test holds the whole
  catalogue against itself and the other parts. The catalogue and an own-sizes CSV hold the size only. Files from the macro, or
  from before that date, are not recognised as the same profile: they stay, and the page mentions them.
