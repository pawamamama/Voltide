$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (-not (Test-Path (Join-Path $root 'build.ps1'))) {
    throw 'Run from D:\claudework\Voltide'
}

function ReplaceOnce([string]$path, [string]$old, [string]$new) {
    $text = [System.IO.File]::ReadAllText($path)
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $old = ($old.Replace("`r`n", "`n")).Replace("`n", $nl)
    $new = ($new.Replace("`r`n", "`n")).Replace("`n", $nl)
    if (-not $text.Contains($old)) { throw ('anchor not found in ' + $path) }
    $text = $text.Replace($old, $new)
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
}

$nl = "`r`n"
$provider = Join-Path $root 'src\Providers\DeluxProvider.cs'
ReplaceOnce $provider "using System.Runtime.InteropServices;$nl" ''

$oldHeader = @'
    /// Liveness, verified 2026-11-05 on the 2.4G receiver:
    ///   this firmware does NOT push the ~340 ms heartbeat reliably; a
    ///   long-idle dongle sends none (probe: 0 in 8 s, mouse connected). What
    ///   it does do is repeat the 0x1A frame every ~2.4 s after a query, but
    ///   ONLY while the mouse's RF link is up:
    ///
    ///     mouse on:  reply at ~1 ms, then another at ~2.4 s, ~4.8 s, ...
    ///     mouse off: a single cached reply at ~1 ms, nothing after it
    ///
    ///   The provider waits ~0.9 s for a 00 heartbeat and otherwise trusts the
    ///   0x1A reply: rejecting it would mark a connected mouse as 设备休眠中,
    ///   which is worse. There is no reliable off signal on this firmware
    ///   (probe: no heartbeat in 8 s, feature reports err 87), so a powered-off
    ///   mouse can replay its last value. As a best effort the provider also
    ///   marks the card asleep after 3 minutes with an unchanged frame AND no
    ///   system input; actively using the PC keeps it online.
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newHeader = @'
    /// Liveness, verified 2026-11-05 on the 2.4G receiver:
    ///   the 0x1A battery reply alone is not proof of a live RF link: the
    ///   dongle replays its cached value after the mouse enters deep sleep.
    ///   The same channel carries 04 AA 00 AA ... FF while the link is up and
    ///   ... 00 while the link is down. The provider only marks the card asleep
    ///   when this refresh actually sees a 00 link frame. A link-up frame or an
    ///   otherwise valid battery reply is accepted as this refresh's reading;
    ///   an empty answer without link evidence stays undecided. No elapsed-time
    ///   or system-idle heuristic is used: the product decision is evidence-based.
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldHeader $newHeader

$oldHeuristic = @'
        // A heartbeat, when this firmware sends one at all, arrives every
        // ~340 ms. One short window is enough to catch a 00 link-down frame;
        // the immediate 0x1A reply is used regardless.
        private const int BatteryWindowMs = 900;

        // This firmware has no reliable on/off signal: a powered-off mouse
        // replays its last 0x1A frame and sends no heartbeat. After this long
        // with an unchanged frame AND no user input, treat it as asleep.
        private const int StaleAfterMs = 180000;
        private const int SystemIdleLimitMs = 180000;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private static readonly object _stateLock = new object();
        private static readonly Dictionary<string, string> _lastRaw =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _lastChange =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newHeuristic = @'
        // A link frame arrives roughly every 340 ms on this firmware. The
        // window only bounds one HID read; it is not an online/sleep threshold.
        private const int BatteryWindowMs = 900;
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldHeuristic $newHeuristic

$oldRead = @'
                    byte[] resp;
                    int replies;
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newRead = @'
                    byte[] resp;
                    int replies;
                    bool linkDown = false;
                    bool linkUp = false;
                    byte[] linkFrame = null;
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldRead $newRead

$oldWireless = @'
                    if (device.ProductId == WirelessPid)
                    {
                        // A 00 heartbeat is a definitive "link down". When the
                        // dongle sends no heartbeat at all (this firmware stops
                        // the cadence after a long idle), trust the battery
                        // reply: a powered-off mouse replays the cached value,
                        // but refusing the reading turns a connected mouse into
                        // 设备休眠中, which is worse.
                        bool linkDown;
                        resp = CollectBattery(s, BatteryWindowMs, out replies, out linkDown);
                        if (resp == null || linkDown)
                        {
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Raw = resp == null ? "" : Hex(resp);
                            r.Error = "设备休眠";
                            return r;
                        }
                    }
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newWireless = @'
                    if (device.ProductId == WirelessPid)
                    {
                        // The cached battery reply alone is not proof of a live
                        // RF link. A 00 link frame in this refresh is direct
                        // evidence of deep sleep; absence of that frame is not
                        // used to guess sleep or disconnect.
                        resp = CollectBattery(s, BatteryWindowMs, out replies,
                                              out linkDown, out linkUp, out linkFrame);
                        if (linkDown)
                        {
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Raw = Hex(linkFrame);
                            r.Error = "设备休眠";
                            return r;
                        }
                        if (resp == null)
                        {
                            r.Detail = "2.4G";
                            r.Raw = linkFrame == null ? "" : Hex(linkFrame);
                            r.Error = "证据不足：本轮没有链路帧或电量回复";
                            return r;
                        }
                    }
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldWireless $newWireless

$oldWiredNoReply = @'
                        if (resp == null)
                        {
                            r.Sleeping = true;
                            r.Error = "设备休眠";
                            return r;
                        }
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newWiredNoReply = @'
                        if (resp == null)
                        {
                            r.Detail = "USB 有线";
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Error = "证据不足：有线本轮没有电量回复";
                            return r;
                        }
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldWiredNoReply $newWiredNoReply

$oldEmpty = @'
                    if (IsEmptyPayload(resp))
                    {
                        r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
                        r.Error = "设备未就绪";
                        if (device.ProductId == WiredPid)
                        {
                            // A cabled mouse is powered and connected; an
                            // all-zero answer means "not ready yet", not asleep.
                            r.Online = true;
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Detail = "USB 有线 · 充电中";
                        }
                        else
                        {
                            r.Sleeping = true;
                        }
                        return r;
                    }
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newEmpty = @'
                    if (IsEmptyPayload(resp))
                    {
                        if (device.ProductId == WiredPid)
                        {
                            r.Online = true;
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Detail = "USB 有线 · 充电中";
                            r.Error = "设备未就绪";
                        }
                        else if (linkUp)
                        {
                            // The link is up, but this refresh has no level.
                            // Keep the card and its transport without a number.
                            r.Online = true;
                            r.Detail = "2.4G";
                            r.Error = "本轮电量不可读";
                        }
                        else
                        {
                            // No link-down frame and no level: neither sleep
                            // nor disconnect can be proved from this refresh.
                            r.Detail = "2.4G";
                            r.Error = "证据不足：链路帧与电量均不可读";
                        }
                        return r;
                    }
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldEmpty $newEmpty

$oldStale = @'
                        if (IsStale(device.Id, level, chargeByte))
                        {
                            r.Online = false;
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Error = "无新数据（可能已关闭）";
                            return r;
                        }

                        // 2.4G reports the real cell level, charging or not.
                        // The charge byte is a valid reading; the stale check
                        // above only covers the "no on/off signal" case.
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newStale = @'
                        // 2.4G reports this refresh's real cell level. The
                        // cached value is only rejected when a 00 link frame
                        // was seen above; no time or system-idle heuristic.
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldStale $newStale

$oldStaleMethods = @'
        private static bool IsStale(string id, int level, int chargeByte)
        {
            string raw = level + ":" + chargeByte;
            DateTime now = DateTime.Now;
            DateTime changed;

            lock (_stateLock)
            {
                string previous;
                if (!_lastRaw.TryGetValue(id, out previous) || previous != raw)
                {
                    _lastRaw[id] = raw;
                    _lastChange[id] = now;
                    return false;
                }

                if (!_lastChange.TryGetValue(id, out changed)) changed = now;
            }

            if ((now - changed).TotalMilliseconds < StaleAfterMs) return false;
            return SystemIdleMs() >= SystemIdleLimitMs;
        }

        private static int SystemIdleMs()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return 0;
            return unchecked(Environment.TickCount - (int)info.dwTime);
        }

'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldStaleMethods ''

$oldCollect = @'
        /// <summary>
        /// Reads 0x1A replies for the window and returns the last one. count is
        /// how many arrived. linkDown is set when a 04 AA ... 00 heartbeat is
        /// seen; that remains the only definitive "mouse is off" signal.
        /// </summary>
        private static byte[] CollectBattery(
            HidSession s, int windowMs, out int count, out bool linkDown)
        {
            count = 0;
            linkDown = false;
            byte[] last = null;
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newCollect = @'
        /// <summary>
        /// Reads frames for one bounded HID window. A 04 AA 00 AA frame with
        /// byte 8 = 00 is direct link-down evidence; FF is direct link-up
        /// evidence. The last 0x1A battery frame supplies this refresh's data.
        /// </summary>
        private static byte[] CollectBattery(
            HidSession s, int windowMs, out int count, out bool linkDown,
            out bool linkUp, out byte[] linkFrame)
        {
            count = 0;
            linkDown = false;
            linkUp = false;
            linkFrame = null;
            byte[] last = null;
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $provider $oldCollect $newCollect
ReplaceOnce $provider '                    if (p[8] == 0) linkDown = true;' @'
                    if (p[8] == 0x00)
                    {
                        linkDown = true;
                        linkFrame = p;
                    }
                    else if (p[8] == 0xFF)
                    {
                        linkUp = true;
                        linkFrame = p;
                    }
'@.Replace("`r`n", "`n").Replace("`n", $nl).TrimEnd("`r", "`n") + $nl

$card = Join-Path $root 'src\UI\CardRenderer.cs'
$cardAnchor = @'
        private struct CardText
'@ -replace "`r`n", "`n" -replace "`n", $nl
$cardHelper = @'
        /// <summary>
        /// The evidence-based Delux rule applies only to this model. Other
        /// devices keep their existing grey-last-value semantics.
        /// </summary>
        private static bool IsDeluxM700(DeviceSnapshot snap)
        {
            return snap != null && snap.Info != null &&
                   snap.Info.Brand == "Delux" &&
                   snap.Info.Model == "M700 Pro+";
        }

        private struct CardText
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $card $cardAnchor $cardHelper
$oldShown = @'
                bool live = r.Percent.HasValue;
                int? shown = live
                    ? r.Percent
                    : (lastPct > 0.5f ? (int?)Math.Round(lastPct) : null);
'@ -replace "`r`n", "`n" -replace "`n", $nl
$newShown = @'
                bool live = r.Percent.HasValue;
                bool deluxUnreadable = IsDeluxM700(snap) && r.Online &&
                                       !r.Sleeping && !live;
                int? shown = live
                    ? r.Percent
                    : (lastPct > 0.5f && !deluxUnreadable
                        ? (int?)Math.Round(lastPct) : null);
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $card $oldShown $newShown

$main = Join-Path $root 'src\UI\MainForm.cs'
$mainAnchor = @'
        public void UpdateSnapshot(List<DeviceSnapshot> snaps)
'@ -replace "`r`n", "`n" -replace "`n", $nl
$mainHelper = @'
        /// <summary>
        /// Delux M700 uses direct evidence: a channel that disappears is a real
        /// disconnect, while a link-down frame with the channel still present is
        /// sleep. Other devices keep their existing card lifecycle.
        /// </summary>
        private static bool IsDeluxDisconnected(DeviceSnapshot s)
        {
            return s != null && s.Info != null && s.Reading != null &&
                   s.Info.Brand == "Delux" &&
                   s.Info.Model == "M700 Pro+" &&
                   !s.Reading.Online && !s.Reading.Sleeping;
        }

        public void UpdateSnapshot(List<DeviceSnapshot> snaps)
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $main $mainAnchor $mainHelper
$mainSeen = @'
            HashSet<string> seen = new HashSet<string>();
'@ -replace "`r`n", "`n" -replace "`n", $nl
$mainDrop = @'
            // A Delux real disconnect is an absent HID channel: drop the card
            // immediately. All other devices keep their fade-out animation.
            List<string> immediate = new List<string>();
            foreach (KeyValuePair<string, CardAnim> kv in new List<KeyValuePair<string, CardAnim>>(_anim))
            {
                CardAnim a = kv.Value;
                if (!a.Leaving && a.Snap != null && IsDeluxDisconnected(a.Snap))
                {
                    immediate.Add(kv.Key);
                }
            }
            foreach (string id in immediate)
            {
                _anim.Remove(id);
                _order.Remove(id);
            }

            HashSet<string> seen = new HashSet<string>();
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $main $mainSeen $mainDrop

$tray = Join-Path $root 'src\UI\TrayApp.cs'
$trayAnchor = @'
        private List<DeviceSnapshot> OrderedForMenu()
'@ -replace "`r`n", "`n" -replace "`n", $nl
$trayHelper = @'
        private static bool IsDeluxDisconnected(DeviceSnapshot s)
        {
            return s != null && s.Info != null && s.Reading != null &&
                   s.Info.Brand == "Delux" &&
                   s.Info.Model == "M700 Pro+" &&
                   !s.Reading.Online && !s.Reading.Sleeping;
        }

        private List<DeviceSnapshot> OrderedForMenu()
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $tray $trayAnchor $trayHelper
$trayGuard = @'
                if (s.Reading == null) { asleep.Add(s); continue; }

                if (s.Reading.Online && s.Reading.Percent.HasValue) live.Add(s);
'@ -replace "`r`n", "`n" -replace "`n", $nl
$trayGuardNew = @'
                if (s.Reading == null) { asleep.Add(s); continue; }
                if (IsDeluxDisconnected(s)) continue;

                if (s.Reading.Online && s.Reading.Percent.HasValue) live.Add(s);
'@ -replace "`r`n", "`n" -replace "`n", $nl
ReplaceOnce $tray $trayGuard $trayGuardNew

Write-Output 'applied=round2-minimal-source-patch'
