# Builds publish\FastenerStudio-Setup-<version>.msi: the app with the .NET runtimes inside, so the PC it is
# installed on needs nothing else (SOLIDWORKS or Inventor aside, to build parts).
# A build made where data\skf-catalogue.csv exists holds SKF's figures: keep such a setup in-house.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'publish\app'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version

# Afresh, so that nothing stale is packed
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish (Join-Path $root 'src\FastenerStudio.App') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:SatelliteResourceLanguages=en -o $app
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

dotnet build (Join-Path $PSScriptRoot 'FastenerStudio.wixproj') -c Release -p:ProductVersion=$version -p:AppDir=$app `
    -o (Join-Path $root 'publish')
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }

"Installer: " + (Join-Path $root "publish\FastenerStudio-Setup-$version.msi")
