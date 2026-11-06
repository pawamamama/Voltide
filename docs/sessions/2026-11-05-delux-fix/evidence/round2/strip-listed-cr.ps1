$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (-not (Test-Path (Join-Path $root 'build.ps1'))) {
    throw 'Run from D:\claudework\Voltide'
}
$targets = @{
    'src\UI\CardRenderer.cs' = @(543, 591)
    'src\UI\MainForm.cs' = @(381, 418)
    'src\UI\TrayApp.cs' = @(273, 285)
}
foreach ($name in $targets.Keys) {
    $path = Join-Path $root $name
    $lines = [System.IO.File]::ReadAllLines($path)
    foreach ($lineNumber in $targets[$name]) {
        $index = $lineNumber - 1
        if ($index -lt 0 -or $index -ge $lines.Length) { throw ('line out of range: ' + $name + ':' + $lineNumber) }
        $lines[$index] = $lines[$index].TrimEnd("`r")
    }
    $text = [string]::Join("`n", $lines)
    $head = [System.IO.File]::ReadAllText($path)
    if ($head.EndsWith("`r`n")) { $text = $text + "`r`n" }
    elseif ($head.EndsWith("`n")) { $text = $text + "`n" }
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ("trimmed=" + $name)
}
