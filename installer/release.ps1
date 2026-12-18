# Releases on GitHub: builds a setup from main and attaches it to a new release v<version>, to which GitHub adds
# the source. Raise Version in Directory.Build.props (and merge) first.
# By default (owner's choice, 2026-12-18) the setup carries SKF's and NSK's catalogue figures and the CAD systems'
# artwork from data\, which are theirs. -Public leaves them out. -Draft leaves the release unpublished, to look
# over on the site. Needs the GitHub CLI, signed in. (-Everything is still accepted: it is the default now.)
param([switch]$Draft, [switch]$Public, [switch]$Everything, [string]$Notes)
$ErrorActionPreference = 'Stop'
$Everything = -not $Public
$root = Split-Path $PSScriptRoot -Parent
$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe' }
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$tag = "v$version"
if (-not $Notes) {
    $Notes = 'Windows setup with .NET included. Needs SOLIDWORKS or Autodesk Inventor to build parts (developed on SOLIDWORKS 2026 and Inventor 2027). The setup is unsigned, so Windows may warn. '
    $Notes += if ($Everything) {
        'Includes the SKF and NSK bearing catalogue figures, and logos, icons and colours of SOLIDWORKS, Inventor and NX. These belong to SKF, NSK, Dassault Systemes, Autodesk and Siemens and are not covered by the MIT licence of this repository; this project is not affiliated with or endorsed by them.'
    }
    else { 'The SKF and NSK bearing catalogues are not included; Simplified bearings work.' }
}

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

    if ($Everything) {
        foreach ($needed in 'data\skf-catalogue.csv', 'data\nsk-catalogue.csv', 'data\art\logos\solidworks.png') {
            if (-not (Test-Path $needed)) { throw "$needed is missing: this computer can't build a setup with everything." }
        }
    }
    & (Join-Path $PSScriptRoot 'build.ps1') -Public:(-not $Everything)
    $folder = if ($Everything) { 'publish' } else { 'publish\public' }

    $options = @('--target', $commit, '--title', "FastLib $version", '--notes', $Notes)
    # After the first release, GitHub lists what changed since the last one
    if ($released.Count -gt 0) { $options += '--generate-notes' }
    if ($Draft) { $options += '--draft' }
    & $gh release create $tag (Join-Path $root "$folder\FastLib-Setup-$version.msi") @options
    if ($LASTEXITCODE -ne 0) { throw 'Creating the release failed.' }
}
finally {
    Pop-Location
}
