# PDM vault mode

There are two vaults to choose from in the PDM menu: **PDMLite** (below) and SOLIDWORKS PDM (the rest of this page).

## PDMLite

Owner's request, 2026-12-24: make FastLib work around PDMLite, and make its properties fit PDMLite's data card. The rest of
this section is Claude's design.

- **Nothing to set up.** Where a new enough PDMLite is installed and has a vault folder, FastLib uses it from the first
  start, once. Switching it off, or choosing the other vault, is kept. The folders to save in move into the vault
  (`Hardware\Fasteners`, `Weldments`, `Bearings`) and go back where they were when it is switched off.
- **How it talks to the vault:** through PDMLite's own programs in `Program Files\PDMLite`, which hold the sign-in.
  `pdm-helper.exe` looks files up and checks them out. `PdmLite.Menu.exe --quiet check-in` checks a part in, because that is
  the same check-in as by hand: it writes the part number, weight, material and title block. FastLib never sees a password
  or key. An older PDMLite without `--quiet` is refused, because it would open a window and wait.
- **Saving:** a new part is saved and checked in while it is open, and the page says its part number. One of the same name is
  shown with its number, state and folder, wherever it is in the vault, with a button to open it instead.
- **Left alone:** released and approved parts, parts that somebody else has, renamed or deleted ones, and names that are used
  in another folder. The batch plan says how many and why before anything is built. The report counts them as left alone, and
  they don't stop a batch.
- **When the check-in fails**, for instance because the server has gone: a part from the Save box stays in the vault folder and
  the button becomes **Check in again**. A new part from a batch is removed again, so that the next run makes it instead of
  skipping it as already there. One that was being replaced stays checked out.
- **Weldment profiles** (`.SLDLFP`) are kept in the vault like any other file, without a part number or a filled data card,
  because PDMLite only reads parts, assemblies and drawings.
- **221 profile file names are used by two or more kinds of section** (`26.9x2.0.SLDLFP` is a CHS in both AS/NZS and EN), and a
  vault holds each name once. Only the first of each can be saved there, unless another name is typed. Not decided yet.
- **Data card:** the card reads the properties in the file. `PartName` is written into every part for it. `PartNo` starts as
  the file name and becomes the vault's number at the first check-in. Description, Material and PartName are on PDMLite's
  card from the start. The PDM menu shows which others are only in the file (Standard, Size, Grade, Thread, Designation,
  Supplier) and adds them on request, which takes an administrator of the vault.

**Tested all the way through in SOLIDWORKS (2026-12-25)** with `tests/vault/run.ps1`: new and replaced fasteners, batches with
released parts and parts of somebody else, a bearing, weldment profiles, and the server going away before and during a check-in.
It makes a vault, a server and settings of its own and never uses the real ones. Not covered: clicking in the page itself,
a vault folder that PDMLite's File Explorer program is looking after at the same time, and a server on another computer.

## SOLIDWORKS PDM

Owner's request, 2026-12-18: a **PDM** switch in the top bar. With it off nothing about a vault shows or is asked for;
with it on, the vault's locations and names are kept (top bar > PDM) and the features below become available.

**Built 2026-12-18 (owner: "implement pdm mode"), not yet tried against a real vault.** Marked **[built]** below; the rest is
not built. This PC has no PDM client, so the vault calls (`App/EpdmVault.cs`, late bound through COM, no interop DLLs)
have never run; every rule around them (`Core/Pdm`, `BatchRunner`) is tested against a fake vault. **Test in a vault that
isn't the production one**, starting with Top bar > PDM > Test connection, then Look up file.

## Settings the mode keeps
Vault name; the vault's local folder (root of the local view); the library folder in the vault; the check-in comment;
the card variable names for part number, description, material and standard; the states for new standard parts and new
custom parts.

## How it would talk to the vault
The PDM client's own API (the EPDM interop DLLs, referenced from the install like the SOLIDWORKS ones, never committed),
on the same single worker thread rule as the CAD adapters. It needs the PDM client installed and a logged-in vault; it
must say so plainly when it isn't. Every action that writes to the vault shows a preview first and waits for a
confirmation. The owner has to test each feature: nothing here can be seen from Claude Code.

## Features, in the suggested order

### Checking in and out
1. **[built] Check out before replacing.** A batch (or a save) over a file that is read-only because it is in the vault checks it
   out, replaces it and checks it back in, instead of skipping it. Today read-only files are skipped.
2. **[built] Save into the vault and check in.** A "check in to vault" option on the Save box: save into the library folder, add
   the file, check in with the comment.
3. **Get latest** of the library folder before a batch. (Not separate: a check-out takes the latest version.)

### Data and properties
4. **[built] Card variables.** Fill the vault card (part number, description, material, standard) when a file is added, using the
   variable names set here.
5. **Part numbers from the vault.** Take the next number from a vault serial number, or check a number isn't taken.
6. **Find before you build.** Look in the vault for the same file name or properties and offer to use the existing part.
7. **Library audit.** Scan the library folder and report parts that differ from the current standard, lack properties,
   have the wrong names or the wrong state.

### Workflow state
8. **Set the state** of new library parts (standard / custom), where the user has permission.
9. **Show state and revision** beside a part in the search results and in a batch plan.
10. **[built] Flag files checked out by someone else** before a batch runs, naming who has them.

### Assemblies
11. **Where used.** For a fastener or bearing, list the assemblies that use it (vault reference data).
12. **Replace across assemblies.** Swap one library part for another in chosen assemblies, with a preview.
13. **Assembly scan for fasteners** (in `ideas.md`) reads the same property names.

### Safety
14. **[partly built] Preview first.** The batch plan line says how many parts will be added, checked out and replaced, left
    alone (locked by others, named) or refused (outside the vault). It is a summary, not a per-file confirmation.
    Every vault write should list exactly what will be checked out, replaced and checked in; nothing
    is written until it is confirmed. Read-only files that cannot be checked out are never touched.

## Needed from the owner before building any of it
The vault name and local view folder, the library folder path, the card variable names, the state names and who may
change them, and a vault to test in that is not the production one.
