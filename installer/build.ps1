# Builds publish\FastenerStudio-Setup-<version>.msi: the app with the .NET runtimes inside, so the PC it is
# installed on needs nothing else (SOLIDWORKS or Inventor aside, to build parts).
# A build made where data\skf-catalogue.csv exists holds SKF's figures: keep such a setup in-house.
# -Public leaves them out, and the debug data with this computer's folder paths, and builds into publish\public\
# instead: that one can be handed out.
param([switch]$Public)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root $(if ($Public) { 'publish\public' } else { 'publish' })
$app = Join-Path $out 'app'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version

# Afresh, so that nothing stale is packed (nor an earlier build's catalogue)
$obj = Get-ChildItem (Join-Path $root 'src\*\obj\Release') -Directory -ErrorAction SilentlyContinue | ForEach-Object FullName
# WiX doesn't see that harvested files changed, and would reuse the last package: its folders go too
foreach ($old in @($app) + @($obj) + @((Join-Path $PSScriptRoot 'obj'), (Join-Path $PSScriptRoot 'bin'))) {
    if (Test-Path $old) { Remove-Item $old -Recurse -Force }
}
$symbols = if ($Public) { '-p:DebugType=none', '-p:DebugSymbols=false' } else { @() }
dotnet publish (Join-Path $root 'src\FastenerStudio.App') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:SatelliteResourceLanguages=en -p:PublicBuild=$($Public.IsPresent) @symbols -o $app
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

# An embedded file sits in the assembly byte for byte, so look for a line from the middle of the catalogue
$holdsCatalogue = $false
$catalogue = Join-Path $root 'data\skf-catalogue.csv'
if (Test-Path $catalogue) {
    $bytes = [Text.Encoding]::GetEncoding(28591)
    $lines = $bytes.GetString([IO.File]::ReadAllBytes($catalogue)) -split "`r?`n"
    $dll = $bytes.GetString([IO.File]::ReadAllBytes((Join-Path $app 'FastenerStudio.dll')))
    $holdsCatalogue = $dll.Contains($lines[[int]($lines.Count / 2)])
}
if ($Public -and $holdsCatalogue) { throw 'The catalogue is in a public build: do not hand it out.' }
if ($Public) {
    foreach ($file in Get-ChildItem (Join-Path $app 'FastenerStudio*.dll')) {
        # MPDB starts embedded debug data
        if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($file.FullName)).Contains('MPDB')) {
            throw "$($file.Name) holds debug data with local paths: do not hand it out."
        }
    }
}

dotnet build (Join-Path $PSScriptRoot 'FastenerStudio.wixproj') -c Release -p:ProductVersion=$version -p:AppDir=$app `
    -o $out
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }

"Installer: " + (Join-Path $out "FastenerStudio-Setup-$version.msi")
"SKF catalogue inside: " + $(if ($holdsCatalogue) { 'yes, keep this setup in-house' } else { 'no' })
