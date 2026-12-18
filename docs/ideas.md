# Ideas (not started)

Listed 2026-12-18 and approved by the owner as worth keeping; nothing here is built. Order inside a group is the
suggested order. Standards tables must come from the owner's copies of the standards, never from memory.

## Best value (suggested first)
1. **Counterbores** for socket head screws. (The Tools tab with fits, holes and joint checks was built and removed
   2026-12-18: the owner found it not useful.)
2. **Assembly scan for fasteners**: like the bearing scan; BOM with standard, size, grade, mass, finish; flags
   non-standard parts and missing properties. Reuses `Cad/AssemblyScan`. Needs the owner's PDM property names.

## More part families
- Australian standards (AS 1110 / 1111 / 1252, structural bolts) and inch UNC/UNF (ASME B18).
- Automotive: hydraulic fittings (JIC, BSP, ORB), keys and keyways (DIN 6885), studs, rivnuts, clevis and cotter
  pins, plain and flanged bushings.
- O-ring sections 3.53 / 5.33 / 6.99 mm (needs a source from the owner).
- Gears tab: roller-chain sprockets (ISO 606), timing pulleys (GT2 / HTD).

## Workflow
- One search over every family ("M8x30 socket"): **built 2026-12-18** (fasteners, pins, misc hardware; not bearings,
  gears, profiles, macros). Recent and favourite parts and an approved-sizes list are not done.
- Export the 2D sheet from the page: **DXF built 2026-12-18** (PDF stays Print > Save as PDF). Later: create a real CAD
  drawing from the part.
- One file with configurations per type (the VBA macro's option; fewer files in PDM). Not ported.
- Weldments: CSV import / export of own sizes: **built 2026-12-18**.

## PDM vault mode
The top-bar switch and its settings are built (2026-12-18); the vault features are listed in `docs/pdm-features.md` and
not started.

## Other
- Inventor: modelled threads and bearing internals (gaps in the adapter).
- Inventor macro ports (paused by the owner, 2026-12-18): 44 of 91 done; see "Macros tab" in CLAUDE.md.
- Rebuild the installer and release 0.3.0 (unreleased; includes start-with-Windows and the fastlib.localhost address).
