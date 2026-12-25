# FastLib

Called FastenerStudio until 2026-12-17 (owner renamed it). Everything seen says FastLib; project names, folders,
namespaces and `FASTENERSTUDIO_SETTINGS_DIR` keep the first name. Don't write the old name into anything a user sees.

Standard-part generator for CAD: you start a desktop program, it opens a page in the browser with a
robust menu and a 2D technical drawing of the part, and it builds native parts in the CAD system (SOLIDWORKS first).
It replaces three working SOLIDWORKS VBA macros (in `reference/vba/`) that generate ISO fasteners,
rolling bearings and weldment profiles.

## Owner context
- Automotive mechanical design engineer (Australia, metric, AS/NZS + ISO + EN + some US standards),
  working with a design and manufacturing team. Uses SOLIDWORKS with PDM vaults.
- SOLIDWORKS version: **SOLIDWORKS 2026** (SLDWORKS.exe 34.2.1). Interop DLLs (reference from the install,
  never commit them): `C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist\`
  (`SolidWorks.Interop.sldworks.dll`, `SolidWorks.Interop.swconst.dll`).
- Second CAD system: **Autodesk Inventor 2027** (on the dev machine; an education licence). Siemens NX
  (Designcenter student edition 2606) is also installed, for later.
- Claude Code cannot see SOLIDWORKS: after any change that affects geometry, ask the owner to run it
  and report back (screenshots of the part and the feature tree help).

## Architecture (decided)
```
Browser (React + TypeScript, SVG drawing)  <--HTTP/JSON on localhost-->  FastLib.exe (C# .NET 10)
                                                                              |
                                                     Core (CAD-neutral)  --> recipe --> CAD adapter --> SOLIDWORKS (COM)
```
- **Launcher / server**: C# .NET 10 LTS (`net10.0-windows`; Core is plain `net10.0`), ASP.NET Core minimal API (Kestrel).
  Binds to `127.0.0.1` only. Starts on port 5137 (2026-12-18, owner: so the page can be bookmarked; any free
  port if something else has it), opens the default browser.
  Ships as one .exe with the built web files embedded (wwwroot).
- **Core** (`FastenerStudio.Core`, no CAD references at all):
  - standards data (ISO / EN / AS / AISC tables), validation, naming, grades, materials, properties;
  - produces a **neutral recipe**: an ordered list of high-level operations
    (revolve profile, extrude polygon, hex prism, cut, modelled thread, cosmetic thread, chamfer,
    fillet, circular pattern, mate reference / connection points, custom properties, material,
    appearance) in millimetres, with named reference points/faces instead of CAD selections.
  - also produces the **2D drawing** of each part (`Drawing/`: lines, hatching, dimensions, title block
    in sheet millimetres), so it works with no CAD connected and looks the same for every CAD system.
- **Adapters** (`FastenerStudio.Cad.SolidWorks`, `.Inventor`, later `.NX` ...) implement an
  `ICadAdapter` interface: connect, capabilities, build(recipe) -> document, save, close,
  optional `GetMesh(document)` for an "exact preview" of the real CAD part.
  Each adapter declares its capabilities; the core falls back when one is missing
  (e.g. no modelled thread -> cosmetic; no mate references -> skip).
  Adapters own all unit / plane / template / material / property-name differences.
- **Web UI** (`web/`, Vite + React + TypeScript): SOLIDWORKS-like ribbon and tabs, dependent dropdowns,
  validation messages from the core, batch progress, and the drawing sheet (SVG, pan / zoom / print).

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
5. **Weldment profiles** (`ProfileGenerator.bas`), then **bearings** (`BearingGenerator.bas`).
   Order swapped by the owner (2026-12-16): bearings need more work from the owner first.
6. **Second CAD adapter** (Inventor is the cheapest next one).

## Conventions
- All core geometry in **mm** (SOLIDWORKS API uses metres - convert only in the adapter).
- Never save automatically: single parts are built and left open; saving is an explicit choice.
- Validate everything before modelling; batch skips invalid combinations and reports them.
- File names follow the macros' scheme with one change (see `docs/vba-porting-notes.md`), always include the pitch. **Fasteners
  start with a short code, not the standard** (2026-12-18, owner: the feature tree was crowded): BT bolt / screw (every kind, incl.
  flange, socket, set screws), NT nut, FW washer, PN pin (`FastenerType.Prefix`); the standard is in the Description
  (`... - 8.8 - ISO 4014`). **A short type tag ends the name, after the grade** (2026-12-18: 68 % of names were shared between types, e.g. a hex bolt, a socket head screw and a set screw of one size, length and grade; a vault holds one file of a name): `BT_M10x1.5x40_8.8_HB` (`FastenerType.Tag`: HS/HB hex screw/bolt, HSC/HBC grade C, FB flange bolt, SH socket head, CS countersunk, BH/BC button, SSF/SSN/SSD/SSC set screws; nuts H, TH, H2, HC, FL, NY; washers N, NC, S, L, XL; pins none, their grades differ). `FileNameTests` sweeps every type, size, length, pitch and grade and fails on any shared name: give a new type a tag.
- Every value shown in the UI comes from the core (no standards data duplicated in TypeScript).
- Keep this file up to date with decisions and the current stage. Details go in `docs/`.

## Decisions log
- 2026-12-16: **.NET 10 LTS** instead of .NET 8 (8 went out of support Nov 2026). SDK pinned in `global.json`.
- 2026-12-16: Repo is **public, MIT licence**: the macros contain only published standards data, no company data.
- 2026-12-16: Strict build: warnings are errors, latest recommended analyzers (`Directory.Build.props`).
  Rule exceptions live in `.editorconfig` with a reason.
- 2026-12-16: **Geometry self-check**: every recipe builder states its expected solid (volume, exact
  extents); the adapter measures the built part (mass properties + `GetExtremePoint`) and the core
  compares. This is how Claude verifies geometry without seeing SOLIDWORKS; the owner still checks the
  feature tree and looks. It also counts sealed cavities (must be 0): a socket cut into the part instead
  of out of it passed volume and extents, and the owner found it with a section view.
- 2026-12-16: Fastener geometry convention (same as the macro): axis = model Z, seating face under the
  head at z = 0, head to +Z, shank to -Z. Hex corner on +X.
- 2026-12-16: Each build returns its feature tree, so the build order can be checked without SOLIDWORKS.
- 2026-12-16: The SOLIDWORKS adapter holds **no COM references between calls** and attaches only to a
  SOLIDWORKS with a visible titled window (a crashed hidden instance was receiving builds).
- 2026-12-16: All CAD calls go through `CadWorker`: one dedicated STA thread, one call at a time.
  (2026-12-17) One worker per CAD system; every request names its system (header `X-Cad`, or `?cad=` for
  pictures; none = SOLIDWORKS), so the server holds no "current CAD" (`CadRouter`).
  (2026-12-17) A call gets no answer after 5 minutes -> `CadException` (a batch stops); `/cad/status` answers
  with the last status while a call runs, and the page asks one at a time, so polls never queue up.
- 2026-12-18: **The page is opened as `http://fastlib.localhost:5137`** (owner: a name, not the numbers). Browsers resolve
  any `*.localhost` themselves (RFC 6761), so no hosts file or administrator; Windows' own resolver does not, so only
  browsers can use it (`Browser.Friendly` in `App/Desktop.cs`). Kestrel still binds 127.0.0.1 only. Checked in Edge.
  The port stays: dropping it needs port 80, which something else (IIS, Skype...) may hold.
- 2026-12-17: The server answers only to the host names localhost / 127.0.0.1 (and fastlib.localhost), and refuses any POST whose
  Origin isn't its own page (stops other web sites driving it). Nor can another page show it in a frame (2026-12-25). All in `LocalOnly.cs`.
- 2026-12-24: **FastLib works around PDMLite** (owner): it is used by itself where it is installed, and parts are saved into its vault. Everything goes through PDMLite's own programs, never its server or key. See `docs/pdm-features.md`.
- 2026-12-16: CI (GitHub Actions) builds/tests **Core + web only**: the SOLIDWORKS adapter and the app need
  the interop DLLs from a local SOLIDWORKS install. Build those locally.
  (2026-12-25, Claude's proposal) `tests/FastenerStudio.App.Tests` compiles in the app's files for saving, batches and Library Set-up, which need no CAD system, and runs in CI too, with a fake SOLIDWORKS and a fake PDMLite.
- 2026-12-25 (Claude's proposal, after a review): **what is somebody's own is never replaced**. A part that is checked out here with changes, or
  may have them, is refused in the plan and in the save, also with the check-in tick off (owner). Only what FastLib itself saved and could not check in may be saved again.
- 2026-12-25: some tables differ from the macros on purpose, corrected against the standards or catalogues; the source is beside each in `MetricData` and `BearingData`.

## Commands
- Editing files with a Python script fed through bash stdin: set `PYTHONIOENCODING=utf-8` first, or non-ASCII text (curly quotes) becomes mojibake (`â€™`) in the source. In TSX text a `\u2019` is not an escape: write the character.
- Build everything (needs SOLIDWORKS and Inventor installed): `dotnet build FastLib.sln`
- Core tests: `dotnet test tests/FastenerStudio.Core.Tests`
- Tests of the app's own rules (saving through the vault, Library Set-up): `dotnet test tests/FastenerStudio.App.Tests`
- Real parts into a throwaway PDMLite vault, in a SOLIDWORKS that isn't seen (2026-12-25): build the app (Debug) and PDMLite
  (`cargo build`), close SOLIDWORKS, then `tests\vault\run.ps1 -PdmLite <PDMLite folder>`, about 6 minutes. `-Suite word` runs
  only some cases. `FASTENERSTUDIO_PDMLITE_DIR` names the folder of PDMLite's programs; only this test sets it.
- Run the server for UI development: `dotnet run --project src/FastenerStudio.App` (Development profile,
  fixed port 5136, no browser), then `cd web && npm run dev` (Vite proxies `/api`).
- Run like a user: `dotnet run --project src/FastenerStudio.App -c Release --no-launch-profile`
  (port 5137, opens the browser). Pass `--no-browser` to suppress that.
- One-file exe: `dotnet publish src/FastenerStudio.App -c Release -r win-x64 -o publish`
  (needs the .NET 10 ASP.NET Core + Desktop runtimes on the target PC).
- Installer: `installer\build.ps1` -> `publish\FastLib-Setup-<version>.msi` (WiX 5 from NuGet, per user, no
  administrator, runtimes included; 2026-12-17, owner's request). Raise `Version` in `Directory.Build.props` for a
  new release, and never change the `UpgradeCode`. Built where `data/skf-catalogue.csv` or `data/nsk-catalogue.csv`
  exists, it holds SKF's / NSK's figures: in-house only. **For a public release use `-Public`** (-> `publish\public\`; figures and debug
  data with local paths left out, and checked). Unsigned.
- Release: `installer\release.ps1` (owner's request, 2026-12-17): from a clean, pushed `main` it builds the setup and creates the GitHub release `v<Version>`; it refuses a version already released. Run it only when the owner asks for a release. GitHub Actions can't build the setup (no interop DLLs). The setup carries the licences of what it bundles (`licences\`); add any new dependency's there.
  **Releases include SKF's and NSK's catalogue figures and the CAD systems' artwork by default** (owner, 2026-12-18: "make the nsk skf and cad artwork included by default for all future releases"; v0.2.0, v0.3.1 and v0.3.2 were made so). The owner knows those companies could have it taken down (NSK's PDF is marked no-copy). `-Public` is the opt-out (-> `publish\public\`; figures and debug data with local paths left out, and checked). `data/` itself is still never committed, so a release can only be built on a PC that has `data/skf-catalogue.csv`, `data/nsk-catalogue.csv` and `data/art`. Unsigned.
- The app build runs `npm ci` / `npm run build` in `web/` when the web sources changed and embeds
  `web/dist`; `-p:SkipWebBuild=true` skips that.
- Web: `npm run lint`, `npm run build`, `npm test` in `web/`. The tests (`web/tests`, Playwright) drive the page in the Edge or
  Chrome that is already installed, without a window, with a made-up program behind it (`program.ts`): no .NET, CAD or vault.
- Every number box is `NumberBox`: comma or point, and what can't be read is NaN, which `useLiveCheck` never sends and Build waits
  for. Building is `useBuild` + `BuiltGroup`, saving is `saves.ts` (a save outlives its page), batches are `useBatchPlan` +
  `BatchStart`: use those for a new kind of part.
- Server routes live in one `*Api.cs` per area (`CadApi`, `FastenerApi`, `ProfileApi`, ...), mapped from `Program.cs`, which
  only hosts. Every part build goes through `ApiSupport.BuildPart` (build, geometry check, warnings, feature tree): don't
  copy that sequence into a new family. In the page, an error's text comes from `web/src/message.ts`.
- Every `<option>` needs an explicit `value`: without one the browser collapses repeated spaces and the
  server no longer recognises names such as `DN50  60.3 x 4.5`.

## Repository layout
```
FastLib.sln
src/FastenerStudio.App/            launcher + ASP.NET Core minimal API, embeds web/dist as wwwroot
src/FastenerStudio.Core/           CAD-neutral: standards data, validation, recipes, drawings
src/FastenerStudio.Cad.SolidWorks/ ICadAdapter for SOLIDWORKS (COM interop)
src/FastenerStudio.Cad.Inventor/   ICadAdapter for Inventor (COM interop)
tests/vault/                       real parts in SOLIDWORKS into a throwaway PDMLite vault (not run by GitHub)
tests/FastenerStudio.Core.Tests/   xUnit; standards tables + recipe snapshots checked against the VBA
tests/FastenerStudio.App.Tests/    xUnit; the app's API over a fake SOLIDWORKS and a fake PDMLite
web/                               Vite + React + TypeScript
installer/                         Windows setup (WiX), built by build.ps1
docs/                              porting notes, decisions (docs/adr/)
reference/vba/                     original macros = the spec (read-only)
```

- 2026-12-17: **No console window** (owner): Release builds are `WinExe` with a tray icon (Open, Exit), one instance
  (a second start opens the running page) and a message box if it can't start (`App/Desktop.cs`). `--no-browser`
  and Development have none of that. The exe icon is the ribbon's Hex Bolt picture (`App/app.ico`). The browser tab uses the same
  picture (`web/public/favicon.ico`, a copy of it: copy it again if `app.ico` changes).
  The setup closes a running copy itself (`util:CloseApplication`, handled in `Desktop.cs`): this PC's policy stops
  Windows Installer doing it, and a silent upgrade left the old copy running.
- 2026-12-18: **Starts with Windows, in the tray** (owner's request): the setup writes `HKCU\...\Run\FastLib` =
  `"<exe>" --background`; `--background` runs as normal but leaves the page closed (a second `--background` start
  does nothing). The tray menu's "Start with Windows" ticks / unticks the same value (`App/Desktop.cs`
  `StartWithWindows`), so it also works for a copy that wasn't installed. An upgrade puts the value back.
  **On by default** (2026-12-18, owner): the first time any copy runs as a user (not Development, not `--no-browser`) it
  switches the value on (`StartWithWindows.EnsureDefault`, `UserSettings.StartupDefaulted`), once; unticking it in the tray
  stays off.
- 2026-12-17: **SOLIDWORKS mate references are named "Default" and hold only the circular seating edge**
  (not the macro's "Fastener" / "Shaft" / "Housing": a named one only mates to the same name, so nothing
  happened on a plate). One per part. Inventor keeps its named Insert iMates. A screw with a modelled thread
  up to its head gets a 0.1 mm "Mate Step" there (owner's method, 0.01 mm proud), or the thread cuts the edge.
  They are made with SOLIDWORKS' Mate Reference command, not the API: `InsertMateReference2` ticks "Create
  mates only when names match" and nothing can untick it (about 2 s more per part).
  **Owner-verified 2026-12-17**: parts built this way snap into a hole in a plate.

## Current status
- Stage 1 **done - owner-verified in SOLIDWORKS (2026-12-16)**. Stage 2 skipped (direct path worked).
- Stage 3 **done** (all fastener families).
  - **Hex head screws/bolts (ISO 4017/4014/4018/4016, fine 8676/8765): done, owner-verified 2026-12-16.**
  - **Hex flange bolt ISO 4162 (M5-M16)**: done, merged (PR #7).
  - **Nuts ISO 4032/4035/4033/4034 (fine 8673/8675/8674), flange nut 4161**: built and API-verified
    2026-12-16 (exact volume plain M10; modelled, cosmetic, washer face, flange, fine). Owner-verified, merged (PR #8).
    Core: `HexNuts`, `NutRecipe`, `FastenerCatalog` (the one entry point for all families).
  - **Save**: explicit "Save as <FileStem>.SLDPRT"; refuses read-only (PDM) and files open in SOLIDWORKS,
    asks before overwriting, then writes the "Material" link property like the macro. Output folder
    remembered in `%APPDATA%\FastLib\settings.json` (`FASTENERSTUDIO_SETTINGS_DIR` overrides it;
    tests must set it).
  - **Plain washers ISO 7089/7090/7092/7093-1/7094**: built and API-verified 2026-12-16 (exact volume
    for all five, M2 included; 7090 chamfer checked on the part mesh). Core: `Washers`, `WasherRecipe`.
    No thread or pitch, so the UI hides those. Owner-checked, merged (PR #10).
  - **Socket head ISO 4762 (fine 12474), countersunk 10642, button head 7380-1/-2**: built and API-verified
    2026-12-16 (exact volume for all four unthreaded and cosmetic; M2 to M30 built). Core: `SocketScrews`,
    `SocketScrewRecipe`. Each head is one revolved boss plus one socket cut, instead of the macro's
    cylinder-then-trim; same finished solid. Owner-checked, merged (PR #11).
  - **Set screws ISO 4026-4029** (flat, cone, dog, cup): built and API-verified 2026-12-16 (exact volume
    for all four unthreaded; M2 to M24; modelled thread checked full length on the mesh). Core: `SetScrews`,
    `SetScrewRecipe`. As in the macro: point at z = 0, socket end at z = -L. Owner-checked, merged (PR #12).
  - **Nyloc nut ISO 7040 (fine 10512)**: built and API-verified 2026-12-16 (two bodies; exact volume with
    chamfers off). The insert is a separate blue body; **its Nylon 6/10 material does not apply over the
    API** (see porting notes), the build warns. Core: in `HexNuts` / `NutRecipe`. Merged (PR #13).
  - **Dowel pins ISO 2338 / 8734** (hardened stops at 20): built and API-verified 2026-12-16 (exact volume;
    2 to 30). Sizes are plain diameters ("6"), no thread; the mate reference is the cylinder only.
    Core: `Pins`, `PinRecipe`. Merged (PR #14); not yet checked by the owner.
- **Stage 4 (batch): built and API-verified 2026-12-16**, not yet checked by the owner. One type, a size
  range, every standard length, optional fine pitches, skip or replace existing, read-only files never
  touched (the macro's rules). Core: `Batch/` (`BatchPlanner`, `BatchRunner`, `BatchJob`, all tested
  against a fake adapter). Runs on the server (`BatchService`), so a page reload doesn't stop it.
  Differences from the macro: a size range; a part that fails the geometry check is not saved; it gives up
  after 5 failures in a row or when SOLIDWORKS goes away; progress and cancel. About 3.5 s per washer,
  6 s per cosmetic socket screw, 8.5 s per modelled-thread screw on the dev machine.
- New parts are titled with the macro's file name (`FileStem`) while still unsaved; a repeat gets " (2)".
  Test cylinders keep "PartN".
- **Stage 5, weldment profiles: built and API-verified 2026-12-16**, not yet checked by the owner. All 88
  types / 1446 sizes, custom dimensions, grades, section properties, cross-section preview, save as
  `.SLDLFP` to `<folder>\<standard>\<type>\`, structural member test, batch (type / standard / everything).
  Every shape was built, saved and inserted as a structural member (volume = area x 100 mm).
  Core: `Profiles/`; the catalogue is `Profiles/catalogue.txt`, extracted from the macro (a test keeps them
  identical, so size changes are made in both). App: `ProfileApi`. Web: `ProfilePanel`.
  **Not ported** (ask the owner if wanted): the experimental "one file per type with configurations" option.
  (CSV import / export of own sizes was ported 2026-12-18, below.)
- **Web page styled like SOLIDWORKS** (2026-12-16, owner's request): command ribbon, PropertyManager on the
  left (collapsible group boxes), graphics area, status bar.
  `web/src/Workspace.tsx` holds the shared pieces; new families use them.
  Panels get the verdict and the drawing in one request (`/check`) through `useLiveCheck` (`web/src/liveCheck.ts`):
  menus ask at once, typing waits 150 ms.
  PropertyManager matched to the owner's SOLIDWORKS screenshot (2026-12-17): colours and sizes measured off
  it, rows are `Field` = SOLIDWORKS icon + control (no text label; name on hover), so option text must say
  what it is ("Grade 8.8", "Pitch 1.5 (coarse)").
- **Bearing framework: built and API-verified 2026-12-16** (owner asked for it, two sections for the two main
  suppliers, SKF and NSK), not yet checked by the owner. All four types and nine series of the macro,
  bore codes 00-20, as the macro's **simplified envelope** (rounded ring, mate references "Shaft" and
  "Housing", axis = model Y): preview, dimension drawing, save, batch per series or type.
  Core: `Bearings/`; web: `BearingPanel` (one per supplier); App: `BearingApi`.
  - Sizes are ISO 15 / ISO 104, shared by both suppliers (a test keeps them identical to the macro).
  - Designations are per supplier (SKF 6204-2Z / -2RS1, "NU 204"; NSK 6204ZZ / DDU / VV, "NU204"); files are
    prefixed with the supplier so the two can be open together.
  - **Higher detail** (2026-12-17, owner's request): the standard sizes with rings, balls or rollers, cage and
    seals, built by `CatalogueShape` from ISO sizes plus estimated shoulders (`BearingDetail`). Two build options
    as on the catalogue list, **Internal geometry** and **Shaped seals and shields**, but **ticked by default** here
    (owner); with both off it is the macro's envelope (`_SIMPLE`), else `_DETAIL` and "(REPRESENTATIVE)".
    Inventor can't build the internals. The owner built 6204 and NU204 with both (2026-12-17; no overlap between
    bodies, measured); ball and roller counts and sizes are estimates. Thrust not yet checked in SOLIDWORKS.
  - **No custom bearing sizes** (2026-12-17, owner: a bearing can't be made to order): never add dimension
    inputs to a bearing.
  - **No supplier figures are in the repo.** Never fill these from memory. The owner had the
    `SKF.csv` / `NSK.csv` figures file and its box removed (2026-12-17); SKF figures come from their catalogue.
  - **Not done** (needs the owner): internal geometry (balls, rollers, cages, seals), any series beyond
    the macro's, supplier-specific design variants. Ball / roller ring groundwork is on the local branch
    `stage-5-bearings`.
- **Misc Hardware tab** (2026-12-17, owner's request; owner: built fine, before the lug fillets): circlips DIN 471 / 472,
  O-rings ISO 3601-1, rotary shaft seals ISO 6194-1 / DIN 3760. Core: `Misc/` (`MiscData`, `MiscEvaluator`,
  `MiscRecipe`, `MiscBatchPlanner`), drawing `Drawing/MiscDrawing`; App: `MiscApi`; web: `MiscPanel`, `MiscBatchPanel`.
  - Sources (check against the owner's copies): DIN 471/472 2011 normal type from fasten.it, misprints corrected
    from the Westfield / Aspen tables; ISO 3601-1:2012 tables 1-3 only (sections 1.02-2.62 mm, codes 001-134, from
    the official preview); seal sizes = those SKF marks "ISO/DIN" in its HMS5 / HMSA10 catalogue.
    **Larger O-ring sections (3.53 / 5.33 / 6.99) are not in yet**: need a source, never from memory.
  - Circlip shape is simplified (DIN leaves it to the maker): ring widest (b) opposite the opening, lugs a high
    with holes d5; its mass is within ~30 % of the DIN figure (2x on the smallest). Lugs are filleted after the
    owner's photo (tapered side, large blend into the ring, rounded corners): sketch arcs, not fillet features,
    so area and extents stay exact. New recipe op `ExtrudeSketch`
    (loops of lines / arcs / circles, exact area and extents). Seal = simplified U section, weight EST.
  - Rubber materials map to the nearest SOLIDWORKS library names (NBR -> "Rubber", FKM -> "VITON" ...).
- **2D drawing instead of the 3D view** (2026-12-16, owner's request; three.js removed): the owner's
  **A3 AS 1100 template** (2026-12-17; positions in `SheetLayout`, measured off their blank sheet;
  no sign-off boxes: the title box covers Drawn By / Checked By, and Material, below Heat Treatment, runs
  across where Approved By was; both REV No. boxes read 0, the title is centred in its box, and there is no
  "PDM Vault:" line, all owner 2026-12-17) with
  dimensions and title block for every fastener, bearing and profile, printable (or save as PDF from the
  print dialog). `Core/Drawing`: `FastenerDrawing`, `PartDrawings`, `SheetLayout`, `SheetBuilder`; the web
  `DrawingView` only draws what it is given. `Preview/RecipeMesher` and `ICadAdapter.GetMesh` are no longer
  used by the server; kept in case a 3D view comes back.
- **Sheet details** (2026-12-17, owner's request): no notes on a drawing (CUSTOM and SIMPLIFIED are in
  the title), **except bearings**, which all carry tables (below; Simplified ones too, owner 2026-12-17); beige SOLIDWORKS sheet on screen, white in print; the box over the title holds the CAD
  system's logo, from `ICadAdapter.Logo()` (`/api/cad/logo`), so another adapter shows its own. Like the
  icons it is read from the local install, never stored in the repo.
- **Dimension text** (2026-12-17, owner's request): size 5, always level (vertical dimensions break their
  line for it). `SheetLayout` places views by what they actually draw; a test checks that no value lands on
  another, an outline or a dimension line, on every part.
- **Title block values** (2026-12-17, owner's request; `Core/Drawing/TitleData`): material in capitals;
  treatments filled or N/A; finished weight calculated, in grams.
  - Heat treatment follows the property class (ISO 898-1/-2/-5, ISO 7089 300 HV, ISO 8734), stainless N/A;
    aluminium shows its temper. Surface treatment is only stated where the grade or product says so
    (galvanised profiles); nothing is invented for fasteners or bearings.
  - Fastener weight = volume of the recipe (`Recipes/RecipeVolume`, threads at pitch diameter, checked in
    tests against every exact recipe) x the SOLIDWORKS material density; unknown material = N/A.
  - Profiles show g/m. Timber and T-slot are estimates from typical densities, marked EST.
  - Catalogue bearings show the catalogue's mass; simplified ones the solid envelope as an upper bound ("≤152 g EST.").
- **Design checker** (2026-12-17, owner's request; replaces the panel's Message box on all pages):
  - **Not possible** (the core's `Problems`): blocks Build, batch skips it. Includes a screw shorter than
    its tip chamfer plus one pitch of thread, and one over twice the longest standard length
    (`DesignChecker.TooLong`: a modelled thread that long could keep SOLIDWORKS busy for ages).
  - **Deviations** (`Deviations`; fasteners in `Fasteners/DesignChecker`): warn only. Non-standard length
    or pitch, any changed dimension, other material, thread or chamfers left off.
  - A test keeps every standard part clean. Add the matching check with any new option or family.
- **Looks are skins; the CAD system is chosen apart** (2026-12-17, owner's request). `useCad()` gives the CAD
  system that builds (`id`, name, capabilities) and `look` ('solidworks' | 'inventor' | 'nx'). Styling and
  icons follow `look` (`data-look`, `/api/icons/{name}?look=`); requests (`X-Cad`), file names, capabilities
  and the drawing's logo follow `id`. Never tie one to the other. (The NX look once put NX's own logo on the
  drawing; the owner had that removed, 2026-12-17: the logo is the building system's in every look.)
  - "Build in" menu at the top right (`CadMenu`, `backend.ts`): Automatic (default) or a named system.
  - Automatic: keep the one in use while it is open; else the one that is open; with several, the one the look
    is modelled on (NX: SOLIDWORKS). Nothing changes while a build or batch runs.
  - Several open and nobody has said: the page asks ("Which should build the parts?"), with the current one
    preselected. Two windows of the same program can't be told apart: the adapter takes one.
  - Changing it keeps every setting (pages are not remounted). Built results belong to their system
    (`useForCad`). Weldments stay listed but can't be built without SOLIDWORKS.
- **No splash screen** (2026-12-17; owner had it removed). "Appearance" at the top right (`LookMenu`) picks
  the look; it is saved in `settings.json` (`UserSettings.Look`, `POST /api/settings/look`), since the page's
  origin changes every run. The Inventor / NX title-bar icons are read from their local installs
  (`App/CadLogos`, `/api/cad/logo/{inventor|nx}`), never stored in the repo.
- **One layout for every look** (2026-12-17, owner's request; `index.css` holds it, `inventor.css` / `nx.css`
  only change colours and shapes): title centred in the window, tabs over a ribbon of captioned groups, panel,
  graphics, status bar. **Don't add** what the owner crossed out: a panel heading with OK / Reset (the panel
  starts at Design checker), a "Properties" or document tab, a view cube or triad, a toolbar floating over the
  drawing, or "Connected to ..." text in the status bar (it shows only what is wrong or awaited). Build, Reset
  and Print are ribbon commands; the drawing pans by drag, zooms by wheel and fits on double-click.
- On the SOLIDWORKS look the tabs are **under** the ribbon, as in SOLIDWORKS (2026-12-17, owner's request).
- The title bar has a border in every look (2026-12-17, owner: it looked empty).
- **Dark SOLIDWORKS CommandManager** (same request): part types are ribbon buttons, tabs
  (Bolts & Screws, Nuts & Washers, Misc Hardware, Weldments, Bearings); each page puts its buttons there with
  `<Ribbon>` (`web/src/Ribbon.tsx`). Not yet checked by the owner.
- **Pins are in Misc Hardware** (2026-12-17, owner's request): one ribbon (`MiscHardwarePage`) chooses between
  the misc panel and the fastener panel for pins; they stay fasteners in the core.
- **One Dowel Pin button** (2026-12-17, owner's request): **Hardened (ISO 8734)** is a tick box, not a second
  button (`FastenerType.HardenedId`; web `hardened.ts`). The core still has two types, with their own file names.
- **Manage group** (2026-12-17; owner: it was a bit empty): connect, save folders, data folder, help,
  diagnostics (with the test cylinder and this session's log) and copy report. `ManageApi` opens only its own
  named folders. Save folders has **Browse** (Windows' folder picker, saved at once). The picker and Explorer are
  brought in front of the browser (`App/FolderPicker`; the app uses WinForms for this only), else the buttons
  seem to do nothing (owner).
  - It has its own **Manage** tab, last in the strip (owner: it was repeated on every ribbon). That tab changes
    the ribbon only; the part page stays on screen. While nothing is connected the status bar also has a
    Connect button.
- The misc hardware types are two ribbon groups, **Circlips** and **Seals** (owner; `MiscType.Group`), then Pins.
- **Icons are SOLIDWORKS' own**, read at run time from `swStyleBlueu.dll` / `swStyleColoru.dll` in the
  local install (`SolidWorksIcons`, `/api/icons/{PNG resource name without PNG_ and size}`). They are
  Dassault's artwork: never copy them into the repo or a public build.
  (2026-12-17, owner: a PC without SOLIDWORKS showed none) **In-house builds carry them**: `installer\save-art.ps1`
  saves every look's logos, icons and menu colours from the installs to `data\art\` (gitignored), the app embeds
  them and serves them first (`App/BakedArt`). `-Public` leaves them out and checks. Re-run it for a new icon
  or CAD release.
- **Part-type pictures are our own** (2026-12-17, owner: too many buttons shared one icon): no CAD install or
  free set tells the types apart. `web/src/PartIcon.tsx`, one small SVG per fastener and misc type, bearing
  type and closure, and weldment region, asked for as `part:<id>`, the same in every look (accent colour per
  look). CAD icons stay for commands and fields. A new type needs its picture there (else a plain square).
  SOLIDWORKS Toolbox thumbnails were tried and dropped (owner): too many types look alike in them.
- **Title bar icons** are each program's own, read from its install (`App/CadLogos`).
- **Menu colours come from each CAD system's own theme** (2026-12-17, owner: use local menu assets, ribbons
  etc.), read at run time: SOLIDWORKS `IDR_COLOR_THEME_DARK` (text inside `swStyleBlueu.dll`), Inventor
  `Bin\Themes\darktheme.xbel`, NX `UGII\menus\pl_brand_dark_style.ssx` and the files it references.
  `App/CadThemes` maps their named colours to CSS variables (`/api/theme/{look}`, loaded by the page). Always
  draw menus from those variables; the literals in `index.css` / `inventor.css` / `nx.css` are stand-ins for a
  PC without the install. Layout and sizes are still ours (after the owner's screenshots).
- **Stage 6, Inventor: built and API-verified 2026-12-17** (owner asked for it, with an Inventor look), not
  yet checked by the owner. `FastenerStudio.Cad.Inventor`: fasteners, misc hardware and bearings as `.ipt`,
  geometry self-check passing for every family, iProperties, materials, iMates, save and batch. Cosmetic
  threads only (the API has no modelled thread, so the page doesn't offer it); no weldment profiles (tab
  hidden); one material per part (nyloc insert). Details: `docs/inventor-porting-notes.md`.
  - Inventor's look is its dark theme (`web/src/inventor.css`, after the owner's
    screenshot), with Inventor's icons read from the install (`InventorIcons`; asked for by the SOLIDWORKS
    names, so add new icons to its table).
  - Anything CAD-specific in the page comes from `useCad()` (name, capabilities), never a fixed string.
- **NX look** (2026-12-17; owner: port NX's UI, no technical work): **no NX adapter**. The NX appearance
  dresses the page as Designcenter (`web/src/nx.css`), with a dark graphics window behind the same beige sheet
  as the other looks; the "Build in" menu says what builds. Built 2026-12-17, not yet checked by the owner.
  - NX-only: the panel floats on the graphics as a command dialog. **No Part Navigator, feature tree, File
    tab, Menu bar or resource bar**: the owner had them removed (2026-12-17) as repeats. Don't add second
    buttons for a ribbon command. (2026-12-17: the owner had the built part's
    feature tree flyout removed from **every** look; don't bring it back. Anything in the graphics area must keep
    clear of NX's floating panel: `nx.css` offsets the sheet and the SKF list.)
    - Beside the SKF list there is nothing to float on (2026-12-17, owner: make it flush): NX's panel docks to the
      edges there, and the list's column bar reaches both sides in every look.
  - Icons are NX's own, read from `UGII\bitmaps\*.bma` in the install (`App/NxIcons`, `/api/icons/{name}?look=nx`,
    by SOLIDWORKS names; add new icons to its table). Siemens' artwork: never in the repo or the program.
- **SKF catalogue search** (2026-12-17; owner: focus on SKF, filter every style in the "Rolling bearings"
  catalogue, internals later, CAD as close to the real outside as possible, later scan an assembly and link
  to SKF). Plan: (1) import + search, (2) external geometry style by style, (3) assembly scan.
  - **Stage 1 built 2026-12-17**, not yet checked by the owner. (**The PDF button was removed** the same day,
    owner: it wouldn't work for other catalogues. The data is built in; `POST /api/skf/catalogue` and the reader
    remain, unused, to remake the CSV for a new edition.) The owner's PDF was read (about 10 s) into `bearings\skf-catalogue.csv` next to the settings (`CatalogueCsv`;
    an older `.json` is converted). **Catalogue figures are never in the repo** (public); tests use made-up pages.
  - **Built-in copy** (2026-12-17, owner: rather than carry the 21 MB PDF): a build embeds `data/skf-catalogue.csv`
    if this computer has it (gitignored; copy it from the settings folder after reading a new PDF). What was last
    read on a PC wins over the built-in copy. An exe built this way holds SKF's figures: not for public release.
  - Core `Bearings/Catalogue/`: `TableReader` (one page's table from positioned words: the units line and the
    symbols above it give the columns, nothing is per-table), `CatalogueReader` (headed left page + facing
    page joined line for line; bore carried down and over "cont."; inch tables), `CatalogueIndex` (filter,
    detail). App: `CatalogueStore`, `CatalogueApi` (PdfPig reads the words). Web: `SkfPage`, `CataloguePanel`.
  - 8 276 bearings from the owner's edition (PDF pages 262-1058; accessories, chapters 22-25, left out).
    All have a bore below the outside diameter; chapter 1 figures spot-checked against skf.com.
  - The catalogue list is where SKF's bearings open; the macro's envelope builder is the "Simplified" button.
  - **One Bearings tab** (2026-12-17, owner's request; `BearingsPage`): SKF and NSK are tabs at the start of its
    ribbon, each with **Catalogue** and **Simplified**, laid out alike (`web/src/bearingLists.ts`). Which of the two is showing stays when the supplier changes (owner: SKF then looked to have no Seals group). NSK's list is
    its catalogue (below), or in a build without it the standard ISO sizes under its designations
    (`Core/Bearings/StandardList`, no ratings, speeds or masses). Never fill figures from memory. A bearing picked from either list is built with rings.
  - **SKF is the benchmark** (2026-12-18, owner: the two suppliers operate the same way): what one list, scan,
    panel or drawing does, the other does too. NSK differs only where its data does (no ▶, no one-side seals) and
    has no product link: no per-bearing nsk.com address is confirmed, so don't invent one.
  - "Clear filters" is in the Filter box, not on the ribbon (owner).
  - The list shows how many match above it, and its columns keep their widths as filters change (owner).
  - **NSK catalogue** (2026-12-17; owner gave the PDF: "treat it the same as the skf one"): read with
    `installer\read-nsk.ps1` into `data/nsk-catalogue.csv` (gitignored; built into in-house programs; NSK's PDF is
    marked no-copy, so never publish it or its figures). 3 889 bearings. Without it the list above is used.
    - `Core/.../NskReader`: a page is a spread, and each kind of page is told its columns in order; a page that
      doesn't come to that count is reported and left out. `App/NskPdf` reads the letters: the text is drawn twice,
      white letters pad figures, the two halves of a spread can sit 0.3 pt off. Check counts and pages after any
      change here.
    - Sections are SKF's numbers where the kind is the same; 1.7 / 1.8 are NSK's miniature / flanged ones.
      Figures use SKF's symbols where they mean the same (NSK's B1 / B2 on spherical thrust don't).
    - Flanges (`Df`, `Cf`) are modelled on the outer ring at -Y, the housing mate on the flange. Shoulder diameters
      are mostly not in NSK's tables, so ring insides are estimates.
  - SKF links are `skf.com/group/productinfo/productid-<designation>`: the form SKF's own indexed pages use,
    but not loadable without a browser, so **the owner has to confirm it**.
  - **Stage 2, first part: built and API-verified 2026-12-17** (volume, extents and body count on deep groove
    open / sealed / shielded / snap ring, angular contact, cylindrical, spherical), not yet checked by the owner.
    Pick a bearing: Drawing, Build Part, Save. Core: `CatalogueShape`, `Drawing/CatalogueDrawing`.
    - Two-ring styles (chapters 1, 3, 4, 6, 9, 10, 18, 20, 21): rings from the table's shoulder diameters,
      seals / shields as plain discs, snap ring groove and ring; each a solid body. 4 751 of 8 276.
    - The rest (insert, needle, thrust, tapered, cam rollers, units) build as the boundary ring and say so.
    - Not in the catalogue, so drawn by proportion and said in the notes: disc depth and thickness; a shoulder
      a table leaves out (about 46 bearings). The snap ring is closed (no gap).
    - `SeparateBody.Material` null = the part's material.
  - **Thrust ball (5.1-5.4, all 251) and single row tapered (8.1 / 8.2): built and API-verified 2026-12-17**,
    not yet checked by the owner.
    - Thrust: shaft and housing washers (three for double direction). A sphered back face is exact from R and
      D2: flat inside D2, then `H = sqrt(R^2 - (D2/2)^2) - s` (+ B/2 for double direction). Washer
      thickness is not printed (proportion), nor a double direction shaft washer's outside (just inside D).
    - Tapered: cone and cup, cup raceway at atan(e / 1.5); raceway diameters and ribs by proportion.
    - Mate references: the housing seats at the +Y face (two-ring styles keep -Y).
  - Fixed with it: a table's overall size is T or H, not B (tapered and some thrust bearings showed B).
  - **Most other styles: built and API-verified 2026-12-17**, not yet checked by the owner; 7 822 of 8 276
    have their own shape. `CatalogueShape.Styles.cs`: insert bearings (sphered outer ring, inner ring offset
    by s1, collar), cam rollers, support rollers and stud followers, drawn cup and machined needle bearings
    and inner rings, cylindrical (B, exact) and spherical roller thrust, sleeve units and matched tapered
    pairs. A sleeve unit or pair takes its figures from the basic bearing's own line
    (`CatalogueIndex.Basic`). Sleeves are plain, without nut or taper.
  - **No catalogue bearing is only a boundary ring any more** (2026-12-18, owner: "some bearings are still only envelope"; built and API-verified in SOLIDWORKS, 0 of 8 276 SKF and 0 of 3 889 NSK). Added: double row tapered 8.7 / 8.8 (two single rows side by side, `DoubleRow` over `Pair`; the cone or cup width is half of B, C or T, said in the notes), matched pairs 8.4-8.6 (the basic bearing's name is found through the T-width code and /L4BDF, /DT tandem), flanged tapered 8.3 (`FlangedTapered`), alignment and combined needle bearings 7.5-7.10 (`Needle` for 7.5-7.7, `NeedleThrust`: shell with the shaft washer at one end), needle thrust cages 12.1 / 12.2 (needles and cage with the internals option; **without it they are still the boundary ring**, which is that assembly's outside), ICOS 1.2 (oil seal ring), encoder units 17.1 (sensor ring), insert bearings on a sleeve 2.7 and extended inner ring 4.3 (`Insert`). All are in proportion where the table is silent, and say so. Two bearings with no width in the table (AXK 0414 TN, AXK 0515 TN) can't be built at all. Also open: the snap ring gap.
  - **Build options** (2026-12-17; owner: internal geometry and seals, an educated estimate representative of
    the outside, plus catalogue notes on the drawing). **Built and API-verified**, not yet checked by the owner.
    - Both ticked by default (owner, 2026-12-17). `CatalogueOptions(Internals, Seals)`; `CatalogueShape.Internals/.Seals/.Faces.cs`.
    - Internals: raceways cut into the rings, balls / rollers / needles and a cage, for 7 992 bearings (all
      the shaped ones but NNCF 5076 CV, plus the 7.1 needle cages). Sizes and counts are estimates
      (roller diameter from E - F where the table gives it). No cage in full complement bearings.
    - `Recipes/PatternedRevolve`: a solid of revolution about its own axis, repeated round the part axis (or
      cut as cage pockets); the core integrates the pocket volume, so the geometry check still holds.
      SOLIDWORKS: revolve, "Bearing Axis" (hidden), circular pattern of the body or the cut.
      **Inventor: not built** (`SupportsBearingInternals` false; the box is disabled). Seals work in both.
    - Seals: moulded section with a bead and lip, or a pressed shield, in a groove in the outer ring.
    - **Drawing tables** (2026-12-17, owner: like the circlip's; `CatalogueDrawing.Tables`,
      `SheetLayout.WithTables`): down the right side, from the table line: dimensions, mounting, ratings,
      factors, and which dimensions are not SKF's.
    - **Simplified and NSK bearings have them too** (`BearingDrawingSheet`). An SKF one takes the figures of the
      catalogue bearing of exactly its designation and size (`CatalogueIndex.Named`): all open and 2Z deep groove,
      31 of 63 2RS1, all thrust; no angular contact or cylindrical (SKF's carry more letters). Otherwise the ISO
      dimensions and a line saying there are no ratings.
  - **End view of a bearing** (2026-12-17, owner: the cage wasn't drawn and balls showed through races and
    seals): `Drawing/EndElevation` removes hidden lines by depth (rings, seals, cage, rolling elements), seen
    from the -Z end of the section. A thrust bearing's washer therefore hides everything behind it.
  - **Stage 3, reverse search: built 2026-12-17, checked on a test assembly**, not yet on the owner's own.
    Either supplier's list > Scan reads the assembly in front (nothing changed, saved or resolved), and matches
    that supplier's bearings (NSK added 2026-12-18; another's becomes its equivalent, with a note). Core:
    `Cad/AssemblyScan` (what an adapter describes), `Bearings/Catalogue/BearingIdentifier`: by "Designation"
    property, else a designation in the file name checked against measured size, else size alone (marked
    unsure); an assembly is looked into first, then measured whole (multi-part supplier models).
    Adapter: `SolidWorksAdapter.Scan.cs`, size = coaxial cylinders + extreme points, round parts with a bore
    only, parts over 600 faces skipped. Inventor: not built (`SupportsAssemblyScan` false).
- **Materials** (2026-12-17, owner's request): the material menu (fasteners, bearings, misc) offers the usual one,
  a few from the building CAD system's own library (`ICadAdapter.Materials()`, `/api/cad/materials`) and
  "Other", a typed name. Requests carry the SOLIDWORKS name (`MaterialField.tsx`); Inventor's names are mapped in
  `InventorMaterials` (add a density to `TitleData` with each new material). All 15 SOLIDWORKS names checked in
  SOLIDWORKS 2026. Four Inventor names (Steel, Mild; Aluminum 7075; Bronze, Soft Tin; Acetal Resin, Black) are
  unchecked: a running Inventor lists only those its libraries hold. Weldments take their material from the grade.
- **Gears tab** (2026-12-17, owner's request; "the profiles don't need to be exactly involute just
  representative"): spur, helical, internal (ring), rack, worm, worm wheel. Built and API-verified, not yet checked
  by the owner. Core: `Gears/` (`GearData` holds the fields the page shows; `ToothForm`, `GearEvaluator`,
  `GearRecipe`), recipe op `ToothCut` (one tooth space, cut and patterned; swept with a twist for helical, worm and
  wheel), `Drawing/GearDrawing`; App: `GearApi`; web: `GearPanel`.
  - ISO 53 proportions (addendum m, dedendum 1.25 m; worm 1.2 m). No profile shift or undercut (the checker says so).
    A helical gear's module is the normal one. Worm: ZA form, axial module. Wheel: throated blank, teeth a
    straight helical cut at the worm's lead angle (not a generated worm-wheel flank).
  - About 10-20 s a gear (150 teeth 35 s). No batch library. Bore mate reference on the z = 0 face.
  - Teeth are cut in SOLIDWORKS only (`SupportsGearTeeth`); Inventor builds the rack. Not yet ported there.
- **Macros tab** (2026-12-18, owner: "take all the macros" from codestack.net/solidworks-tools): CodeStack's
  library (Xarial, MIT; licence with the code and in `installer/licences`). 119 entries from 117 pages, 91 run;
  the rest say why (forms, class modules, macro features, Document Manager, not VBA). Built and compile-checked
  in SOLIDWORKS 2026 (two run for real), not yet checked by the owner.
  - Layout (2026-12-18, owner: not a list like the bearings; own headings in the ribbon, and a selector for Inventor
    and NX too): SOLIDWORKS / Inventor / NX at the start of the ribbon (follows the building system until picked),
    Run and Source, then a button per category. (Same day: not drop-downs) a category button lists its macros with
    their details in the graphics area, the chosen one's description beside the list, its settings in the panel. A new category needs its picture in `PartIcon` (`macro-<name>`).
  - **Inventor ports** (2026-12-18, owner: "port the macros to inventor"). I sorted the 91 that run by reading their
    names and summaries: 64 have a direct Inventor counterpart, 22 need another approach (configurations -> model
    states, cut lists -> Frame Generator / sheet metal, sheet formats -> title blocks), 5 have none (Large Design
    Review marks, cosmetic thread upgrade, animation of configurations, scroll-into-view). Written as **C# in
    `Cad.Inventor/Macros/`**, not scripts: type-checked at build, and each says what it did. Core: `NativeMacro` (what
    it is, its settings, `Resolve` checks values); `ICadAdapter.NativeMacros` / `RunNativeMacro`; App: `/api/cad-macros`.
    A port keeps the original's id, name, category and CodeStack link (`InventorMacros.Port`). The Macros tab runs
    in the system picked on its ribbon, whichever one builds parts. NX has none. **Done so far: 44** (two batches; "Remove color" has no working API call in Inventor 2027),
    each run against real parts, assemblies and drawings in Inventor 2027.1; the rest are still to do.
  - `tools/import-codestack.py <clone>` makes `Core/Macros/codestack/`; sources are copied unchanged. **Read new or
    changed macros before committing**: the program runs them.
  - Run = the source written as a `.swb` (plain text, one module) in a temporary folder, `RunMacro2`, SOLIDWORKS
    brought to the front. SOLIDWORKS doesn't say what a macro did; a compile error returns false with no dialog.
  - Settings are the module's `Const` lines, checked before they go in (a value becomes code). The page sends an
    id and values, never code or paths. Don't add a way to run other files without asking the owner.
- **Tools tab removed** (2026-12-18, owner: not very useful): Limits & Fits (ISO 286), Holes (ISO 273) and Joint Check were built (PRs #86, #87) and taken out again, with their tests, API and picture. They are in git history if ever wanted; don't re-add without the owner asking.
- **Search** (2026-12-18, owner: workflow ideas): a box at the top right (Ctrl+K or "/") over every family. Core
  `Search/PartSearch`: words match a type's name, standard and common names ("allen", "grub", "nyloc", "csk"); a size
  is M8, M8x30, M8x1.25x30 or, for a pin, 6x30; every word must match and the size must exist for the type. A pick
  opens the tab with the type, size, length and pitch chosen (`Jump` in `api.ts`; `FastenerPanel` and `MiscHardwarePage` take a `jump` prop). Also finds circlips / O-rings / seals. Not searched: bearings
  (their own lists), gears, profiles, macros. Add aliases in `PartSearch` with any new type. The route is `App/SearchApi.cs` (`GET /api/search`); it was lost for a day (v0.3.0 / v0.3.1) when the Tools tab's file that held it was deleted, so check what a file maps before removing it.
- **Own profile sizes** (2026-12-18, owner: workflow ideas; the macro's "Extra sizes CSV"): Weldments panel > "Your own
  sizes": Import CSV, Export catalogue (the format, with every shape's value order in comments), Remove my sizes. Core
  `Profiles/ProfileCsv` (same format and rules as the macro: `#TYPE` lines, `;` lines with decimal commas, same label =
  replace, bad lines skipped and the first reported) over `ProfileCatalogue.UseExtra`; `Types` is the built-in
  catalogue plus those, `BuiltIn` the shipped one. App `ProfileExtras`: the page sends the file's text (never a path);
  it is kept as `profiles-extra.csv` next to the settings and put in at start-up. A new region shows as its own
  button. Checked end to end (a new RHS type built a valid evaluation, 8.59 kg/m for 100 x 50 x 4); not yet built in
  SOLIDWORKS from a custom type.
- **PDM mode** (2026-12-18, owner: vault features need extra config that is redundant without a vault): a "PDM Off / On"
  menu in the top bar (`web/src/PdmMenu.tsx`, beside Appearance). On, it shows the vault settings (vault name, local
  folder, library folder, check-in comment, card variable names, states) saved in `settings.json` (`UserSettings.Pdm`,
  `POST /api/settings/pdm`); off, nothing about a vault shows.
  **Implemented the same day (owner: "implement pdm mode"), UNVERIFIED against a real vault**: this PC has no PDM client.
  When on: a batch (all four kinds) checks out parts already in the vault, replaces and checks them in, adds new ones, fills
  the card variables, never touches a file locked by someone else, and refuses a folder outside the vault; the plan line
  previews it (`ApiSupport.Plan`, `PdmPlanLine`); Save has a "Check in to the vault" tick (not for weldment profiles);
  Top bar > PDM has Test connection and Look up file (read-only). Core `Pdm/` (`IVaultAdapter`, `PdmSession`, tested against
  a fake vault, `PdmTests`); `BatchRunner` takes the session; App `EpdmVault` (late-bound COM `ConisioLib.EdmVault`, its own
  STA thread, **no interop DLLs, none to commit**), `PdmService`, `PdmApi`. Not built, in `docs/pdm-features.md`: setting
  states, library audit, find-before-build, part numbers from the vault, where-used / replace, state and revision in search
  (`LibraryFolder`, `StateStandard`, `StateCustom` are stored, unused). Tell the owner to test in a non-production vault.
- **Library set-up** (2026-12-18, owner: "make the FastLib folder live in the program directory for easy file export", "a SOLIDWORKS auto configure mode ... separate from the default design library", "a pdm auto configure for parts stored vaultside"): Manage > Library Set-up. `FastLib Library\` (`Core/Library/LibraryLayout`) holds `FastLib\{Parts,Bearings}` (**the folder added to SOLIDWORKS' Design Library list is named FastLib, not Design Library, so it is distinct in the pane**; owner 2026-12-18: first Hardware Library, then FastLib; **no separate Batch folder**, batch libraries save in Parts) and `Weldment Profiles\`. By default it sits **beside SOLIDWORKS' own design library** (owner's choice, 2026-12-18; needs SOLIDWORKS running to find it), or **next to the program** (`UserSettings.LibraryInProgram`; `AppContext.BaseDirectory`; per-user installs can write there, the uninstall leaves a non-empty folder), or **in the vault's local folder when PDM mode is on** (`PdmSettings.LibraryFolder`, default the same name). Set up makes the folders, **adds** them to the end of SOLIDWORKS' Design Library and weldment profile File Locations lists (`ICadAdapter.Get/SetFileLocation`, `SolidWorksAdapter.Locations.cs`, via `Get/SetUserPreferenceStringValue`; nothing else in those lists is touched), and points the four save folders at them. Originals go to `library-backup.json` first (kept from the first run); **Put back** restores them, files stay. `App/LibraryApi`. Without a running SOLIDWORKS only the folders and save folders are done (it says so). PDM: **Test connection fills an empty vault folder from the vault** (`PdmService.Test`). Built 2026-12-18 and **run in SOLIDWORKS 2026 SP2.1 by Claude the same day (non-PDM)**: lists read, library added at the end of both, a second Set up changed nothing, Put back restored both lists exactly, a washer saved into Parts and a SHS profile (structural member test passed) into Weldment Profiles. **Where it goes (non-PDM), owner's choice in the dialog**: beside SOLIDWORKS' own design library (the default) or next to the program. Beside SOLIDWORKS means (`ProgramData\SolidWorks\SOLIDWORKS 20xx\FastLib Library`; found from SOLIDWORKS' list, so it needs SOLIDWORKS running; tested 2026-12-18 on this PC: a standard user can create and write there, no administrator, because `ProgramData\SolidWorks` lets Users create folders; per SOLIDWORKS version, shared by the PC's users). **Never inside `Program Files\SOLIDWORKS Corp`**: it is administrator-only. Not tried: PDM mode, a locked setting, the Design Library pane's own refresh (it may need a SOLIDWORKS restart or refresh to show the new folder). Only these two lists are set; templates, sheet formats, custom property file etc. could be added the same way.
- **With PDMLite, the library lives in the vault** (2026-12-25, owner: "fasteners should live in the vault and then use a custom
  library location that lives on the vault", "split hardware into categories in the same way the ribbons are laid out"): a folder
  for each tab under `Hardware`, decided in `Core/Library/LibraryTab` only. **A tab renamed or a group moved in `App.tsx` must be
  changed there too** (a test fails otherwise), and moves where new parts go. Library Set-up then puts the vault's folders in
  SOLIDWORKS' lists in place of the others (`FileLocations.PlanVault`, `library-backup-vault.json`), and switching PDMLite off puts
  them back. Details: `docs/pdm-features.md`.
- **Auto-save tick** (2026-12-18, owner: "a tickbox to automatically save a part to the library instead of manual save for individual components"): every Save box has "Save new parts here automatically" (`UserSettings.AutoSave`, `POST /api/settings/autosave`, web `autoSave.ts`). On, a built part is saved once into the box's folder (the remembered one, the library's Parts folder after Library set-up) through the same save path, so PDM check-in applies. It never replaces a file: an existing or open file is left, with the reason shown. Batches already save. Run in SOLIDWORKS 2026 on 2026-12-18 (saved; a repeat was refused because the first was still open).
- **Library pane refresh** (2026-12-18, owner: "make the design library automatically refresh after a part has been saved"): `ICadAdapter.RefreshLibraries` (no-op by default; SOLIDWORKS calls `ISldWorks.RefreshTaskpaneContent`, best effort, never throws), run after every successful Save and once at the end of a batch (`CadWorker.RefreshLibraries`). The call runs without error and takes under a second, but **whether the Design Library pane shows the new file is not yet confirmed**: nothing in the API says what the pane did. If it doesn't, the pane's own refresh is the fallback.
- **Cycling bearings is smooth** (2026-12-18, owner: the drawing flashed and the menu shifted): the drawing and notes on screen stay until the next one arrives (no blanking, so the split layout never changes); `CataloguePanel` keeps each bearing's drawing request by bearing, options and building system, and asks in the background for the next three rows and the one above; the server keeps finished model views too (`CatalogueApi.Views`, 400) and `EndElevation` skips outlines a point can't be inside by bounding box. A first view is still ~90-130 ms with internals; a repeat or prefetched one is ~30 ms in the page.
- **Masses are shown in grams** (2026-12-18, owner: "use mmgs like SOLIDWORKS does"): the bearing list column, a bearing's figures and the drawing table ("Catalogue mass, g"), the saved property `CatalogueMass_g`, circlip `Mass (g)`, and a profile's `g/m` (title block already was). The core still holds a bearing's mass in kg (`CatalogueItem.Mass`); the page and properties convert.
- **Catalogue list + drawing side by side** (2026-12-18, owner: the list left a lot of dead space): once a bearing is chosen the graphics area shows the list and its drawing beside each other (`.catalogue-view.split`); the ribbon's **Maximise Drawing** (replaces the Drawing button) toggles the drawing to the whole area, List brings the split back. NX look docks its dialog beside the list as before (`nx.css`). Checked in a browser at 2400 px (SOLIDWORKS look); the Inventor and NX looks not looked at.
- **Export DXF** (2026-12-18, owner: workflow ideas): an "Export DXF" ribbon command on every part page saves the sheet
  on screen. Core `Drawing/DxfWriter`: ASCII release 12, mm, y up, one layer per line style (hidden and centre carry
  their line types), true lines / arcs / circles (SVG path data is parsed back: M L H V A Z), arrowheads as SOLID, TEXT
  always left-aligned from a start point worked out from an Arial width estimate (`DxfWriter.TextWidth`) and squeezed to 0.8 (group 41), because viewers ignore or mis-read the alignment point and draw wider fonts (owner's viewer overlapped title-block text and put centred values at their anchor) (height = 0.72 x the page's size; %%c %%d %%p codes, other non-ASCII transliterated).
  No hatching, no logo. App `ExportApi` (`POST /api/drawing/dxf` takes the sheet back); web `CommandButtons`. Read back
  with ezdxf (no audit errors) and drawn: arcs and text land where the page has them. PDF is not a server feature:
  Print > Save as PDF.
- The VBA macros in `reference/vba/` are the working, debugged behaviour to match.

## Where to read more
- `docs/vba-porting-notes.md` - what each macro does, hard-won SOLIDWORKS API lessons, naming rules.
- `docs/inventor-porting-notes.md` - Inventor API lessons and how it differs.
- `docs/pdm-features.md` - PDM mode: what is built (unverified against a vault) and what is planned.
- `docs/bugs.md` - reported bugs and doubts not yet looked into (the owner's list).
- `docs/ideas.md` - approved ideas not yet started (fastener scan first).
- `reference/vba/` - the macros (import-ready .bas modules + UserForm code). Treat as the spec.
