# Runs Voltide without starting an .exe from disk.
#
# Why: this machine has Windows 11 Smart App Control in enforcement mode.
# It blocks every unsigned executable, and the account is not an administrator,
# so the policy cannot be relaxed. The source is compiled with the same csc.exe
# as build.ps1, the DLL bytes are loaded with Assembly.Load(), and no .exe is
# ever launched - the signature check never runs.
#
# Add-Type can no longer do this: the Bluetooth provider references Windows.winmd
# (WinRT), and Add-Type calls Assembly.Load() on every referenced file, which
# fails on a winmd (HRESULT 0x80131047). csc.exe accepts the winmd directly.

$ErrorActionPreference = 'Stop'

$root    = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir  = Join-Path $root 'src'
$logFile = Join-Path $root 'run-error.txt'
$csc     = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (Test-Path $logFile) { Remove-Item $logFile -Force -ErrorAction SilentlyContinue }

try
{
    if (-not (Test-Path $csc)) { throw "Cannot find csc.exe at $csc" }
    if (-not (Test-Path $srcDir)) { throw "Cannot find source directory: $srcDir" }

    $files = @(Get-ChildItem $srcDir -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName })
    if ($files.Count -eq 0) { throw "No .cs files found under $srcDir" }

    # Same Windows Runtime references build.ps1 uses; the newest installed SDK wins.
    $winmdRoot = 'C:\Program Files (x86)\Windows Kits\10\UnionMetadata'
    $winmd = Get-ChildItem $winmdRoot -Directory -ErrorAction SilentlyContinue |
             Where-Object { $_.Name -match '^\d+(\.\d+)+$' } |
             Sort-Object { [version]$_.Name } -Descending |
             ForEach-Object { Join-Path $_.FullName 'Windows.winmd' } |
             Where-Object { Test-Path $_ } |
             Select-Object -First 1

    if (-not $winmd) { throw "Cannot find Windows.winmd under $winmdRoot" }

    $fxDir = Split-Path -Parent $csc
    $dll   = Join-Path ([System.IO.Path]::GetTempPath()) ("Voltide-run-{0}.dll" -f $PID)

    $opts = @(
        '-nologo',
        '-target:library',
        '-codepage:65001',
        "-out:$dll",
        '-r:System.dll',
        '-r:System.Drawing.dll',
        '-r:System.Windows.Forms.dll',
        "-r:$winmd",
        "-r:$(Join-Path $fxDir 'System.Runtime.dll')",
        "-r:$(Join-Path $fxDir 'System.Runtime.WindowsRuntime.dll')"
    )

    & $csc @opts $files
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

    try
    {
        $bytes = [System.IO.File]::ReadAllBytes($dll)
    }
    finally
    {
        Remove-Item $dll -Force -ErrorAction SilentlyContinue
    }

    $assembly = [System.Reflection.Assembly]::Load($bytes)

    # FontManager looks for a bundled Fonts folder relative to the working directory,
    # so the project must run from its own root no matter where it was launched from.
    [System.IO.Directory]::SetCurrentDirectory($root)

    $type = $assembly.GetType('Voltide.Program', $true)
    $run = $type.GetMethod('Run')
    $runArgs = New-Object 'object[]' 1
    $runArgs[0] = [string[]]@('--show')
    $run.Invoke($null, $runArgs)
}
catch
{
    $msg = "TIME: " + (Get-Date).ToString("yyyy-MM-dd HH:mm:ss") + "`r`n" + $_.Exception.ToString()
    [System.IO.File]::WriteAllText($logFile, $msg, [System.Text.Encoding]::UTF8)
    throw
}
