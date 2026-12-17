# Reads your own copy of NSK's rolling bearings catalogue into data\nsk-catalogue.csv, which builds on this
# computer then carry. The figures are NSK's: the file is never committed.
# Pages whose columns aren't as expected are listed and left out.
param([Parameter(Mandatory)][string]$Pdf)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$source = (Resolve-Path -LiteralPath $Pdf).Path
dotnet run --project (Join-Path $root 'src\FastenerStudio.App') -c Release --no-launch-profile -p:SkipWebBuild=true -- `
    --read-nsk $source (Join-Path $root 'data\nsk-catalogue.csv')
if ($LASTEXITCODE -ne 0) { throw 'Reading the catalogue failed.' }
