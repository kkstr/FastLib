# The cases of run.ps1, in order: later ones use parts that earlier ones made.
$bolts, $nuts, $misc = 'Hardware\Bolts & Screws', 'Hardware\Nuts & Washers', 'Hardware\Misc Hardware'
$earlier = 'Hardware\Fasteners' # where everything went until 2026-12-25
$bolt = @{ typeId = 'iso4014'; size = 'M10'; length = 60; grade = '8.8' }

$cases['a new fastener'] = {
    $folders = (Api '/settings').tabFolders
    $folder = $folders.bolts
    Same 'the folder to save in is in the vault' "$work\$bolts" $folder
    Same 'and each tab has its own' 'Bearings, Bolts & Screws, Gears, Misc Hardware, Nuts & Washers, Weldments' `
        (($folders.PSObject.Properties.Value | ForEach-Object { $_.Replace("$work\Hardware\", '') } | Sort-Object) -join ', ')
    $part = Build $bolt
    $script:boltName = $part.fileName
    Same 'nothing of that name yet' '' (Api '/pdm/find' @{ name = $part.fileName }).found
    $saved = Save $part $folder
    Same 'saved' 'Saved' $saved.status
    Like 'and checked in, with its number' '*Checked in to the vault. Part number P-*' $saved.message
    Write-Host "     $($saved.message)"
    Sound 'bolt' $bolts $part.fileName
}
$cases['the same fastener again'] = {
    $found = (Api '/pdm/find' @{ name = $boltName }).found
    Same 'it is found' "$boltName Hardware/Bolts & Screws In Work" "$($found.name) $($found.folder) $($found.state)"
    $number = $found.partNumber
    $part = Build $bolt
    $asked = Save $part "$work\$bolts"
    Same 'asks before replacing' 'Exists' $asked.status
    Write-Host "     $($asked.message)"
    Same 'and has done nothing yet' '1 False' "$((In-Vault "$bolts\$boltName").latest_version) $((Helper 'status', "$work\$bolts\$boltName").held_here)"
    $saved = Save $part "$work\$bolts" -Overwrite
    Same 'replaced' 'Saved' $saved.status
    Write-Host "     $($saved.message)"
    Sound 'replaced bolt' $bolts $boltName 2
    Same 'it keeps its number' $number (In-Vault "$bolts\$boltName").part_number

    Tidy 'again'
}
$cases['a part that is in another folder'] = {
    # From before each tab had a folder
    $short = $bolt.Clone(); $short.length = 50
    $part = Build $short
    Same 'made where such parts were' 'Saved' (Save $part "$work\$earlier").status
    $part = Build $short
    $asked = Save $part "$work\$bolts"
    Same 'counts as already there' 'Exists' $asked.status
    Like 'and says where' '*already in the vault, in Hardware/Fasteners, as P-*' $asked.message
    $plan = Api '/batch/plan' @{ batch = @{ template = $bolt; fromSize = 'M10'; toSize = 'M10' }; folder = "$work\$bolts" }
    Same 'the plan counts it too' '2 1 Hardware/Fasteners' "$($plan.vault.plan.checkOut) $($plan.vault.plan.elsewhere) $($plan.vault.plan.elsewhereFolders)"
    Same 'not as a new one' "$($plan.valid - 2) 2" "$($plan.folder.new) $($plan.folder.replaceable)"
    [FastLibTest.Sw]::CloseAll($sw) # the first one is open, and FastLib doesn't replace an open part
    $part = Build $short
    $saved = Save $part "$work\$bolts" -Overwrite
    Same 'and is replaced where it is' "Saved $work\$earlier\$($part.fileName)" "$($saved.status) $($saved.path)"
    Write-Host "     $($saved.message)"
    Sound 'replaced where it was' $earlier $part.fileName 2
    Check 'with no second one' (-not (Test-Path "$work\$bolts\$($part.fileName)"))

    # In a folder that isn't the library's
    $short.length = 45
    Same 'made in a project' 'Saved' (Save (Build $short) "$work\Projects").status
    $elsewhere = Save (Build $short) "$work\$bolts" -Overwrite
    Like 'that one is left alone' '*already has a file called * in Projects, as P-*' $elsewhere.message
    Tidy 'another folder'
}
$cases['the other tabs'] = {
    $folders = (Api '/settings').tabFolders
    foreach ($one in @{ kind = 'misc'; body = @{ typeId = 'din471'; size = '20' }; folder = $folders.misc; to = $misc },
        @{ kind = 'fasteners'; body = @{ typeId = 'iso2338'; size = '6'; length = 20 }; folder = $folders.misc; to = $misc },
        @{ kind = 'gears'; body = $null; folder = $folders.gears; to = 'Hardware\Gears' }) {
        if ($one.kind -eq 'gears') {
            $rack = (Api '/gears').types | Where-Object { -not $_.needsTeethCut }
            $values = @{}; $rack.fields | ForEach-Object { $values[$_.key] = $_.default }
            $one.body = @{ typeId = $rack.id; values = $values }
        }
        $part = Build $one.body $one.kind
        $saved = Save $part $one.folder
        Same "$($part.fileName) saved" 'Saved' $saved.status
        Sound $part.fileName $one.to $part.fileName
    }
    Tidy 'other tabs'
}
$cases['opening the one that is there'] = {
    $opened = Api '/pdm/open' @{ name = $boltName }
    Same 'the vault says where it is' "$work\$bolts\$boltName" $opened.opened
    for ($i = 0; $i -lt 60 -and [FastLibTest.Sw]::Titles($sw) -notcontains $boltName; $i++) { Start-Sleep 1 }
    Check 'and it opens in SOLIDWORKS' ([FastLibTest.Sw]::Titles($sw) -contains $boltName) "open: $([FastLibTest.Sw]::Titles($sw) -join ', ')"
    Same 'in the one that was running' 1 @(Get-Process SLDWORKS).Count
}
$cases['the part is open'] = {
    [FastLibTest.Sw]::Show($sw, "$work\$bolts\$boltName")
    $saved = Save (Build $bolt) "$work\$bolts" -Overwrite
    Same 'not replaced while it is open' 'OpenInCad' $saved.status
    Write-Host "     $($saved.message)"
    Tidy 'open'
}
$cases['a part with changes of one''s own'] = {
    $path = "$work\$bolts\$boltName"
    Helper 'check-out', '--', $path | Out-Null
    $saved = Save (Build $bolt) "$work\$bolts" -Overwrite
    Same 'checked out with nothing done to it, it may be replaced' 'Saved' $saved.status
    [FastLibTest.Sw]::CloseAll($sw)
    $version = (In-Vault "$bolts\$boltName").latest_version
    Helper 'check-out', '--', $path | Out-Null
    [IO.File]::WriteAllText($path, 'my own work')
    $saved = Save (Build $bolt) "$work\$bolts" -Overwrite
    Same 'with changes it is left alone' 'ReadOnly' $saved.status
    Write-Host "     $($saved.message)"
    $plan = Api '/batch/plan' @{ batch = @{ template = $bolt; fromSize = 'M10'; toSize = 'M10' }; folder = "$work\$bolts" }
    Like 'and the plan says so' "*$boltName is checked out to you here, with changes*" "$($plan.vault.plan.refusedList)"
    Same 'nothing happened to it' "my own work $version True" "$([IO.File]::ReadAllText($path)) $((In-Vault "$bolts\$boltName").latest_version) $((Helper 'status', $path).held_here)"
    Helper 'undo-check-out', '--', $path | Out-Null
    Remove-Copy $path
    Helper 'open', '--', $boltName | Out-Null
    Tidy 'own changes'
}
$cases['a batch'] = {
    $nut = @{ typeId = 'iso4032'; size = 'M6'; grade = '8' }
    $names = @{}
    foreach ($size in 'M5', 'M6', 'M8') {
        $nut.size = $size
        $part = Build $nut
        $names[$size] = $part.fileName
        Same "$size first" 'Saved' (Save $part "$work\$nuts").status
    }
    [FastLibTest.Sw]::CloseAll($sw)
    & "$built\pdm.exe" --user tester check --initials TT $names.M6 | Out-Null
    & "$built\pdm.exe" --user tester approve --initials TT $names.M6 | Out-Null
    & "$built\pdm.exe" --user tester release $names.M6 | Out-Null
    Same 'M6 is released' 'Released' (In-Vault "$nuts\$($names.M6)").state_name
    Other { $got = Helper 'open', '--', $names.M8; Helper 'check-out', '--', $got.path | Out-Null }

    $batch = @{ template = $nut; fromSize = 'M5'; toSize = 'M10' }
    $plan = Api '/batch/plan' @{ batch = $batch; folder = "$work\$nuts" }
    Write-Host "     $($plan | ConvertTo-Json -Depth 6 -Compress)"
    $done = Batch '/batch/start' @{ batch = $batch; folder = "$work\$nuts"; replaceExisting = $false }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'without replacing: the rest are made' "$($done.total - 3) 3 0" "$($done.counts.created) $($done.counts.skipped) $($done.counts.failed)"
    $done = Batch '/batch/start' @{ batch = $batch; folder = "$work\$nuts"; replaceExisting = $true }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'replacing: all but two, which are left alone' "$($done.total - 2) 2 0" "$($done.counts.replaced) $($done.counts.readOnly) $($done.counts.failed)"
    Same 'the released one is as it was' 'Released' (In-Vault "$nuts\$($names.M6)").state_name
    Same 'the other person still has theirs' 'other' (In-Vault "$nuts\$($names.M8)").checkout.user
    Sound 'the one that was there' $nuts $names.M5 2
    Sound 'a new one' $nuts 'NT_M10x1.5_8_H.SLDPRT' 2

    # The same three, one at a time
    foreach ($size in 'M6', 'M8') {
        $nut.size = $size
        $saved = Save (Build $nut) "$work\$nuts" -Overwrite
        Same "$size by itself is left alone too" 'ReadOnly' $saved.status
        Write-Host "     $($saved.message)"
        [FastLibTest.Sw]::CloseAll($sw)
    }
    # In the vault, but not on this computer
    $file = Get-Item "$work\$nuts\$($names.M5)"; $file.IsReadOnly = $false; $file.Delete()
    $nut.size = 'M5'
    $part = Build $nut
    Same 'one that was never downloaded: asks' 'Exists' (Save $part "$work\$nuts").status
    Same 'and is replaced' 'Saved' (Save $part "$work\$nuts" -Overwrite).status
    Sound 'never downloaded' $nuts $names.M5 3
    Tidy 'batch'
}
$cases['a bearing'] = {
    $part = Build @{ supplier = 'skf'; typeId = 'deep-groove'; series = '62'; boreCode = 4 } 'bearings'
    $saved = Save $part (Api '/settings').tabFolders.bearings -Bearing
    Write-Host "     $($saved.message)"
    Same 'saved' 'Saved' $saved.status
    Sound 'bearing' 'Hardware\Bearings' $part.fileName
    Tidy 'bearing'
}
$cases['a weldment profile'] = {
    $part = Build @{ typeKey = 'AU_CHS'; size = '26.9 x 2.0' } 'profiles'
    $body = @{ documentTitle = $part.document; folder = (Api '/settings').tabFolders.profiles; overwrite = $false; test = $true; checkIn = $true }
    $saved = Api '/profiles/save' $body
    Write-Host "     $($saved | ConvertTo-Json -Depth 5 -Compress)"
    Same 'saved' 'Saved' $saved.status
    Check 'it works as a structural member' $saved.test.pass "$($saved.test)"
    Sound 'profile' "Hardware\Weldments\$($part.subFolder)" $part.fileName
    Tidy 'profile'
}
$cases['the same section in two standards'] = {
    $part = Build @{ typeKey = 'EU_CHS'; size = '26.9 x 2.0' } 'profiles'
    Same 'its own name' '26.9x2.0_CHS_EN10219.SLDLFP' $part.fileName
    $saved = Api '/profiles/save' @{ documentTitle = $part.document; folder = (Api '/settings').tabFolders.profiles; overwrite = $false; test = $true; checkIn = $true }
    Same 'saved too' 'Saved' $saved.status
    Check 'it works as a structural member' $saved.test.pass "$($saved.test)"
    Sound 'EN profile' 'Hardware\Weldments\EN\CHS' $part.fileName
    Same 'the other one is still there' 'Hardware/Weldments/AS-NZS/CHS' (In-Vault 'Hardware\Weldments\AS-NZS\CHS\26.9x2.0_CHS_AS-NZS1163.SLDLFP').folder
    Tidy 'two standards'
}
$cases['profiles in a batch'] = {
    $done = Batch '/profiles/batch/start' @{ batch = @{ typeKey = 'AU_EA'; testMembers = $true }; folder = (Api '/settings').tabFolders.profiles; replaceExisting = $false } -Most 3
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Check 'made, and they work as members' ($done.counts.created -ge 3 -and $done.counts.failed -eq 0)
    Tidy 'profile batch'
}
$cases['the server is gone'] = {
    $long = $bolt.Clone(); $long.length = 70
    $part = Build $long
    Stop-Server
    try {
        $saved = Save $part "$work\$bolts"
        Same 'not saved' 'Failed' $saved.status
        Write-Host "     $($saved.message)"
        Check 'and no file is left' (-not (Test-Path "$work\$bolts\$($part.fileName)"))
        $plan = Api '/batch/plan' @{ batch = @{ template = @{ typeId = 'iso4032'; size = 'M5' }; fromSize = 'M5'; toSize = 'M6' }; folder = "$work\$bolts" }
        Like 'the plan says so' "*can't be reached*" $plan.vault.problem
    }
    finally { Start-Server }
    $saved = Save $part "$work\$bolts"
    Same 'saved once it is back' 'Saved' $saved.status
    Sound 'after it was back' $bolts $part.fileName
    Tidy 'gone'
}
$cases['the server goes away halfway'] = {
    $long = $bolt.Clone(); $long.length = 80
    $part = Build $long
    Halfway { $script:saved = Save $part "$work\$bolts" }
    Same 'saved, but not checked in' 'Saved True' "$($saved.status) $($saved.checkInFailed)"
    Write-Host "     $($saved | ConvertTo-Json -Compress)"
    # As the page does: the document has its file's name now
    $again = Api '/cad/save' @{ documentTitle = $saved.documentTitle; folder = "$work\$bolts"; fileName = $part.fileName; overwrite = $true; checkIn = $true }
    Same 'the same button again checks it in' 'Saved False' "$($again.status) $($again.checkInFailed)"
    Write-Host "     $($again | ConvertTo-Json -Compress)"
    Sound 'second try' $bolts $part.fileName

    $part = Build $long
    Halfway { $script:saved = Save $part "$work\$bolts" -Overwrite }
    Same 'a replacement stays checked out' 'True True' "$($saved.checkInFailed) $((Helper 'status', "$work\$bolts\$($part.fileName)").held_here)"
    Write-Host "     $($saved | ConvertTo-Json -Compress)"
    $again = Api '/cad/save' @{ documentTitle = $saved.documentTitle; folder = "$work\$bolts"; fileName = $part.fileName; overwrite = $true; checkIn = $true }
    Write-Host "     $($again | ConvertTo-Json -Compress)"
    Sound 'second try of a replacement' $bolts $part.fileName 2
    Tidy 'halfway'
}
$cases['a batch when the server goes away'] = {
    $washers = @{ template = @{ typeId = 'iso7089'; size = 'M5' }; fromSize = 'M5'; toSize = 'M8' }
    Halfway { $script:done = Batch '/batch/start' @{ batch = $washers; folder = "$work\$nuts"; replaceExisting = $false } }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'nothing is made' '0' $done.counts.created
    Same 'and no file is left' 0 @(Get-ChildItem "$work\$nuts" -Filter 'FW_*').Count
    $done = Batch '/batch/start' @{ batch = $washers; folder = "$work\$nuts"; replaceExisting = $false }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'run again: all are made' "$($done.total)" $done.counts.created
    Tidy 'batch halfway'
}
$cases['the data card'] = {
    $missing = @((Api '/pdm/card').lines | Where-Object { -not $_.variable } | ForEach-Object property)
    Same 'what only the file has' 'Standard Size Grade Thread Designation Supplier' "$missing"
    $lines = (Api '/pdm/card' @{}).lines
    Same 'after adding them nothing is missing' 0 @($lines | Where-Object { -not $_.variable }).Count
    $long = $bolt.Clone(); $long.length = 90
    $part = Build $long
    Same 'saved' 'Saved' (Save $part "$work\$bolts").status
    $card = (Helper 'status', "$work\$bolts\$($part.fileName)").card.fields
    Same 'and the next part fills them' 'ISO 4014 8.8' "$($card.Standard) $($card.Grade)"
    Tidy 'card'
}
function Folders { "$([FastLibTest.Sw]::Folders($sw, $false)) | $([FastLibTest.Sw]::Folders($sw, $true))" }
$cases['the library in SOLIDWORKS'] = {
    $as = Folders
    Write-Host "     $as"
    $state = Api '/library'
    Same 'not used before it is asked for' "False $as" "$($state.applied) $(($state.locations | ForEach-Object { $_.current -join ';' }) -join ' | ')"
    $outside = @($state.locations.outside | Where-Object keep).path
    $state = Api '/library/apply' @{}
    $state.notes | ForEach-Object { Write-Host "     $_" }
    $lists = Folders
    Same 'the vault comes first, and only what somebody added stays' ((@("$work\Hardware") + @($state.locations[0].outside | Where-Object keep).path | Where-Object { $_ }) -join ';') $lists.Split('|')[0].Trim()
    Like 'the profiles too' "$work\Hardware\Weldments*" $lists.Split('|')[1].Trim()
    Check 'nothing of SOLIDWORKS'' own' ($lists -notlike '*ProgramData*') $lists
    Same 'every tab has a folder' 6 @(Get-ChildItem "$work\Hardware" -Directory | Where-Object Name -ne 'Fasteners').Count

    # One that is unticked and one that is ticked
    $own = @($state.locations[0].outside | Where-Object origin -eq 'Cad')[0].path
    $state = Api '/library/apply' @{ keep = @{ 'design-library' = @($own); 'weldment-profiles' = @() } }
    Same 'only what is ticked stays' "$work\Hardware;$own | $work\Hardware\Weldments" (Folders)

    Check 'SOLIDWORKS shows its Design Library' ([FastLibTest.Sw]::ShowLibrary($sw))
    Same 'an assembly uses the vault''s bolt' "$work\$bolts\$boltName" ([FastLibTest.Sw]::Insert($sw, "$work\$bolts\$boltName"))

    # Switched off: the lists and nothing else go back
    $off = Api '/settings/pdm' @{ enabled = $false; system = 'pdmlite' }
    $off.notes | ForEach-Object { Write-Host "     $_" }
    Same 'switching PDMLite off puts the lists back' $as (Folders)
    Same 'and nothing is left to put back' $false (Api '/library').applied
    Api '/settings/pdm' @{ enabled = $true; system = 'pdmlite' } | Out-Null
    Api '/library/apply' @{} | Out-Null
    Like 'on again' "$work\Hardware*" (Folders)
    Api '/library/revert' @{} | Out-Null
    Same 'and Put back does the same' $as (Folders)
    [FastLibTest.Sw]::CloseAll($sw)
    Tidy 'library'
}
$cases['files that are not downloaded'] = {
    $nut = "$work\$nuts\NT_M10x1.5_8_H.SLDPRT"
    $away = Get-ChildItem "$work\$nuts" -Filter 'NT_*' | Where-Object FullName -ne $nut | Select-Object -First 1 -ExpandProperty FullName
    $profile = "$work\Hardware\Weldments\EN\CHS\26.9x2.0_CHS_EN10219.SLDLFP"
    $all = $nut, $away, $profile
    $all | ForEach-Object { Remove-Copy $_ }
    Start-Explorer
    for ($i = 0; $i -lt 60 -and @($all | Where-Object { Online-Only $_ }).Count -lt 3; $i++) { Start-Sleep 1 }
    Same 'they are listed without their content' 'True True True' "$($all | ForEach-Object { Online-Only $_ })"
    Check 'and read-only' (-not @($all | Where-Object { -not (Get-Item $_).IsReadOnly }))

    Api '/library/apply' @{} | Out-Null
    [FastLibTest.Sw]::ShowLibrary($sw) | Out-Null
    Start-Sleep 5
    Same 'the Design Library downloads nothing by showing them' 'True True True' "$($all | ForEach-Object { Online-Only $_ })"
    $plan = Api '/batch/plan' @{ batch = @{ template = @{ typeId = 'iso4032'; size = 'M10'; grade = '8' }; fromSize = 'M10'; toSize = 'M10' }; folder = "$work\$nuts" }
    Same 'FastLib counts it as there' '0 1' "$($plan.folder.new) $($plan.folder.replaceable)"

    Same 'dragged into an assembly it is downloaded and used from the vault' $nut ([FastLibTest.Sw]::Insert($sw, $nut))
    Check 'its content is here now' (-not (Online-Only $nut))
    $volume = [FastLibTest.Sw]::Member($sw, $profile)
    Check 'a structural member of a profile that was not downloaded' ([Math]::Abs($volume - 15645) -lt 60) "$volume mm3"
    Check 'its content is here too' (-not (Online-Only $profile))

    # Without PDMLite's program in the background there is nobody to download it
    $script:explorer | Stop-Process -Force; $script:explorer.WaitForExit()
    $said = [FastLibTest.Sw]::Insert($sw, $away)
    Write-Host "     Without PDMLite running: $said"
    Like 'then SOLIDWORKS can''t open it' 'error*' $said
    [FastLibTest.Sw]::CloseAll($sw)
    Api '/library/revert' @{} | Out-Null
}
