$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (-not (Test-Path (Join-Path $root 'build.ps1'))) {
    throw 'Run from D:\claudework\Voltide'
}

function NormalizeBlock([string]$path, [string]$block) {
    $text = [System.IO.File]::ReadAllText($path)
    $crlf = ($block.Replace("`r`n", "`n")).Replace("`n", "`r`n")
    $lf = $block.Replace("`r`n", "`n")
    if (-not $text.Contains($crlf)) { throw ('CRLF block not found in ' + $path) }
    $text = $text.Replace($crlf, $lf)
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
}

$card = Join-Path $root 'src\UI\CardRenderer.cs'
NormalizeBlock $card @'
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

'@
NormalizeBlock $card @'
                bool deluxUnreadable = IsDeluxM700(snap) && r.Online &&
                                       !r.Sleeping && !live;
                int? shown = live
                    ? r.Percent
                    : (lastPct > 0.5f && !deluxUnreadable
                        ? (int?)Math.Round(lastPct) : null);
'@

$main = Join-Path $root 'src\UI\MainForm.cs'
NormalizeBlock $main @'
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

'@
NormalizeBlock $main @'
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

'@

$tray = Join-Path $root 'src\UI\TrayApp.cs'
NormalizeBlock $tray @'
        private static bool IsDeluxDisconnected(DeviceSnapshot s)
        {
            return s != null && s.Info != null && s.Reading != null &&
                   s.Info.Brand == "Delux" &&
                   s.Info.Model == "M700 Pro+" &&
                   !s.Reading.Online && !s.Reading.Sleeping;
        }

'@
Write-Output 'normalized=only-exact-added-blocks'
