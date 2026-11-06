$ErrorActionPreference = 'Stop'
$lines = Get-Content '.\docs\sessions\2026-11-05-delux-fix\evidence\A-baseline.txt'
$block = @()
$found = $false
foreach ($line in $lines) {
    if ($line -match '^name\s+: Delux M700 Pro\+') { $found = $true; continue }
    if ($found) {
        if ($line -match '^-{10,}') { break }
        $block += $line
    }
}
function GetField([string]$name) {
    foreach ($line in $block) {
        if ($line -match ('^' + [regex]::Escape($name) + '\s*:\s*(.*)$')) { return $matches[1].Trim() }
    }
    return $null
}
$online = GetField 'online'
$sleeping = GetField 'sleeping'
$percent = GetField 'percent'
$charging = GetField 'charging'
$chgKnown = GetField 'chgKnown'
$detail = GetField 'detail'
$raw = GetField 'raw'
$errorText = GetField 'error'
$tokens = @($raw -split '\s+' | Where-Object { $_ -match '^[0-9A-Fa-f]{2}$' })
$byte8 = $null
if ($tokens.Count -gt 8) { $byte8 = [Convert]::ToInt32($tokens[8], 16) }
$pct = $null
if ($percent -match '^(\d+)%$') { $pct = [int]$matches[1] }
$checks = @(
    @{ name = 'online True'; pass = ($online -eq 'True') },
    @{ name = 'sleeping False'; pass = ($sleeping -eq 'False') },
    @{ name = 'percent matches raw byte 8'; pass = ($pct -ne $null -and $byte8 -ne $null -and $pct -eq $byte8) },
    @{ name = 'charging False'; pass = ($charging -eq 'False') },
    @{ name = 'chgKnown True'; pass = ($chgKnown -eq 'True') },
    @{ name = 'detail 2.4G'; pass = ($detail -eq '2.4G') },
    @{ name = 'error empty'; pass = ($errorText -eq '') },
    @{ name = 'test EXIT=0'; pass = (($lines | Select-String '^EXIT=0$') -ne $null) }
)
foreach ($check in $checks) {
    $result = 'FAIL'
    if ($check.pass) { $result = 'PASS' }
    Write-Output ("{0}: {1}" -f $check.name, $result)
}
$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) { Write-Output 'ASSERT=FAIL'; exit 1 }
Write-Output 'ASSERT=PASS'
