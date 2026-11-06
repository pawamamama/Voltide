param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^N-[A-G]$')]
    [string]$State,
    [string]$AssemblyPath = '.\Voltide-Test.exe'
)

# 只读证据探针：只枚举系统已暴露的 PnP/HID 接口，并发送 Voltide 现有的
# 0x04/0x05 查询命令读取原始回复；不写入设备配置，不修改任何源码。
$ErrorActionPreference = 'Continue'

function Write-Line([string]$text) {
    [Console]::Out.WriteLine($text)
}

function Hex([byte[]]$bytes) {
    if ($null -eq $bytes) { return '' }
    return ([BitConverter]::ToString($bytes)).Replace('-', ' ')
}

function Build-Frame([byte]$cmd, [int]$offset, [byte]$len) {
    $frame = New-Object byte[] 65
    $frame[0] = 0x00
    $frame[1] = 0x55
    $frame[2] = $cmd
    $frame[3] = 0x00
    $frame[5] = $len
    $frame[6] = [byte]($offset -band 0xFF)
    $frame[7] = [byte](($offset -shr 8) -band 0xFF)
    $frame[8] = 0x00

    $sum = 0
    for ($i = 5; $i -lt 65; $i++) {
        $sum = [byte](($sum + $frame[$i]) -band 0xFF)
    }
    $frame[4] = $sum
    return ,$frame
}

function Read-Reply($session, [byte]$cmd) {
    # 与 NuphyProvider 相同：只接受 reply[1] 为 AA/55 且 reply[2] 回显命令的帧。
    for ($i = 0; $i -lt 6; $i++) {
        $reply = $session.Read(50)
        if ($null -eq $reply -or $reply.Length -le 9) { continue }
        if (($reply[1] -eq 0xAA -or $reply[1] -eq 0x55) -and $reply[2] -eq $cmd) {
            return ,$reply
        }
    }
    return $null
}

function Query-Raw($session, [byte]$cmd, [int]$offset, [byte]$len, [string]$label) {
    # 先清空上一次查询可能残留的输入报告；这里只有读取，不注入配置数据。
    $session.Flush(20)
    $frame = Build-Frame $cmd $offset $len
    $writeOk = $session.Write($frame, 500)
    $fallbackOk = $false
    if (-not $writeOk) { $fallbackOk = $session.SetOutputReport($frame) }

    Write-Line ('QUERY label={0} cmd=0x{1:X2} offset={2} len={3} write={4} setOutputReport={5}' -f
        $label, $cmd, $offset, $len, $writeOk, $fallbackOk)
    Write-Line ('REQUEST_HEX {0}' -f (Hex $frame))

    if (-not $writeOk -and -not $fallbackOk) {
        Write-Line 'RESPONSE NO_WRITE'
        return $null
    }

    $reply = Read-Reply $session $cmd
    if ($null -eq $reply) {
        Write-Line 'RESPONSE NO_REPLY'
        return $null
    }

    Write-Line ('RESPONSE_LEN {0}' -f $reply.Length)
    Write-Line ('RESPONSE_HEX {0}' -f (Hex $reply))

    if ($reply.Length -gt 9) {
        $payload = New-Object byte[] ($reply.Length - 9)
        [Array]::Copy($reply, 9, $payload, 0, $payload.Length)
        $requestedLen = [Math]::Min([int]$len, $payload.Length)
        $requested = New-Object byte[] $requestedLen
        [Array]::Copy($payload, 0, $requested, 0, $requestedLen)
        $nonzero = 0
        foreach ($b in $requested) { if ($b -ne 0) { $nonzero++ } }

        Write-Line ('FULL_PAYLOAD_LEN {0}' -f $payload.Length)
        Write-Line ('FULL_PAYLOAD_HEX {0}' -f (Hex $payload))
        Write-Line ('REQUESTED_PAYLOAD_LEN {0}' -f $requestedLen)
        Write-Line ('REQUESTED_PAYLOAD_HEX {0}' -f (Hex $requested))
        Write-Line ('REQUESTED_PAYLOAD_NONZERO_BYTES {0}' -f $nonzero)
    }
    return ,$reply
}

Write-Line "PROBE_BEGIN state=$State"
Write-Line ('PROBE_TIME_UTC {0}' -f (Get-Date).ToUniversalTime().ToString('o'))
Write-Line ('PWD {0}' -f (Get-Location).Path)

$assemblyFull = (Resolve-Path -LiteralPath $AssemblyPath).Path
Write-Line ("ASSEMBLY $assemblyFull")
try {
    $asm = [Reflection.Assembly]::LoadFrom($assemblyFull)
    Write-Line ("ASSEMBLY_FULLNAME {0}" -f $asm.FullName)
} catch {
    Write-Line ("ASSEMBLY_LOAD_ERROR {0}" -f $_.Exception.Message)
    Write-Line 'PROBE_END'
    exit 1
}

# Windows PnP 枚举：分别记录当前存在与全部匹配项，供休眠/断开态对照。
$pnpFilter = {
    $_.FriendlyName -match 'Node 75|NuPhy|19F5' -or
    $_.InstanceId -match 'VID_19F5|19F5|Node75|NUPHY'
}
try {
    Write-Line 'PNP_PRESENT_BEGIN'
    $present = @(Get-PnpDevice -PresentOnly | Where-Object $pnpFilter)
    foreach ($d in $present) {
        Write-Line ('PNP present=yes status={0} class={1} friendly={2} instanceId={3}' -f
            $d.Status, $d.Class, $d.FriendlyName, $d.InstanceId)
    }
    Write-Line ('PNP_PRESENT_COUNT {0}' -f $present.Count)
    Write-Line 'PNP_PRESENT_END'

    Write-Line 'PNP_ALL_BEGIN'
    $all = @(Get-PnpDevice | Where-Object $pnpFilter)
    foreach ($d in $all) {
        Write-Line ('PNP present=unknown status={0} class={1} friendly={2} instanceId={3}' -f
            $d.Status, $d.Class, $d.FriendlyName, $d.InstanceId)
    }
    Write-Line ('PNP_ALL_COUNT {0}' -f $all.Count)
    Write-Line 'PNP_ALL_END'
} catch {
    Write-Line ("PNP_ERROR {0}" -f $_.Exception.Message)
}

# 复用 Voltide-Test.exe 中已编译的 HidNative，避免另写一套 HID 枚举代码。
try {
    Write-Line 'HID_NATIVE_BEGIN'
    $catalog = [Voltide.Interop.HidNative]::Enumerate()
    $nuphy = @($catalog | Where-Object {
        $_.VendorId -eq 0x19F5 -or $_.Path -match 'vid_19f5|nuphy'
    })
    foreach ($h in $nuphy) {
        Write-Line ('HID vidpid={0:X4}:{1:X4} usagePage=0x{2:X4} usage=0x{3:X4} in={4} out={5} feature={6} product={7} manufacturer={8} path={9}' -f
            $h.VendorId, $h.ProductId, $h.UsagePage, $h.Usage,
            $h.InputReportLength, $h.OutputReportLength, $h.FeatureReportLength,
            $h.ProductName, $h.Manufacturer, $h.Path)
    }
    Write-Line ('HID_NUPHY_COUNT {0}' -f $nuphy.Count)
    Write-Line 'HID_NATIVE_END'

    $candidates = @($nuphy | Where-Object {
        $_.InputReportLength -eq 65 -and $_.OutputReportLength -eq 65
    })
    Write-Line ('HID_65_CANDIDATES {0}' -f $candidates.Count)

    foreach ($h in $candidates) {
        Write-Line ("HID_SESSION_BEGIN path={0}" -f $h.Path)
        $session = $null
        try {
            $session = [Voltide.Interop.HidSession]::new($h.Path, 65, 65)
            $session.Flush(30)

            $modeReply = Query-Raw $session 0x04 0 16 'mode'
            if ($null -ne $modeReply -and $modeReply.Length -gt 9) {
                Write-Line ('MODE_BYTE_AT_9 {0}' -f $modeReply[9])
            } else {
                Write-Line 'MODE_BYTE_AT_9 NA'
            }

            # 读取现有 profile*64 布局下的四个候选块，仅记录原始字节，不据此改常量。
            for ($profile = 0; $profile -lt 4; $profile++) {
                $base = $profile * 64
                Query-Raw $session 0x05 $base 56 ("profile{0}_block0_56" -f $profile) | Out-Null
                Query-Raw $session 0x05 ($base + 56) 8 ("profile{0}_block1_8" -f $profile) | Out-Null
                Query-Raw $session 0x05 ($base + 32) 1 ("profile{0}_battery_1" -f $profile) | Out-Null
            }
        } catch {
            Write-Line ("HID_SESSION_ERROR {0}" -f $_.Exception.Message)
        } finally {
            if ($null -ne $session) {
                try { $session.Dispose() } catch { }
            }
        }
        Write-Line 'HID_SESSION_END'
    }
} catch {
    Write-Line ("HID_NATIVE_ERROR {0}" -f $_.Exception.Message)
}

Write-Line 'PROBE_END'
exit 0
