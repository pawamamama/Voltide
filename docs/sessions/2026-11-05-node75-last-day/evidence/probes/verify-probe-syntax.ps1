param(
    [string]$Path = '.\docs\sessions\2026-11-05-node75-last-day\evidence\probes\probe-node75.ps1'
)

# 只做 PowerShell 语法解析，不执行探针、不触碰硬件。
$errors = $null
$text = Get-Content -Raw -LiteralPath $Path
$tokens = [System.Management.Automation.PSParser]::Tokenize($text, [ref]$errors)

if ($null -ne $errors -and $errors.Count -gt 0) {
    foreach ($e in $errors) {
        [Console]::Out.WriteLine(('SYNTAX_ERROR {0}' -f $e.Message))
    }
    exit 2
}

[Console]::Out.WriteLine(('SYNTAX_OK tokens={0} path={1}' -f $tokens.Count, $Path))
exit 0
