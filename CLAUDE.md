# FastenerStudio

Standard-part generator for CAD: you start a desktop program, it opens a page in the browser with a
robust menu and a 3D viewer, and it builds native parts in the CAD system (SOLIDWORKS first).
It replaces three working SOLIDWORKS VBA macros (in `reference/vba/`) that generate ISO fasteners,
rolling bearings and weldment profiles.

## Owner context
- Automotive mechanical design engineer (Australia, metric, AS/NZS + ISO + EN + some US standards),
  working with a design and manufacturing team. Uses SOLIDWORKS with PDM vaults.
- SOLIDWORKS version: **SOLIDWORKS 2026** (SLDWORKS.exe 34.2.1). Interop DLLs (reference from the install,
  never commit them): `C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist\`
  (`SolidWorks.Interop.sldworks.dll`, `SolidWorks.Interop.swconst.dll`).
- Other CAD systems to support later: **TODO - owner to confirm.** Installed on the dev machine:
  Autodesk Inventor 2027, Siemens NX (Designcenter student edition 2606).
- Claude Code cannot see SOLIDWORKS: after any change that affects geometry, ask the owner to run it
  and report back (screenshots of the part and the feature tree help).

## Architecture (decided)
```
Browser (React + TypeScript + three.js)  <--HTTP/JSON on localhost-->  FastenerStudio.exe (C# .NET 8)
                                                                              |
                                                     Core (CAD-neutral)  --> recipe --> CAD adapter --> SOLIDWORKS (COM)
```
- **Launcher / server**: C# .NET 8 (`net8.0-windows`), ASP.NET Core minimal API (Kestrel).
  Binds to `127.0.0.1` only. Starts, picks a free port, opens the default browser.
  Ships as one .exe with the built web files embedded (wwwroot).
- **Core** (`FastenerStudio.Core`, no CAD references at all):
  - standards data (ISO / EN / AS / AISC tables), validation, naming, grades, materials, properties;
  - produces a **neutral recipe**: an ordered list of high-level operations
    (revolve profile, extrude polygon, hex prism, cut, modelled thread, cosmetic thread, chamfer,
    fillet, circular pattern, mate reference / connection points, custom properties, material,
    appearance) in millimetres, with named reference points/faces instead of CAD selections.
  - also produces a **preview mesh** from the recipe (for the viewer), so the preview works with no
    CAD connected and looks the same for every CAD system.
- **Adapters** (`FastenerStudio.Cad.SolidWorks`, later `.Inventor`, `.NX` ...) implement an
  `ICadAdapter` interface: connect, capabilities, build(recipe) -> document, save, close,
  optional `GetMesh(document)` for an "exact preview" of the real CAD part.
  Each adapter declares its capabilities; the core falls back when one is missing
  (e.g. no modelled thread -> cosmetic; no mate references -> skip).
  Adapters own all unit / plane / template / material / property-name differences.
- **Web UI** (`web/`, Vite + React + TypeScript + three.js): menus, dependent dropdowns, validation
  messages from the core, presets, batch progress, viewer (instant preview from the core mesh;
  "exact preview" button = build in CAD and show its mesh).

## Build stages (do them in order, owner tests each in SOLIDWORKS before the next)
1. **Skeleton**: exe starts, opens the browser, page shows "connected to SOLIDWORKS <version>";
   a test button builds a simple cylinder part through the adapter.
2. **Stepping stone (optional, fast)**: the server writes the chosen settings to a JSON file and runs
   the existing VBA macro (`swApp.RunMacro2`), which exports STL for the viewer.
   Proves the menu + viewer before the port. Skip if stage 3 is going well.
3. **Fasteners, one family at a time**: port data + rules from `FastenerGenerator.bas` into the core,
   recipe builder per family, SOLIDWORKS adapter operations. Order: hex screw/bolt -> nuts -> washers
   -> socket head / button / countersunk -> set screws -> nyloc -> pins.
4. **Batch** (library generation with progress, skip/replace existing, PDM read-only handling).
5. **Bearings** (from `BearingGenerator.bas`), then **weldment profiles** (`ProfileGenerator.bas`).
6. **Second CAD adapter** (Inventor is the cheapest next one).

## Conventions
- All core geometry in **mm** (SOLIDWORKS API uses metres - convert only in the adapter).
- Never save automatically: single parts are built and left open; saving is an explicit choice.
- Validate everything before modelling; batch skips invalid combinations and reports them.
- File names follow the macros' scheme (see `docs/vba-porting-notes.md`), always include the pitch.
- Every value shown in the UI comes from the core (no standards data duplicated in TypeScript).
- Keep this file up to date with decisions and the current stage. Details go in `docs/`.

## Open decisions
- **.NET version**: the plan says .NET 8, but .NET 8 support ended Nov 2026. Recommend .NET 10 (LTS,
  runtime already installed). Confirm before Stage 1.
- Dev machine still needs the **.NET SDK** and **Node.js LTS** installed (only runtimes are present).

## Repository layout (planned; folders appear as stages land)
```
FastenerStudio.sln
src/FastenerStudio.App/            launcher + ASP.NET Core minimal API, embeds web/dist as wwwroot
src/FastenerStudio.Core/           CAD-neutral: standards data, validation, recipes, preview mesh
src/FastenerStudio.Cad.SolidWorks/ ICadAdapter for SOLIDWORKS (COM interop)
tests/FastenerStudio.Core.Tests/   xUnit; standards tables + recipe snapshots checked against the VBA
web/                               Vite + React + TypeScript + three.js
docs/                              porting notes, decisions (docs/adr/)
reference/vba/                     original macros = the spec (read-only)
```

## Current status
- Stage: **not started**. The VBA macros in `reference/vba/` are the working, debugged behaviour to match.

## Where to read more
- `docs/vba-porting-notes.md` - what each macro does, hard-won SOLIDWORKS API lessons, naming rules.
- `reference/vba/` - the macros (import-ready .bas modules + UserForm code). Treat as the spec.
