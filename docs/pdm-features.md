# PDM vault mode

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
