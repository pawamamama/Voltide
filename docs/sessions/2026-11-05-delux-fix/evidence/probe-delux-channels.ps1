$ErrorActionPreference = 'Stop'
$src = Get-Content '.\src\Interop\HidNative.cs' -Raw -Encoding UTF8
Add-Type -TypeDefinition $src -ReferencedAssemblies System.dll -Language CSharp
Add-Type -AssemblyName System.Core
$catalog = [Voltide.Interop.HidNative]::Enumerate()
$targets = @($catalog | Where-Object {
    $_.VendorId -eq 0x320F -and
    ($_.ProductId -eq 0x228A -or $_.ProductId -eq 0x2289) -and
    $_.UsagePage -eq 0xFF1C -and $_.Usage -eq 0x0092 -and
    $_.InputReportLength -eq 64 -and $_.OutputReportLength -eq 64 -and
    ($_.ProductName -eq $null -or $_.ProductName -eq '' -or $_.ProductName -match 'M700')
})
Write-Output ("channel_count=" + $targets.Count)
foreach ($target in $targets) {
    Write-Output ("vid_pid={0:X4}:{1:X4} product={2} path={3}" -f $target.VendorId, $target.ProductId, $target.ProductName, $target.Path)
    try {
        $session = New-Object Voltide.Interop.HidSession($target.Path, 64, 64, $false)
        $session.Flush(30)
        $cmd = New-Object byte[] 64
        $cmd[0] = 0x04
        $cmd[3] = 0x1A
        $sent = $session.Write($cmd, 400)
        if (-not $sent) { $sent = $session.SetOutputReport($cmd) }
        Write-Output ("sent=" + $sent)
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        while ($clock.ElapsedMilliseconds -lt 1500) {
            $before = $clock.ElapsedMilliseconds
            $remaining = [Math]::Max(1, 1500 - [int]$before)
            $reply = $session.Read($remaining)
            if ($null -eq $reply) { break }
            $hex = [BitConverter]::ToString($reply).Replace('-', ' ')
            $kind = 'other'
            if ($reply.Length -gt 3 -and $reply[1] -eq 0xAA -and $reply[3] -eq 0xAA) { $kind = 'link' }
            elseif ($reply.Length -gt 9 -and $reply[0] -eq 0x04 -and $reply[3] -eq 0x1A) { $kind = 'battery' }
            Write-Output ("t={0}ms len={1} kind={2} raw={3}" -f $before, $reply.Length, $kind, $hex)
        }
    } catch {
        Write-Output ("error=" + $_.Exception.Message)
        exit 1
    } finally {
        if ($null -ne $session) { $session.Dispose() }
    }
}
