# Saves the logos, icons and menu colours of the CAD systems installed here into data\art, which builds carry
# from then on, so a PC without them looks the same. Run it again after a new CAD release or a new icon.
# The artwork is Dassault's, Autodesk's and Siemens': data\ is not committed, and -Public leaves it out.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
dotnet run --project (Join-Path $root 'src\FastenerStudio.App') -c Release --no-launch-profile -- --save-art (Join-Path $root 'data\art')
if ($LASTEXITCODE -ne 0) { throw 'Saving the artwork failed.' }
