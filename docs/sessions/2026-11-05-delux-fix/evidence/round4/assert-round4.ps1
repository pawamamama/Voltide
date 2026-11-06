$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Get-Location).Path
$provider = Get-Content (Join-Path $root 'src\Providers\DeluxProvider.cs') -Raw -Encoding UTF8
$main = Get-Content (Join-Path $root 'src\UI\MainForm.cs') -Raw -Encoding UTF8

function ParseDelux([string]$name) {
    $path = Join-Path $dir ($name + '.txt')
    if (-not (Test-Path $path)) { return @() }
    $lines = Get-Content $path
    $blocks = New-Object System.Collections.Generic.List[hashtable]
    $cur = $null
    foreach ($line in $lines) {
        if ($line -match '^name\s+: Delux M700 Pro\+') { $cur = @{ name = 'Delux M700 Pro+' }; continue }
        if ($cur -ne $null -and $line -match '^-{10,}') { $blocks.Add($cur); $cur = $null; continue }
        if ($cur -ne $null -and $line -match '^(vid/pid|online|sleeping|percent|charging|chgKnown|detail|raw|error)\s*:\s*(.*)$') { $cur[$matches[1]] = $matches[2].Trim() }
    }
    if ($cur -ne $null) { $blocks.Add($cur) }
    return $blocks
}

$checks = @()
function Add([string]$name, [bool]$pass) { $script:checks += @{ name = $name; pass = $pass } }

$build = Get-Content (Join-Path $dir 'build-final.txt')
Add 'final build EXIT=0 both outputs' ((($build | Select-String '^EXIT=0$') -ne $null) -and (($build | Select-String '^GUI  ->') -ne $null) -and (($build | Select-String '^Test ->') -ne $null))
Add 'bounded reread exists' ($provider -match 'ReadAgainForLinkEvidence' -and $provider -match 'LinkEvidenceAttempts')
Add 'no stale heuristic restored' (-not ($provider -match 'StaleAfterMs|SystemIdleLimitMs|GetLastInputInfo'))
Add 'wired merge still Delux-only' ($main -match 'IsDeluxWiredCharging' -and $main -match 'Brand == "Delux"' -and $main -match 'Model == "M700 Pro\+"')

$a = ParseDelux 'final-A-retry'
$r1 = ParseDelux 'final-R1'
$r2 = ParseDelux 'final-R2'
$r3 = ParseDelux 'final-R3'
$r4 = ParseDelux 'final-R4-delay5m'

if ($a.Count -gt 0) {
    $w = @($a | Where-Object { $_.'vid/pid' -match '228A' })[0]
    Add 'A no-FF evidence insufficient' ($w.online -eq 'False' -and $w.sleeping -eq 'True' -and $w.percent -eq 'null' -and $w.charging -eq 'False' -and $w.error -match '证据不足')
} else { Add 'final A exists' $false }
if ($r1.Count -gt 0) {
    $w = @($r1 | Where-Object { $_.'vid/pid' -match '228A' })[0]
    Add 'R1 no cached percent' ($w.online -eq 'False' -and $w.percent -eq 'null' -and $w.charging -eq 'False')
} else { Add 'final R1 exists' $false }
if ($r2.Count -gt 0) {
    Add 'R2 wired charging present' (@($r2 | Where-Object { $_.'vid/pid' -match '2289' -and $_.online -eq 'True' -and $_.charging -eq 'True' -and $_.percent -eq 'null' }).Count -eq 1)
    Add 'R2 wireless no cached percent' (@($r2 | Where-Object { $_.'vid/pid' -match '228A' -and $_.percent -ne 'null' }).Count -eq 0)
} else { Add 'final R2 exists' $false }
if ($r3.Count -gt 0) {
    Add 'R3 only wired' (@($r3 | Where-Object { $_.'vid/pid' -match '2289' -and $_.charging -eq 'True' -and $_.percent -eq 'null' }).Count -eq 1 -and @($r3 | Where-Object { $_.'vid/pid' -match '228A' }).Count -eq 0)
} else { Add 'final R3 exists' $false }
if ($r4.Count -gt 0) {
    $w = @($r4 | Where-Object { $_.'vid/pid' -match '228A' })[0]
    Add 'R4 no cached percent' ($w.online -eq 'False' -and $w.percent -eq 'null' -and $w.error -match '证据不足')
} else { Add 'final R4 exists' $false }

foreach ($check in $checks) {
    $result = 'FAIL'
    if ($check.pass) { $result = 'PASS' }
    Write-Output ("{0}: {1}" -f $check.name, $result)
}
$failed = @($checks | Where-Object { -not $_.pass })
Write-Output ("TOTAL={0} PASS={1} FAIL={2}" -f $checks.Count, ($checks.Count - $failed.Count), $failed.Count)
if ($failed.Count -gt 0) { Write-Output 'ASSERT=FAIL'; exit 1 }
Write-Output 'ASSERT=PASS'
