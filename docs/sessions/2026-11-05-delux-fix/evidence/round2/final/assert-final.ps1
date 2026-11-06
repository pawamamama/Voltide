$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Get-Location).Path
$providerPath = Join-Path $root 'src\Providers\DeluxProvider.cs'
$cardPath = Join-Path $root 'src\UI\CardRenderer.cs'
$mainPath = Join-Path $root 'src\UI\MainForm.cs'
$trayPath = Join-Path $root 'src\UI\TrayApp.cs'
$provider = Get-Content $providerPath -Raw -Encoding UTF8
$card = Get-Content $cardPath -Raw -Encoding UTF8
$main = Get-Content $mainPath -Raw -Encoding UTF8
$tray = Get-Content $trayPath -Raw -Encoding UTF8

function ReadState([string]$name) {
    $path = Join-Path $dir ($name + '.txt')
    if (-not (Test-Path $path)) { return $null }
    $lines = Get-Content $path
    $block = @()
    $found = $false
    foreach ($line in $lines) {
        if ($line -match '^name\s+: Delux M700 Pro\+') { $found = $true; continue }
        if ($found) {
            if ($line -match '^-{10,}') { break }
            $block += $line
        }
    }
    if (-not $found) { return @{ delux = $false; exit = (($lines | Select-String '^EXIT=0$') -ne $null) } }
    $value = @{}
    foreach ($line in $block) {
        if ($line -match '^(vid/pid|online|sleeping|percent|charging|chgKnown|detail|raw|error)\s*:\s*(.*)$') { $value[$matches[1]] = $matches[2].Trim() }
    }
    $value.delux = $true
    $value.exit = (($lines | Select-String '^EXIT=0$') -ne $null)
    return $value
}

function ByteAt([string]$raw, [int]$index) {
    $tokens = @($raw -split '\s+' | Where-Object { $_ -match '^[0-9A-Fa-f]{2}$' })
    if ($tokens.Count -le $index) { return $null }
    return [Convert]::ToInt32($tokens[$index], 16)
}

$checks = @()
function Add([string]$name, [bool]$pass) { $script:checks += @{ name = $name; pass = $pass } }

$a = ReadState 'A'
$b = ReadState 'B'
$c = ReadState 'C'
$d = ReadState 'D'
$sleep = ReadState 'E-sleep'
$disconnect = ReadState 'E-disconnect'
$unreadable = ReadState 'E-unreadable'
$build = Get-Content (Join-Path $dir 'build-final.txt')

Add 'final build EXIT=0 and both outputs' ((($build | Select-String '^EXIT=0$') -ne $null) -and (($build | Select-String '^GUI  ->') -ne $null) -and (($build | Select-String '^Test ->') -ne $null))
Add 'provider removes StaleAfterMs' (-not ($provider -match 'StaleAfterMs'))
Add 'provider removes SystemIdleLimitMs' (-not ($provider -match 'SystemIdleLimitMs'))
Add 'provider removes GetLastInputInfo' (-not ($provider -match 'GetLastInputInfo'))
Add 'provider uses linkDown evidence' ($provider -match 'linkDown')
Add 'provider keeps linkUp unreadable online' ($provider -match 'linkUp' -and $provider -match '本轮电量不可读')
Add 'UI isolates Delux unreadable cards' ($card -match 'IsDeluxM700' -and $card -match 'deluxUnreadable')
Add 'panel and tray exclude undecided deletes' ($main -match '证据不足' -and $tray -match '证据不足')
Add 'panel removes disconnected Delux card' ($main -match 'IsDeluxDisconnected' -and $main -match 'Remove\(a.Id\)')
Add 'tray removes disconnected Delux card' ($tray -match 'IsDeluxDisconnected')

if ($a) {
    $pct = if ($a.percent -match '^(\d+)%$') { [int]$matches[1] } else { $null }
    Add 'final A online / not charging / 2.4G' ($a.delux -and $a.exit -and $a.online -eq 'True' -and $a.charging -eq 'False' -and $a.detail -eq '2.4G' -and $a.error -eq '')
    Add 'final A percent equals raw byte 8' ($pct -ne $null -and (ByteAt $a.raw 8) -eq $pct)
} else { Add 'final A output exists' $false }

if ($b) {
    $pct = if ($b.percent -match '^(\d+)%$') { [int]$matches[1] } else { $null }
    Add 'final B online / charging / 2.4G' ($b.delux -and $b.exit -and $b.online -eq 'True' -and $b.charging -eq 'True' -and $b.detail -eq '2.4G')
    Add 'final B percent equals raw byte 8' ($pct -ne $null -and (ByteAt $b.raw 8) -eq $pct)
} else { Add 'final B output exists' $false }

if ($c) {
    $pct = if ($c.percent -match '^(\d+)%$') { [int]$matches[1] } else { $null }
    Add 'final C online / not charging / 2.4G' ($c.delux -and $c.exit -and $c.online -eq 'True' -and $c.charging -eq 'False' -and $c.detail -eq '2.4G')
    Add 'final C percent equals raw byte 8' ($pct -ne $null -and (ByteAt $c.raw 8) -eq $pct)
} else { Add 'final C output exists' $false }

if ($d) {
    Add 'final D wired / null percent / charging' ($d.delux -and $d.exit -and $d.'vid/pid' -match '2289' -and $d.online -eq 'True' -and $d.percent -eq 'null' -and $d.charging -eq 'True' -and $d.detail -match 'USB 有线')
} else { Add 'final D output exists' $false }

if ($sleep) {
    Add 'final E-sleep grey / null percent / sleeping' ($sleep.delux -and $sleep.exit -and $sleep.online -eq 'False' -and $sleep.sleeping -eq 'True' -and $sleep.percent -eq 'null' -and $sleep.raw -match '04 AA 00 AA 00 00 00 00 00')
} else { Add 'final E-sleep output exists' $false }

if ($disconnect) {
    Add 'final E-disconnect has no Delux card' ($disconnect.exit -and -not $disconnect.delux)
} else { Add 'final E-disconnect output exists' $false }

if ($unreadable) {
    Add 'E-unreadable remained readable (state not constructed)' ($unreadable.exit -and $unreadable.online -eq 'True' -and $unreadable.percent -ne 'null' -and $unreadable.error -eq '')
} else { Add 'final E-unreadable output exists' $false }

foreach ($check in $checks) {
    $result = 'FAIL'
    if ($check.pass) { $result = 'PASS' }
    Write-Output ("{0}: {1}" -f $check.name, $result)
}
$failed = @($checks | Where-Object { -not $_.pass })
Write-Output ("TOTAL={0} PASS={1} FAIL={2}" -f $checks.Count, ($checks.Count - $failed.Count), $failed.Count)
if ($failed.Count -gt 0) { Write-Output 'ASSERT=FAIL'; exit 1 }
Write-Output 'ASSERT=PASS'
