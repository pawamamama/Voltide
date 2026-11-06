$ErrorActionPreference = 'Stop'
$files = @(
    'probe-delux-liveness.ps1',
    'probe-delux-channels.ps1',
    'probe-delux-sleep-transition.ps1'
)
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$failed = $false
foreach ($name in $files) {
    $path = Join-Path $dir $name
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) {
        $failed = $true
        foreach ($item in $errors) { Write-Output ("{0}: {1}" -f $name, $item.Message) }
        Write-Output ("{0}: FAIL" -f $name)
    } else {
        Write-Output ("{0}: PASS" -f $name)
    }
}
if ($failed) { Write-Output 'PARSE=FAIL'; exit 1 }
Write-Output 'PARSE=PASS'
