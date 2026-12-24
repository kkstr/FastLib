# The cases of run.ps1, in order: later ones use parts that earlier ones made.
$fasteners = 'Hardware\Fasteners'
$bolt = @{ typeId = 'iso4014'; size = 'M10'; length = 60; grade = '8.8' }

$cases['a new fastener'] = {
    $folder = (Api '/settings').outputFolder
    Same 'the folder to save in is in the vault' "$work\$fasteners" $folder
    $part = Build $bolt
    $script:boltName = $part.fileName
    Same 'nothing of that name yet' '' (Api '/pdm/find' @{ name = $part.fileName }).found
    $saved = Save $part $folder
    Same 'saved' 'Saved' $saved.status
    Like 'and checked in, with its number' '*Checked in to the vault. Part number P-*' $saved.message
    Write-Host "     $($saved.message)"
    Sound 'bolt' $fasteners $part.fileName
}
$cases['the same fastener again'] = {
    $found = (Api '/pdm/find' @{ name = $boltName }).found
    Same 'it is found' "$boltName Hardware/Fasteners In Work" "$($found.name) $($found.folder) $($found.state)"
    $number = $found.partNumber
    $part = Build $bolt
    $asked = Save $part "$work\$fasteners"
    Same 'asks before replacing' 'Exists' $asked.status
    Write-Host "     $($asked.message)"
    Same 'and has done nothing yet' '1 False' "$((In-Vault "$fasteners\$boltName").latest_version) $((Helper 'status', "$work\$fasteners\$boltName").held_here)"
    $saved = Save $part "$work\$fasteners" -Overwrite
    Same 'replaced' 'Saved' $saved.status
    Write-Host "     $($saved.message)"
    Sound 'replaced bolt' $fasteners $boltName 2
    Same 'it keeps its number' $number (In-Vault "$fasteners\$boltName").part_number

    $elsewhere = Save (Build $bolt) "$work\Hardware\Others" -Overwrite
    Like 'refused in another folder' '*already has a file called * in Hardware/Fasteners, as P-*' $elsewhere.message
    Tidy 'again'
}
$cases['opening the one that is there'] = {
    $opened = Api '/pdm/open' @{ name = $boltName }
    Same 'the vault says where it is' "$work\$fasteners\$boltName" $opened.opened
    for ($i = 0; $i -lt 60 -and [FastLibTest.Sw]::Titles($sw) -notcontains $boltName; $i++) { Start-Sleep 1 }
    Check 'and it opens in SOLIDWORKS' ([FastLibTest.Sw]::Titles($sw) -contains $boltName) "open: $([FastLibTest.Sw]::Titles($sw) -join ', ')"
    Same 'in the one that was running' 1 @(Get-Process SLDWORKS).Count
}
$cases['the part is open'] = {
    [FastLibTest.Sw]::Show($sw, "$work\$fasteners\$boltName")
    $saved = Save (Build $bolt) "$work\$fasteners" -Overwrite
    Same 'not replaced while it is open' 'OpenInCad' $saved.status
    Write-Host "     $($saved.message)"
    Tidy 'open'
}
$cases['a batch'] = {
    $nut = @{ typeId = 'iso4032'; size = 'M6'; grade = '8' }
    $names = @{}
    foreach ($size in 'M5', 'M6', 'M8') {
        $nut.size = $size
        $part = Build $nut
        $names[$size] = $part.fileName
        Same "$size first" 'Saved' (Save $part "$work\$fasteners").status
    }
    [FastLibTest.Sw]::CloseAll($sw)
    & "$built\pdm.exe" --user tester check --initials TT $names.M6 | Out-Null
    & "$built\pdm.exe" --user tester approve --initials TT $names.M6 | Out-Null
    & "$built\pdm.exe" --user tester release $names.M6 | Out-Null
    Same 'M6 is released' 'Released' (In-Vault "$fasteners\$($names.M6)").state_name
    Other { $got = Helper 'open', '--', $names.M8; Helper 'check-out', '--', $got.path | Out-Null }

    $batch = @{ template = $nut; fromSize = 'M5'; toSize = 'M10' }
    $plan = Api '/batch/plan' @{ batch = $batch; folder = "$work\$fasteners" }
    Write-Host "     $($plan | ConvertTo-Json -Depth 6 -Compress)"
    $done = Batch '/batch/start' @{ batch = $batch; folder = "$work\$fasteners"; replaceExisting = $false }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'without replacing: the rest are made' "$($done.total - 3) 3 0" "$($done.counts.created) $($done.counts.skipped) $($done.counts.failed)"
    $done = Batch '/batch/start' @{ batch = $batch; folder = "$work\$fasteners"; replaceExisting = $true }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'replacing: all but two, which are left alone' "$($done.total - 2) 2 0" "$($done.counts.replaced) $($done.counts.readOnly) $($done.counts.failed)"
    Same 'the released one is as it was' 'Released' (In-Vault "$fasteners\$($names.M6)").state_name
    Same 'the other person still has theirs' 'other' (In-Vault "$fasteners\$($names.M8)").checkout.user
    Sound 'the one that was there' $fasteners $names.M5 2
    Sound 'a new one' $fasteners 'NT_M10x1.5_8_H.SLDPRT' 2

    # The same three, one at a time
    foreach ($size in 'M6', 'M8') {
        $nut.size = $size
        $saved = Save (Build $nut) "$work\$fasteners" -Overwrite
        Same "$size by itself is left alone too" 'ReadOnly' $saved.status
        Write-Host "     $($saved.message)"
        [FastLibTest.Sw]::CloseAll($sw)
    }
    # In the vault, but not on this computer
    $file = Get-Item "$work\$fasteners\$($names.M5)"; $file.IsReadOnly = $false; $file.Delete()
    $nut.size = 'M5'
    $part = Build $nut
    Same 'one that was never downloaded: asks' 'Exists' (Save $part "$work\$fasteners").status
    Same 'and is replaced' 'Saved' (Save $part "$work\$fasteners" -Overwrite).status
    Sound 'never downloaded' $fasteners $names.M5 3
    Tidy 'batch'
}
$cases['a bearing'] = {
    $part = Build @{ supplier = 'skf'; typeId = 'deep-groove'; series = '62'; boreCode = 4 } 'bearings'
    $saved = Save $part (Api '/settings').bearingFolder -Bearing
    Write-Host "     $($saved.message)"
    Same 'saved' 'Saved' $saved.status
    Sound 'bearing' 'Hardware\Bearings' $part.fileName
    Tidy 'bearing'
}
$cases['a weldment profile'] = {
    $part = Build @{ typeKey = 'AU_CHS'; size = '26.9 x 2.0' } 'profiles'
    $body = @{ documentTitle = $part.document; folder = (Api '/settings').profileFolder; overwrite = $false; test = $true; checkIn = $true }
    $saved = Api '/profiles/save' $body
    Write-Host "     $($saved | ConvertTo-Json -Depth 5 -Compress)"
    Same 'saved' 'Saved' $saved.status
    Check 'it works as a structural member' $saved.test.pass "$($saved.test)"
    Sound 'profile' "Hardware\Weldments\$($part.subFolder)" $part.fileName
    Tidy 'profile'
}
$cases['profiles of one name'] = {
    # Two standards have this size, and a vault holds each name once
    $part = Build @{ typeKey = 'EU_CHS'; size = '26.9 x 2.0' } 'profiles'
    $saved = Api '/profiles/save' @{ documentTitle = $part.document; folder = (Api '/settings').profileFolder; overwrite = $true; test = $false; checkIn = $true }
    Same 'not saved' 'ReadOnly' $saved.status
    Write-Host "     $($saved.message)"
    Tidy 'one name'
}
$cases['profiles in a batch'] = {
    $done = Batch '/profiles/batch/start' @{ batch = @{ typeKey = 'AU_EA'; testMembers = $true }; folder = (Api '/settings').profileFolder; replaceExisting = $false } -Most 3
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Check 'made, and they work as members' ($done.counts.created -ge 3 -and $done.counts.failed -eq 0)
    Tidy 'profile batch'
}
$cases['the server is gone'] = {
    $long = $bolt.Clone(); $long.length = 70
    $part = Build $long
    Stop-Server
    try {
        $saved = Save $part "$work\$fasteners"
        Same 'not saved' 'Failed' $saved.status
        Write-Host "     $($saved.message)"
        Check 'and no file is left' (-not (Test-Path "$work\$fasteners\$($part.fileName)"))
        $plan = Api '/batch/plan' @{ batch = @{ template = @{ typeId = 'iso4032'; size = 'M5' }; fromSize = 'M5'; toSize = 'M6' }; folder = "$work\$fasteners" }
        Like 'the plan says so' "*can't be reached*" $plan.vault.problem
    }
    finally { Start-Server }
    $saved = Save $part "$work\$fasteners"
    Same 'saved once it is back' 'Saved' $saved.status
    Sound 'after it was back' $fasteners $part.fileName
    Tidy 'gone'
}
$cases['the server goes away halfway'] = {
    $long = $bolt.Clone(); $long.length = 80
    $part = Build $long
    Halfway { $script:saved = Save $part "$work\$fasteners" }
    Same 'saved, but not checked in' 'Saved True' "$($saved.status) $($saved.checkInFailed)"
    Write-Host "     $($saved | ConvertTo-Json -Compress)"
    # As the page does: the document has its file's name now
    $again = Api '/cad/save' @{ documentTitle = $saved.documentTitle; folder = "$work\$fasteners"; fileName = $part.fileName; overwrite = $true; checkIn = $true }
    Same 'the same button again checks it in' 'Saved False' "$($again.status) $($again.checkInFailed)"
    Write-Host "     $($again | ConvertTo-Json -Compress)"
    Sound 'second try' $fasteners $part.fileName

    $part = Build $long
    Halfway { $script:saved = Save $part "$work\$fasteners" -Overwrite }
    Same 'a replacement stays checked out' 'True True' "$($saved.checkInFailed) $((Helper 'status', "$work\$fasteners\$($part.fileName)").held_here)"
    Write-Host "     $($saved | ConvertTo-Json -Compress)"
    $again = Api '/cad/save' @{ documentTitle = $saved.documentTitle; folder = "$work\$fasteners"; fileName = $part.fileName; overwrite = $true; checkIn = $true }
    Write-Host "     $($again | ConvertTo-Json -Compress)"
    Sound 'second try of a replacement' $fasteners $part.fileName 2
    Tidy 'halfway'
}
$cases['a batch when the server goes away'] = {
    $washers = @{ template = @{ typeId = 'iso7089'; size = 'M5' }; fromSize = 'M5'; toSize = 'M8' }
    Halfway { $script:done = Batch '/batch/start' @{ batch = $washers; folder = "$work\$fasteners"; replaceExisting = $false } }
    Write-Host "     $($done | ConvertTo-Json -Depth 6 -Compress)"
    Same 'nothing is made' '0' $done.counts.created
    Same 'and no file is left' 0 @(Get-ChildItem "$work\$fasteners" -Filter 'FW_*').Count
    $done = Batch '/batch/start' @{ batch = $washers; folder = "$work\$fasteners"; replaceExisting = $false }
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
    Same 'saved' 'Saved' (Save $part "$work\$fasteners").status
    $card = (Helper 'status', "$work\$fasteners\$($part.fileName)").card.fields
    Same 'and the next part fills them' 'ISO 4014 8.8' "$($card.Standard) $($card.Grade)"
    Tidy 'card'
}
