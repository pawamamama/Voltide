$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (-not (Test-Path (Join-Path $root 'build.ps1'))) {
    throw 'Run from D:\claudework\Voltide'
}
$files = @(
    'src\Providers\DeluxProvider.cs',
    'src\UI\CardRenderer.cs',
    'src\UI\MainForm.cs',
    'src\UI\TrayApp.cs'
)
$encoding = New-Object System.Text.UTF8Encoding($false)
foreach ($name in $files) {
    $path = Join-Path $root $name
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $added = & git diff --unified=0 -- $name | Where-Object { $_.StartsWith('+') -and -not $_.StartsWith('+++') } | ForEach-Object { $_.Substring(1) }
    $text = [System.Text.Encoding]::UTF8.GetString($bytes)
    foreach ($line in $added) {
        $crlf = $line + "`r`n"
        $lf = $line + "`n"
        $text = $text.Replace($crlf, $lf)
    }
    [System.IO.File]::WriteAllText($path, $text, $encoding)
    Write-Output ("normalized_added_lines=" + $name)
}
