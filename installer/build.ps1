# Builds publish\FastenerStudio-Setup-<version>.msi: the app with the .NET runtimes inside, so the PC it is
# installed on needs nothing else (SOLIDWORKS or Inventor aside, to build parts).
# A build made where data\ holds SKF's figures or the CAD systems' artwork (save-art.ps1) carries them: keep
# such a setup in-house.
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

# An embedded file sits in the assembly byte for byte: look for a line from the middle of the catalogue, and
# for one of the logos
$bytes = [Text.Encoding]::GetEncoding(28591)
$dll = $bytes.GetString([IO.File]::ReadAllBytes((Join-Path $app 'FastenerStudio.dll')))
$holdsCatalogue = $false
$catalogue = Join-Path $root 'data\skf-catalogue.csv'
if (Test-Path $catalogue) {
    $lines = $bytes.GetString([IO.File]::ReadAllBytes($catalogue)) -split "`r?`n"
    $holdsCatalogue = $dll.Contains($lines[[int]($lines.Count / 2)])
}
$holdsArt = $false
$logo = Join-Path $root 'data\art\logos\solidworks.png'
if (Test-Path $logo) { $holdsArt = $dll.Contains($bytes.GetString([IO.File]::ReadAllBytes($logo))) }
if ($Public -and ($holdsCatalogue -or $holdsArt)) { throw 'The catalogue or CAD artwork is in a public build: do not hand it out.' }
if ($Public) {
    foreach ($file in Get-ChildItem (Join-Path $app 'FastenerStudio*.dll')) {
        # MPDB starts embedded debug data
        if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($file.FullName)).Contains('MPDB')) {
            throw "$($file.Name) holds debug data with local paths: do not hand it out."
        }
    }
}

# The licences of everything packed with the program, from the packages themselves (PdfPig's has none, so
# its own are kept here)
$licences = (New-Item -ItemType Directory -Force (Join-Path $app 'licences')).FullName
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $licences 'FastenerStudio-LICENSE.txt')
Copy-Item (Join-Path $PSScriptRoot 'licences\*') $licences
foreach ($name in 'react', 'react-dom', 'scheduler') {
    Copy-Item (Join-Path $root "web\node_modules\$name\LICENSE") (Join-Path $licences "$name-LICENSE.txt")
}
$packages = $env:NUGET_PACKAGES
if (-not $packages) { $packages = Join-Path $env:USERPROFILE '.nuget\packages' }
$config = Get-Content (Join-Path $app 'FastenerStudio.runtimeconfig.json') -Raw | ConvertFrom-Json
foreach ($framework in $config.runtimeOptions.includedFrameworks) {
    $pack = Join-Path $packages "$($framework.name).runtime.win-x64\$($framework.version)".ToLower()
    $found = @(Get-ChildItem $pack -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY)')
    if ($found.Count -eq 0) { throw "No licence found for $($framework.name)." }
    foreach ($file in $found) { Copy-Item $file.FullName (Join-Path $licences "$($framework.name)-$($file.BaseName).txt") }
}

dotnet build (Join-Path $PSScriptRoot 'FastenerStudio.wixproj') -c Release -p:ProductVersion=$version -p:AppDir=$app `
    -o $out
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }

"Installer: " + (Join-Path $out "FastenerStudio-Setup-$version.msi")
"SKF catalogue inside: " + $(if ($holdsCatalogue) { 'yes' } else { 'no' })
"CAD artwork inside: " + $(if ($holdsArt) { 'yes' } else { 'no' })
if ($holdsCatalogue -or $holdsArt) { 'Keep this setup in-house.' }
