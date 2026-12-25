# Builds real parts in SOLIDWORKS with FastLib and checks them into a PDMLite vault, all the way through.
# Everything is made for the test and thrown away: the vault, its server on this computer, the sign-in, the vault folder and
# FastLib's settings. SOLIDWORKS and FastLib run on a Windows desktop of their own, so nothing appears on the screen.
# It refuses to start with SOLIDWORKS open, or when its settings point anywhere but at its own server and folder.
# SOLIDWORKS keeps its lists of library folders for each Windows user, so those are written down before the run and put back
# after it, and it fails if any of them differs then. After a run that was killed, the next one puts them back first.
#
#   tests\vault\run.ps1 -PdmLite <PDMLite's source folder, after "cargo build">
#
# -Suite runs only the cases whose name has that word. Not run by GitHub, which has no SOLIDWORKS.
param([Parameter(Mandatory)][string]$PdmLite, [string]$Suite = '', [switch]$KeepFiles, [switch]$Unseen)
$ErrorActionPreference = 'Stop'
$port = 5136 # FastLib's for development: never the one it is used on
if (Get-Process SLDWORKS -ErrorAction SilentlyContinue) { throw 'Close SOLIDWORKS first.' }
function Listening($number) { [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | Where-Object Port -eq $number }
if (Listening $port) { throw "Something is using port $port already." }

$swFolder = (Get-ItemProperty 'HKLM:\SOFTWARE\SolidWorks\SOLIDWORKS 2026\Setup').'SolidWorks Folder'
$redist = 'sldworks', 'swconst' | ForEach-Object { Join-Path $swFolder "api\redist\SolidWorks.Interop.$_.dll" }
$redist | ForEach-Object { [Reflection.Assembly]::LoadFrom($_) | Out-Null }
Add-Type -Path "$PSScriptRoot\Desk.cs" -ReferencedAssemblies $redist

# Runs itself again on the other desktop, and passes on what that one says
if (-not $Unseen) {
    $says = [IO.Path]::GetTempFileName()
    $line = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -PdmLite `"$(Resolve-Path $PdmLite)`" -Suite `"$Suite`" -Unseen$(if ($KeepFiles) { ' -KeepFiles' })"
    $run = Get-Process -Id ([FastLibTest.Desk]::Start("$env:windir\System32\cmd.exe", "/d /s /c `"powershell $line > `"$says`" 2>&1`""))
    $handle = $run.Handle # without this, ExitCode stays empty
    $shown = 0
    do {
        $ended = $run.WaitForExit(1000)
        $lines = @(Get-Content $says)
        $lines | Select-Object -Skip $shown
        $shown = $lines.Count
    } until ($ended)
    Remove-Item $says -ErrorAction SilentlyContinue
    exit $run.ExitCode
}

$root = Split-Path (Split-Path $PSScriptRoot)
$fastLib = Join-Path $root 'src\FastenerStudio.App\bin\Debug\net10.0-windows\FastLib.exe'
$built = Join-Path (Resolve-Path $PdmLite) 'target\debug'
foreach ($needed in $fastLib, "$built\pdm.exe", "$built\pdm-server.exe", "$built\pdm-helper.exe", "$built\pdm-explorer.exe") {
    if (-not (Test-Path $needed)) { throw "Build this first: $needed" }
}
# Not in the Temp folder, where Windows doesn't let PDMLite list files that aren't downloaded
$temp = Join-Path $env:LOCALAPPDATA ('fastlib-vault-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$programs, $work, $elsewhere = 'programs', 'work', 'work of another' | ForEach-Object { Join-Path $temp $_ }
New-Item $programs, $work, $elsewhere, "$temp\settings" -ItemType Directory | Out-Null

# ---- SOLIDWORKS' lists of folders, as this Windows user has them
$listsKey = 'HKCU:\Software\SolidWorks\SOLIDWORKS 2026\ExtReferences'
$listsSaved = "$env:LOCALAPPDATA\FastLibTest-lists.json"
function Lists {
    $lists = [ordered]@{}
    $key = Get-Item $listsKey
    $key.GetValueNames() | Sort-Object | ForEach-Object { $lists[$_] = "$($key.GetValue($_, $null, 'DoNotExpandEnvironmentNames'))" }
    $lists
}
function Restore-Lists {
    $wanted = Get-Content $listsSaved -Raw -Encoding UTF8 | ConvertFrom-Json
    $now = Lists
    foreach ($one in $wanted.PSObject.Properties | Where-Object { $now[$_.Name] -cne $_.Value }) {
        Write-Host "SOLIDWORKS' $($one.Name) is put back: it was $($now[$one.Name])"
        Set-ItemProperty $listsKey $one.Name $one.Value -Type (Get-Item $listsKey).GetValueKind($one.Name)
    }
    # Proved by reading them again, and only then forgotten
    $now = Lists
    $wrong = @($wanted.PSObject.Properties | Where-Object { $now[$_.Name] -cne $_.Value }).Count + @($now.Keys | Where-Object { $null -eq $wanted.PSObject.Properties[$_] }).Count
    if ($wrong) { Write-Host "SOLIDWORKS' lists of folders are NOT as they were: see $listsSaved"; return $false }
    Remove-Item $listsSaved
    Write-Host "SOLIDWORKS' lists of folders are the same as before the run ($($now.Count) compared)"
    $true
}
if (Test-Path $listsSaved) { if (-not (Restore-Lists)) { throw 'An earlier run left other lists of folders.' } }
Lists | ConvertTo-Json | Set-Content $listsSaved -Encoding UTF8

# ---- PDMLite's program for checking in, from its source
$compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$redist | Copy-Item -Destination $programs
# Of the files that its own setup.ps1 makes it from, so that a new one there is not missed here
$setup = [Management.Automation.Language.Parser]::ParseFile((Resolve-Path "$PdmLite\addin\setup.ps1"), [ref]$null, [ref]$null)
$list = $setup.Find({ param($at) $at -is [Management.Automation.Language.AssignmentStatementAst] -and $at.Left.Extent.Text -eq '$menuSources' }, $true)
$sources = @(if ($list) { $list.Right.FindAll({ param($at) $at -is [Management.Automation.Language.StringConstantExpressionAst] -and $at.Value -like '*.cs' }, $true) } ) |
    ForEach-Object { Join-Path "$PdmLite\addin" $_.Value }
if (-not $sources) { throw "PDMLite's addin\setup.ps1 has no `$menuSources any more: say here how PdmLite.Menu.exe is made." }
& $compiler /nologo /target:winexe /platform:x64 "/out:$programs\PdmLite.Menu.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll ($redist | ForEach-Object { "/reference:$_" }) $sources
if ($LASTEXITCODE -ne 0) { throw 'PDMLite did not build.' }
Copy-Item "$built\pdm-helper.exe" $programs
Copy-Item "$programs\PdmLite.Menu.exe" "$programs\Real.Menu.exe"
& $compiler /nologo "/out:$temp\Halfway.exe" "$PSScriptRoot\Halfway.cs"
if ($LASTEXITCODE -ne 0) { throw 'Halfway.cs did not build.' }
$helper = "$programs\pdm-helper.exe"

# ---- What the cases use
$failed = 0
function Check($what, $good, $detail = '') {
    if (-not $good) { $script:failed++ }
    Write-Host ('{0} {1}{2}' -f $(if ($good) { 'PASS' } else { 'FAIL' }), $what, $(if ($good) { '' } else { ": $detail" }))
}
function Same($what, $wanted, $got) { Check $what ("$wanted" -ceq "$got") "wanted '$wanted', got '$got'" }
function Like($what, $wanted, $got) { Check $what ("$got" -like $wanted) "wanted '$wanted', got '$got'" }

# FastLib's own API, as its page uses it. A refusal is returned like an answer.
function Api($path, $body) {
    $request = @{ Uri = "http://127.0.0.1:$port/api$path"; TimeoutSec = 400; UseBasicParsing = $true }
    if ($null -ne $body) {
        $request.Method = 'Post'; $request.ContentType = 'application/json'
        $request.Body = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $body -Depth 9 -Compress))
    }
    try { $answer = Invoke-WebRequest @request }
    catch [Net.WebException] {
        if (-not $_.Exception.Response) { throw "$path`: $($_.Exception.Message). Windows: $([FastLibTest.Desk]::Windows() -join '; ')" }
        return (New-Object IO.StreamReader $_.Exception.Response.GetResponseStream()).ReadToEnd() | ConvertFrom-Json
    }
    [Text.Encoding]::UTF8.GetString($answer.RawContentStream.ToArray()) | ConvertFrom-Json
}
function Helper([string[]]$arguments, $request) {
    $answer = $(if ($null -ne $request) { ConvertTo-Json $request -Compress | & $helper @arguments } else { & $helper @arguments }) | ConvertFrom-Json
    if ($answer.error) { throw $answer.error }
    $answer.ok
}
# As the second person, at a computer of their own
function Other([scriptblock]$what) {
    $env:PDM_HELPER_SETTINGS = "$temp\other.json"
    try { & $what } finally { $env:PDM_HELPER_SETTINGS = "$temp\helper.json" }
}
function In-Vault($name) { (Helper 'status', "$work\$name").file }
function Build($body, $kind = 'fasteners') {
    $part = Api "/$kind/build" $body
    if (-not $part.document) { throw "Not built: $($part | ConvertTo-Json -Depth 5)" }
    $part
}
function Save($part, $folder, [switch]$Overwrite, [switch]$Bearing) {
    Api '/cad/save' @{ documentTitle = $part.document; folder = $folder; fileName = $part.fileName; overwrite = [bool]$Overwrite; bearing = [bool]$Bearing; checkIn = $true }
}
# -Most: cancelled when that many are done
function Batch($start, $body, $most = 0) {
    $answer = Api $start $body
    if (-not $answer.progress) { throw "The batch did not start: $($answer | ConvertTo-Json -Depth 5)" }
    for ($i = 0; $i -lt 600; $i++) {
        $now = (Api '/batch').progress
        if ($now.state -ne 'Running') { return $now }
        if ($most -and $now.done -ge $most) { Api '/batch/cancel' @{} | Out-Null }
        Start-Sleep 1
    }
    throw "The batch did not end. Windows: $([FastLibTest.Desk]::Windows() -join '; ')"
}
function Start-Server {
    $script:server = Start-Process "$built\pdm-server.exe" "--listen 127.0.0.1:$serverPort" -RedirectStandardOutput "$temp\server.log" -WindowStyle Hidden -PassThru
    for ($i = 0; $i -lt 100 -and -not (Listening $serverPort); $i++) { Start-Sleep -Milliseconds 100 }
}
# The server stops when the next part has been saved and its check-in begins
function Halfway([scriptblock]$what) {
    Copy-Item "$temp\Halfway.exe" "$programs\PdmLite.Menu.exe" -Force
    "$($script:server.Id)" | Set-Content "$programs\server.txt"
    try { & $what }
    finally {
        Copy-Item "$programs\Real.Menu.exe" "$programs\PdmLite.Menu.exe" -Force
        if ($script:server.HasExited) { Start-Server }
    }
}
# PDMLite's File Explorer program for the test's folder only, without its menus. It lists files that aren't downloaded.
function Start-Explorer {
    $script:explorer = Start-Process "$built\pdm-explorer.exe" '--folder-only --every 1000' -WindowStyle Hidden -PassThru
    $roots = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager'
    for ($i = 0; $i -lt 300; $i++) {
        foreach ($root in Get-ChildItem $roots -ErrorAction SilentlyContinue | Where-Object PSChildName -like 'PDMLite!*') {
            $users = Get-Item "$($root.PSPath)\UserSyncRoots" -ErrorAction SilentlyContinue
            if ($users -and @($users.GetValueNames() | ForEach-Object { $users.GetValue($_) }) -contains $work -and $root.GetValue('NamespaceCLSID')) {
                # Windows adds a place to File Explorer for it, which nobody has to see
                $script:place = "HKCU:\Software\Classes\CLSID\$($root.GetValue('NamespaceCLSID'))"
                New-Item $place -Force | Out-Null
                Set-ItemProperty $place 'System.IsPinnedToNameSpaceTree' 0 -Type DWord
                return
            }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "The vault folder was not listed: $(Get-Content "$temp\helper.log" -ErrorAction SilentlyContinue)"
}
function Stop-Explorer {
    if (-not $script:explorer) { return }
    if (-not $script:explorer.HasExited) { $script:explorer | Stop-Process -Force; $script:explorer.WaitForExit() }
    $script:explorer = $null
    (Start-Process "$built\pdm-explorer.exe" '--folder-only --remove' -WindowStyle Hidden -PassThru).WaitForExit(30000) | Out-Null
    if ($script:place) { Remove-Item $script:place -Recurse -Force -ErrorAction SilentlyContinue }
}
# Listed, with its content still in the vault only
function Online-Only($path) { (Test-Path $path) -and ([int][IO.File]::GetAttributes($path) -band 0x400000) -ne 0 }
function Remove-Copy($path) { $file = Get-Item $path; $file.IsReadOnly = $false; $file.Delete() }
function Stop-Server { $script:server | Stop-Process; $script:server.WaitForExit() }

# What must be true of every part that was checked in
function Sound($what, $folder, $name, $version = 1) {
    [FastLibTest.Sw]::CloseAll($sw)
    $status = Helper 'status', "$work\$folder\$name"
    Check "$what`: in the vault" $status.in_vault "$status"
    if (-not $status.in_vault) { return }
    Same "$what`: in the folder it was saved in" $folder.Replace('\', '/') $status.file.folder
    Same "$what`: version" $version $status.file.latest_version
    Check "$what`: not checked out" (-not $status.file.checkout) "$($status.file.checkout)"
    Check "$what`: read-only" (Get-Item "$work\$folder\$name").IsReadOnly
    Same "$what`: the copy here is the vault's" "$version False" "$($status.local_version) $($status.replaced)"
    if ($name -like '*.SLDLFP') { return } # to PDMLite it is a file like any other: no number and no card
    $properties = [FastLibTest.Sw]::Properties($sw, "$work\$folder\$name")
    $number = $status.file.part_number
    Check "$what`: has a part number" ($number -like 'P-*') $number
    Same "$what`: the number is in the file" $number $properties['PartNo']
    foreach ($field in 'Description', 'Material', 'PartName') {
        Check "$what`: $field is filled" ("$($properties[$field])" -ne '' -and "$($properties[$field])" -notlike '*SW-*') "'$($properties[$field])'"
        $variable = if ($field -eq 'PartName') { 'Part Name' } else { $field }
        Same "$what`: $field is on the card" $properties[$field] $status.card.fields.$variable
    }
    Same "$what`: nobody drew it" '' "$($properties['DrawnBy'])$($status.card.fields.'Drawn By')"
    Check "$what`: the card has a weight" ([double]('0' + $status.card.fields.Weight) -gt 0) "'$($status.card.fields.Weight)'"
}
# Nothing in the vault folder that the vault doesn't have, and nothing else left behind
function Tidy($what, [string[]]$except = @()) {
    [FastLibTest.Sw]::CloseAll($sw)
    $files = @(Get-ChildItem $work -Recurse -File -Force | Where-Object { $except -notcontains $_.Name } | ForEach-Object FullName)
    if ($files.Count -eq 0) { return }
    $left = @()
    foreach ($file in $files) { $s = Helper 'status', $file; if (-not $s.in_vault -or $s.held_here -or -not (Get-Item $file -Force).IsReadOnly) { $left += $file.Substring($work.Length + 1) } }
    Check "$what`: no half files are left" ($left.Count -eq 0) ($left -join ', ')
}

$cases = [ordered]@{}
. "$PSScriptRoot\cases.ps1"

$before = $env:PDM_VAULT, $env:PDM_HELPER_SETTINGS, $env:FASTENERSTUDIO_PDMLITE_DIR, $env:FASTENERSTUDIO_SETTINGS_DIR, $env:ASPNETCORE_ENVIRONMENT
$env:PDM_VAULT = "$temp\vault"
$env:PDM_HELPER_SETTINGS = "$temp\helper.json"
$env:FASTENERSTUDIO_PDMLITE_DIR = $programs
$env:FASTENERSTUDIO_SETTINGS_DIR = "$temp\settings"
$env:ASPNETCORE_ENVIRONMENT = 'Development' # no icon by the clock, no browser, and not the one program that may run
$server = $null; $sw = 0; $app = 0; $explorer = $null; $place = $null; $same = $false
try {
    & "$built\pdm.exe" init | Out-Null
    $free = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 0
    $free.Start(); $serverPort = $free.LocalEndpoint.Port; $free.Stop()
    Start-Server
    foreach ($one in @{ user = 'tester'; folder = $work; settings = "$temp\helper.json" }, @{ user = 'other'; folder = $elsewhere; settings = "$temp\other.json" }) {
        # Made now, so that no password is ever written down
        $password = [Guid]::NewGuid().ToString('N')
        $password | & "$built\pdm.exe" password-set $one.user --new-administrator | Out-Null
        $env:PDM_HELPER_SETTINGS = $one.settings
        Helper 'setup' @{ server = "http://127.0.0.1:$serverPort"; username = $one.user; password = $password; folder = $one.folder; computer = "$($one.user)-pc" } | Out-Null
    }
    $env:PDM_HELPER_SETTINGS = "$temp\helper.json"

    # Nothing runs before it is certain whose vault this is
    $settings = Helper 'settings'
    if ($settings.server -ne "http://127.0.0.1:$serverPort" -or $settings.folder -ne $work) { throw "Not the test's own vault: $($settings.server), $($settings.folder)" }
    Write-Host "Vault: $($settings.server), $($settings.folder)"

    # Hidden: with a console window of its own on this desktop, Windows sometimes closed it, and FastLib with it (0xC000013A)
    $app = (Start-Process $fastLib '--no-browser' -RedirectStandardOutput "$temp\fastlib.log" -WindowStyle Hidden -PassThru).Id
    for ($i = 0; $i -lt 100 -and -not (Listening $port); $i++) { Start-Sleep -Milliseconds 200 }
    Api '/settings/pdm' @{ enabled = $true; system = 'pdmlite' } | Out-Null
    $status = Api '/pdm/test' @{}
    if (-not $status.connected -or $status.root -ne $work) { throw "FastLib isn't using the test's vault: $($status | ConvertTo-Json)" }

    # PDMLite's add-in, where it is installed, starts with SOLIDWORKS. It must read the same variable, or it uses the real vault.
    $installed = "$env:ProgramFiles\PDMLite\pdm-helper.exe"
    if (Test-Path $installed) {
        $its = (& $installed settings | ConvertFrom-Json).ok
        if ($its.server -ne $settings.server -or $its.folder -ne $work) { throw "The add-in would not use the test's vault, but $($its.server)" }
    }
    $sw = [FastLibTest.Desk]::Start((Join-Path $swFolder 'SLDWORKS.exe'), '')
    $deadline = (Get-Date).AddMinutes(5)
    while (-not [FastLibTest.Sw]::Ready($sw)) {
        if ((Get-Date) -gt $deadline) { throw "SOLIDWORKS did not start. Windows: $([FastLibTest.Desk]::Windows() -join '; ')" }
        Start-Sleep 2
    }
    $status = Api '/cad/connect' @{}
    if (-not $status.isConnected) { throw "FastLib doesn't see SOLIDWORKS: $($status | ConvertTo-Json)" }

    foreach ($name in $cases.Keys | Where-Object { $_ -like "*$Suite*" }) {
        Write-Host "`n$name"
        try { & $cases[$name] }
        catch { Check $name $false "$_ $($_.ScriptStackTrace)" }
        finally { [FastLibTest.Sw]::CloseAll($sw) }
    }
}
finally {
    if ($app -and -not (Get-Process -Id $app -ErrorAction SilentlyContinue)) { Write-Host "FastLib stopped by itself: $(Get-Content "$temp\fastlib.log" -Tail 20 | Out-String)" }
    if ($app) { Stop-Process -Id $app -Force -ErrorAction SilentlyContinue }
    if ($sw) {
        try { [FastLibTest.Sw]::Exit($sw) } catch { Write-Host "SOLIDWORKS did not close by itself: $_" }
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
        # The one started above, and never another
        $ours = Get-Process -Id $sw -ErrorAction SilentlyContinue | Where-Object ProcessName -eq 'SLDWORKS'
        if ($ours -and -not $ours.WaitForExit(60000)) { Write-Host 'SOLIDWORKS is stopped.'; $ours | Stop-Process -Force }
    }
    try { Stop-Explorer } catch { Write-Host "PDMLite's File Explorer program: $_" }
    $same = Restore-Lists
    if ($server -and -not $server.HasExited) { $server | Stop-Process }
    $env:PDM_VAULT, $env:PDM_HELPER_SETTINGS, $env:FASTENERSTUDIO_PDMLITE_DIR, $env:FASTENERSTUDIO_SETTINGS_DIR, $env:ASPNETCORE_ENVIRONMENT = $before
    if ($KeepFiles) { Write-Host "Files are in $temp" }
    else {
        Get-ChildItem $temp -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.IsReadOnly = $false }
        Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if (-not $same) { $failed++ }
Write-Host $(if ($failed) { "`nFAIL: $failed" } else { "`nAll passed" })
exit $failed
