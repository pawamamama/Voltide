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
    $text = [System.IO.File]::ReadAllText($path)
    $text = $text.Replace("`r`n", "`n")
    $text = $text.Replace("`n", "`r`n")
    [System.IO.File]::WriteAllText($path, $text, $encoding)
    Write-Output ("normalized=" + $name)
}
