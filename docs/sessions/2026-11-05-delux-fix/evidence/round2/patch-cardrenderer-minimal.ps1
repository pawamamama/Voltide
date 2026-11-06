$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (-not (Test-Path (Join-Path $root 'build.ps1'))) {
    throw 'Run from D:\claudework\Voltide'
}
$path = Join-Path $root 'src\UI\CardRenderer.cs'
$text = [System.IO.File]::ReadAllText($path)
$encoding = New-Object System.Text.UTF8Encoding($false)

$anchor = "        private struct CardText`r`n"
$helper = @"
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

"@ -replace "`r`n", "`n" -replace "`n", "`r`n"
if (-not $text.Contains($anchor)) { throw 'CardText anchor not found' }
$text = $text.Replace($anchor, $helper + $anchor)

$old = "                bool live = r.Percent.HasValue;`r`n                int? shown = live`r`n                    ? r.Percent`r`n                    : (lastPct > 0.5f ? (int?)Math.Round(lastPct) : null);"
$new = @"
                bool live = r.Percent.HasValue;
                bool deluxUnreadable = IsDeluxM700(snap) && r.Online &&
                                       !r.Sleeping && !live;
                int? shown = live
                    ? r.Percent
                    : (lastPct > 0.5f && !deluxUnreadable
                        ? (int?)Math.Round(lastPct) : null);
"@ -replace "`r`n", "`n" -replace "`n", "`r`n"
$new = $new.TrimEnd("`r", "`n")
if (-not $text.Contains($old)) { throw 'shown block not found' }
$text = $text.Replace($old, $new)
[System.IO.File]::WriteAllText($path, $text, $encoding)
Write-Output 'CardRenderer.cs: two minimal edits applied'
