# FastLib

Standard-part generator for CAD. A small Windows desktop program opens a page in your browser with a
menu and a 2D technical drawing of the part, and builds native parts in your CAD system: SOLIDWORKS or Autodesk
Inventor, whichever is open (or the one you pick at the top right). "Appearance", beside it, picks how the page looks:
SOLIDWORKS, Inventor or NX.

It replaces three working SOLIDWORKS VBA macros:

| Macro | Generates |
|---|---|
| FastenerGenerator | Metric ISO fasteners M2–M30: hex bolts and screws, socket, button and countersunk heads, set screws, nuts, nylocs, washers, dowel pins (26 types) |
| BearingGenerator | Deep groove, angular contact, cylindrical roller and thrust bearings (ISO 15 / ISO 104) |
| ProfileGenerator | Weldment profile library (`.SLDLFP`): AS/NZS, EN, AISC and aluminium sections, 88 types / 1446 sizes |

## Status

- **Fasteners:** all the families of FastenerGenerator, built in SOLIDWORKS and checked against the
  expected geometry, with a dimensioned drawing and explicit saving.
- **PDMLite:** where that vault is installed, parts are saved into it and checked in with a part number, and a part that
  is there already is offered instead ([more](docs/pdm-features.md)).
- **Batch:** generate a library of one fastener type (size range, standard lengths, optional fine pitches,
  skip or replace existing, read-only files left alone).
- **Weldment profiles:** the whole catalogue (88 types, 1446 sizes) with cross-section drawing, custom
  dimensions, save as `.SLDLFP` into standard / type folders, structural member test and batch.
- **Bearings (framework):** SKF and NSK pages for the four bearing types as simplified envelopes, with mate
  references and batch, in their ISO sizes only, with an option for representative balls, rollers, cages and
  seals. Catalogue figures come with the SKF and NSK catalogue lists (below).
- **Gears:** spur, helical, internal (ring), rack, worm and worm wheel, from module and tooth count, with a
  drawing and gear data table. Tooth flanks are representative, not exact involutes: good for packaging and
  appearance, not for cutting teeth from the model. Teeth are cut in SOLIDWORKS; Inventor builds the rack only.
- **Materials:** the usual one, a few from your CAD system's own library, or any name typed.
- **Inventor:** fasteners, misc hardware and bearings build as `.ipt` parts.
  Threads are cosmetic there and weldment profiles are SOLIDWORKS only
  ([notes](docs/inventor-porting-notes.md)).
- **Looks:** SOLIDWORKS, Inventor and NX (Designcenter), with command icons read from your installs (the
  part-type pictures are the program's own). A look doesn't decide what builds. An NX adapter is not written.
- **Next:** see the build stages in [CLAUDE.md](CLAUDE.md).

## Running it

```
dotnet run --project src/FastenerStudio.App -c Release --no-launch-profile
```

or build a single exe with `dotnet publish src/FastenerStudio.App -c Release -r win-x64 -o publish`
and run `publish\FastLib.exe`. It opens the page in your default browser and shows no window of its own:
its icon by the clock opens the page again or exits, and starting it twice just opens the page. That exe needs the .NET 10
ASP.NET Core and Desktop runtimes on the PC.

The page is at <http://fastlib.localhost:5137> every time (browsers send any `.localhost` name to this computer; <http://127.0.0.1:5137> works too), so it can be bookmarked
(another port is used only if something else has that one); FastLib has to be running for it to load.

For a PC with nothing installed, build a setup instead: `powershell -ExecutionPolicy Bypass -File installer\build.ps1`
makes `publish\FastLib-Setup-<version>.msi`, with the runtimes inside. It installs for the person running it
(no administrator), adds Start menu and desktop shortcuts, and is removed from Windows' list of installed apps.
SOLIDWORKS or Inventor is still needed to build parts.

Add `-Public` for a setup that will be handed out: it leaves out the bearing catalogue figures (below) and the debug
data, and builds into `publish\public\`.

A PC without SOLIDWORKS, Inventor or NX has none of their logos, icons or colours. To build them into your own
setup, run `installer\save-art.ps1` once on a PC that has them (it saves them to `data\art\`, which git ignores),
then build. A public setup leaves them out: they are their makers' artwork.

To release on GitHub, raise `Version` in `Directory.Build.props`, merge it, then on `main` run
`powershell -ExecutionPolicy Bypass -File installer\release.ps1` (add `-Draft` to look it over before it is public).
It builds the public setup and attaches it to a new release; GitHub adds the source. `-Everything` releases the
setup with the catalogue figures and CAD artwork instead.

## Searching the SKF and NSK catalogues

The **Bearings** tab has a tab on its ribbon for each supplier, and each supplier's **Catalogue** lists the bearings
of its rolling bearings catalogue, where the program was built with that data (below). You can filter them by style,
size, designation and sealing and see their table figures; SKF's also open their pages on skf.com.

Pick a bearing and press **Drawing** or **Build Part**. Ball and roller bearings with two rings of equal width
(deep groove, angular contact, self-aligning, cylindrical, spherical, toroidal and more) are built with their
inner and outer rings, seals or shields, and snap ring groove and ring, each as its own body. Thrust ball
bearings are built as their washers, tapered roller bearings as cone and cup (matched pairs too), and insert
bearings, cam rollers and followers, needle bearings, roller thrust bearings and sleeve units have their own
shapes. A few hundred (combined needle bearings, double row tapered and some others) are built as their
boundary ring only. The page says what each model leaves out or had to estimate.

Two **build options**, both ticked to start with:

- **Internal geometry** (SOLIDWORKS only): balls or rollers, their cage, and the raceways that hold them.
- **Shaped seals and shields**: moulded seals and pressed shields seated in a groove, in place of plain discs.

The catalogue prints neither, so both are estimates that fit its outside figures, not SKF's designs.

The drawing carries **tables** from the bearing's catalogue line down its right side: load ratings, fatigue
limit, speeds, mass, corner and mounting dimensions, calculation factors and the PDF page, and which dimensions are
not SKF's.
The Simplified drawings have the same tables. They use the supplier's catalogue bearing of exactly the same name
where there is one; otherwise they give the standard sizes and say there are no ratings.

NSK's catalogue covers its ball, cylindrical, tapered, spherical and thrust bearings, flanged miniatures among them.
NSK's tables give no shoulder diameters for most, so the rings' insides are estimated. A copy built without NSK's
data lists the standard ISO sizes under NSK's designations, without load ratings, speeds or masses.

**Finding the bearings in an assembly:** with the assembly open in SOLIDWORKS, press **Scan** on SKF's or
NSK's list. It reads each component without changing anything and lists that supplier's bearings and how many
there are (SKF's with a link to each on skf.com). A part built by this program is known by its properties;
another by a designation in its file name, checked against its measured size. A bearing from the other supplier
is shown as this one's equivalent. Failing all that, anything round with a bearing's exact bore, outside
diameter and width is listed as possible, for you to check.

The catalogue data is built in from `data/skf-catalogue.csv` and `data/nsk-catalogue.csv`, where those files exist
when you build. Git ignores them: neither the catalogues nor their figures are part of this repository's source.
`installer\read-nsk.ps1 -Pdf <your copy>` makes NSK's file from your own copy of its catalogue. The v0.2.0 setup on
the Releases page carries SKF's figures, with the CAD systems' logos and icons; those belong to their owners and are
not covered by the MIT licence. (A catalogue read by an earlier version, in `%APPDATA%\FastLib\bearings`, is used
instead.)

Each supplier's **Simplified** page builds standard sizes from ISO dimensions. Two build options, both
ticked to start with, add **internal geometry** (balls or rollers and cage, SOLIDWORKS only) and **shaped seals
and shields**; the inside is representative. With both unticked the part is a plain envelope.

## Architecture

```
Browser (React + TypeScript)             <-- HTTP/JSON on 127.0.0.1 -->  FastLib.exe (C# .NET 10)
                                                                              |
                                 Core (CAD-neutral) --> recipe --> CAD adapter --> SOLIDWORKS / Inventor (COM)
```

- **Core** holds the standards data and the rules, and produces a CAD-neutral *recipe* (in mm) plus
  the 2D drawing of the part, so both work without any CAD system connected.
- **Adapters** turn a recipe into a native part for one CAD system.
- **Web UI** shows a ribbon like the chosen CAD system's, validation messages and the drawing sheet, with
  command icons read from that system's install on your PC (none are shipped here). All standards data comes from
  the core.

## Repository layout

| Path | Contents |
|---|---|
| `src/FastenerStudio.App` | Launcher and local web server (the exe) |
| `src/FastenerStudio.Core` | CAD-neutral standards data, rules, recipes, drawings |
| `src/FastenerStudio.Cad.SolidWorks` | SOLIDWORKS adapter |
| `src/FastenerStudio.Cad.Inventor` | Inventor adapter |
| `tests/` | Unit tests for the core |
| `installer/` | Windows setup (WiX) |
| `web/` | Browser UI (Vite + React + TypeScript) |
| `docs/` | Porting notes and design decisions |
| `reference/vba/` | The original macros. They are the specification, so don't edit them |

## Prerequisites (development)

- Windows 10/11 with SOLIDWORKS and Inventor installed (developed against SOLIDWORKS 2026 and Inventor 2027)
- .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`)
- Node.js LTS (`winget install OpenJS.NodeJS.LTS`)

```
dotnet build FastLib.sln
dotnet test tests/FastenerStudio.Core.Tests
cd web && npm ci && npm run build && npm test
```

If SOLIDWORKS is installed somewhere other than the default folder, pass
`-p:SolidWorksApiDir="<install>\api\redist"` to `dotnet build`; for Inventor,
`-p:InventorApiDir="<install>\Bin\Public Assemblies"`.

The CAD interop DLLs are referenced from the local installs and are never committed to this repository.

## Macro library

The **Macros** tab holds [CodeStack's SOLIDWORKS macros](https://www.codestack.net/solidworks-tools/) by Xarial,
under their MIT licence. A button on the ribbon for each category lists its macros with what they do (or search
them all): pick one, read how it is used, change its settings (a layer name, an output folder), and press **Run**: it works on whatever is open in
SOLIDWORKS, and asks first if the macro deletes, saves, closes or prints. 91 run from here. The others need their
own window, a class module or a Document Manager licence, or aren't VBA; they are greyed in the list, with the
reason and a link to their page.

Inventor has ports of some of them, written for its own object model (each says what it did when it
finishes). They run in Inventor whichever system is building parts. NX has none yet.

To bring the library up to date, clone `xarial/codestack` somewhere outside this repository, run
`python -I tools/import-codestack.py <that folder>`, and read what changed before committing it.

## Using the original macros

The `.bas` files in `reference/vba/` can be imported into the SOLIDWORKS VBA editor
(File > Import). The `*_code.txt` files hold the UserForm code; the install steps are in the header
of each file.

## License

[MIT](LICENSE). The standards data comes from published ISO, EN, AS/NZS and AISC tables.
The catalogue PDF is read with [PdfPig](https://github.com/UglyToad/PdfPig) (Apache-2.0).
The macro library is [CodeStack's](https://github.com/xarial/codestack), (c) Xarial Pty Limited (MIT, in
`src/FastenerStudio.Core/Macros/codestack/LICENSE.md`).
