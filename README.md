# FastenerStudio

Standard-part generator for CAD. A small Windows desktop program opens a page in your browser with a
menu and a 3D viewer, and builds native parts in your CAD system. SOLIDWORKS comes first, other CAD
systems later.

It replaces three working SOLIDWORKS VBA macros:

| Macro | Generates |
|---|---|
| FastenerGenerator | Metric ISO fasteners M2–M30: hex bolts and screws, socket, button and countersunk heads, set screws, nuts, nylocs, washers, dowel pins (26 types) |
| BearingGenerator | Deep groove, angular contact, cylindrical roller and thrust bearings (ISO 15 / ISO 104) |
| ProfileGenerator | Weldment profile library (`.SLDLFP`): AS/NZS, EN, AISC and aluminium sections, 88 types / 1446 sizes |

## Status

Not started. See the build stages in [CLAUDE.md](CLAUDE.md).

## Architecture

```
Browser (React + TypeScript + three.js)  <-- HTTP/JSON on 127.0.0.1 -->  FastenerStudio.exe (C# .NET)
                                                                              |
                                 Core (CAD-neutral) --> recipe --> CAD adapter --> SOLIDWORKS (COM)
```

- **Core** holds the standards data and the rules, and produces a CAD-neutral *recipe* (in mm) plus
  a preview mesh. The preview works without any CAD system connected.
- **Adapters** turn a recipe into a native part for one CAD system.
- **Web UI** shows menus, validation messages and the 3D preview. All standards data comes from the
  core.

## Repository layout

| Path | Contents |
|---|---|
| `src/` | .NET projects (app/server, core, CAD adapters). Added in Stage 1 |
| `tests/` | Unit tests for the core. Added in Stage 1 |
| `web/` | Browser UI. Added in Stage 1 |
| `docs/` | Porting notes and design decisions |
| `reference/vba/` | The original macros. They are the specification, so don't edit them |

## Prerequisites (development)

- Windows 10/11 with SOLIDWORKS installed (developed against SOLIDWORKS 2026)
- .NET SDK (version to be confirmed, see CLAUDE.md "Open decisions")
- Node.js LTS

The SOLIDWORKS interop DLLs are referenced from the local SOLIDWORKS install and are never committed
to this repository.

## Using the original macros

The `.bas` files in `reference/vba/` can be imported into the SOLIDWORKS VBA editor
(File > Import). The `*_code.txt` files hold the UserForm code; the install steps are in the header
of each file.
