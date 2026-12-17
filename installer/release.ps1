# Releases on GitHub: builds the public setup from main and attaches it to a new release v<version>, to which
# GitHub adds the source. Raise Version in Directory.Build.props (and merge) first.
# -Draft leaves it unpublished, to look over on the site. Needs the GitHub CLI, signed in.
param([switch]$Draft, [string]$Notes = 'Windows setup with .NET included. Needs SOLIDWORKS or Autodesk Inventor to build parts (developed on SOLIDWORKS 2026 and Inventor 2027). The setup is unsigned, so Windows may warn. The SKF bearing catalogue is not included; Simplified bearings work.')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe' }
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$tag = "v$version"

Push-Location $root
try {
    # What is built must be what the release's source shows
    if (git status --porcelain) { throw 'There are uncommitted changes.' }
    git fetch -q origin main
    if ($LASTEXITCODE -ne 0) { throw 'Could not reach GitHub.' }
    $commit = git rev-parse HEAD
    if ($commit -ne (git rev-parse origin/main)) { throw 'This is not the pushed main: switch to main and pull.' }

    $released = @(& $gh release list --json tagName --jq '.[].tagName')
    if ($LASTEXITCODE -ne 0) { throw 'Could not list the releases.' }
    if (($released -contains $tag) -or (git ls-remote --tags origin "refs/tags/$tag")) {
        throw "$tag exists already: raise Version in Directory.Build.props."
    }

    & (Join-Path $PSScriptRoot 'build.ps1') -Public

    $options = @('--target', $commit, '--title', "FastenerStudio $version", '--notes', $Notes)
    # After the first release, GitHub lists what changed since the last one
    if ($released.Count -gt 0) { $options += '--generate-notes' }
    if ($Draft) { $options += '--draft' }
    & $gh release create $tag (Join-Path $root "publish\public\FastenerStudio-Setup-$version.msi") @options
    if ($LASTEXITCODE -ne 0) { throw 'Creating the release failed.' }
}
finally {
    Pop-Location
}
