$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Get-Location).Path
$provider = Get-Content (Join-Path $root 'src\Providers\DeluxProvider.cs') -Raw -Encoding UTF8
$main = Get-Content (Join-Path $root 'src\UI\MainForm.cs') -Raw -Encoding UTF8
$tray = Get-Content (Join-Path $root 'src\UI\TrayApp.cs') -Raw -Encoding UTF8

function ParseDelux([string]$name) {
    $path = Join-Path $dir ($name + '.txt')
    if (-not (Test-Path $path)) { return @() }
    $lines = Get-Content $path
    $blocks = New-Object System.Collections.Generic.List[hashtable]
    $cur = $null
    foreach ($line in $lines) {
        if ($line -match '^name\s+: Delux M700 Pro\+') {
            $cur = @{ name = 'Delux M700 Pro+' }
            continue
        }
        if ($cur -ne $null -and $line -match '^-{10,}') {
            $blocks.Add($cur)
            $cur = $null
            continue
        }
        if ($cur -ne $null -and $line -match '^(vid/pid|online|sleeping|percent|charging|chgKnown|detail|raw|error)\s*:\s*(.*)$') {
            $cur[$matches[1]] = $matches[2].Trim()
        }
    }
    if ($cur -ne $null) { $blocks.Add($cur) }
    return $blocks
}

$checks = @()
function Add([string]$name, [bool]$pass) { $script:checks += @{ name = $name; pass = $pass } }

$preR1 = ParseDelux 'pre-R1'
$preR2 = ParseDelux 'pre-R2'
$preR3 = ParseDelux 'pre-R3'
$preR4 = ParseDelux 'pre-R4'
$finalR1 = ParseDelux 'final-R1'
$finalR2 = ParseDelux 'final-R2'
$finalR3 = ParseDelux 'final-R3'
$finalR4 = ParseDelux 'final-R4'

Add 'pre-R1 exposes cached online reading' (@($preR1 | Where-Object { $_.'vid/pid' -match '228A' -and $_.online -eq 'True' -and $_.percent -ne 'null' }).Count -eq 1)
Add 'pre-R2 exposes stale wireless over wired' (@($preR2 | Where-Object { $_.'vid/pid' -match '228A' -and $_.online -eq 'True' -and $_.percent -ne 'null' }).Count -eq 1)
Add 'pre-R3 has only wired reading' (@($preR3 | Where-Object { $_.'vid/pid' -match '2289' }).Count -eq 1 -and @($preR3 | Where-Object { $_.'vid/pid' -match '228A' }).Count -eq 0)
Add 'pre-R4 exposes cached online reading' (@($preR4 | Where-Object { $_.'vid/pid' -match '228A' -and $_.online -eq 'True' -and $_.percent -ne 'null' }).Count -eq 1)
Add 'provider requires link evidence for wireless percent' ($provider -match 'linkUp' -and $provider -match '没有链路证据' -and -not ($provider -match 'StaleAfterMs'))
Add 'merge prefers wired charging for Delux' ($main -match 'IsDeluxWiredCharging')

if ($finalR1.Count -gt 0) {
    Add 'final-R1 wireless not online with cached percent' (@($finalR1 | Where-Object { $_.'vid/pid' -match '228A' -and $_.online -eq 'True' -and $_.percent -ne 'null' }).Count -eq 0)
    Add 'final-R1 no false charging' (@($finalR1 | Where-Object { $_.charging -eq 'True' }).Count -eq 0)
} else { Add 'final-R1 exists' $false }
if ($finalR2.Count -gt 0) {
    Add 'final-R2 has no stale wireless percent' (@($finalR2 | Where-Object { $_.'vid/pid' -match '228A' -and $_.percent -ne 'null' }).Count -eq 0)
    Add 'final-R2 wired charging present' (@($finalR2 | Where-Object { $_.'vid/pid' -match '2289' -and $_.online -eq 'True' -and $_.charging -eq 'True' -and $_.percent -eq 'null' }).Count -eq 1)
} else { Add 'final-R2 exists' $false }
if ($finalR3.Count -gt 0) {
    Add 'final-R3 only wired' (@($finalR3 | Where-Object { $_.'vid/pid' -match '2289' -and $_.charging -eq 'True' -and $_.percent -eq 'null' }).Count -eq 1 -and @($finalR3 | Where-Object { $_.'vid/pid' -match '228A' }).Count -eq 0)
} else { Add 'final-R3 exists' $false }
if ($finalR4.Count -gt 0) {
    Add 'final-R4 no live cached percent' (@($finalR4 | Where-Object { $_.online -eq 'True' -and $_.percent -ne 'null' }).Count -eq 0)
} else { Add 'final-R4 exists' $false }

foreach ($state in @('final-A','final-B','final-C')) {
    $blocks = ParseDelux $state
    if ($blocks.Count -eq 0) { Add ($state + ' exists') $false }
    else {
        $d = @($blocks | Where-Object { $_.'vid/pid' -match '228A' })[0]
        Add ($state + ' online 2.4G') ($d.online -eq 'True' -and $d.detail -eq '2.4G' -and $d.error -eq '')
        Add ($state + ' percent is not null') ($d.percent -ne 'null')
        if ($state -eq 'final-B') { Add 'final-B charging true' ($d.charging -eq 'True') }
        else { Add ($state + ' charging false') ($d.charging -eq 'False') }
    }
}

foreach ($check in $checks) {
    $result = 'FAIL'
    if ($check.pass) { $result = 'PASS' }
    Write-Output ("{0}: {1}" -f $check.name, $result)
}
$failed = @($checks | Where-Object { -not $_.pass })
Write-Output ("TOTAL={0} PASS={1} FAIL={2}" -f $checks.Count, ($checks.Count - $failed.Count), $failed.Count)
if ($failed.Count -gt 0) { Write-Output 'ASSERT=FAIL'; exit 1 }
Write-Output 'ASSERT=PASS'
