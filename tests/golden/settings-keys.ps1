# Extracts every literal settings.ini key the C# code reads, with its kind and default,
# into rust\tests\golden\settings-keys.json. Run with export.ps1 on every C# sync.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$rx = [regex]'\b(GetBool|GetInt|Get)\(\s*"([A-Za-z0-9_.\-]+)"\s*,\s*([^)\r\n]*?)\s*\)'
$map = @{}
foreach ($f in Get-ChildItem (Join-Path $root "src\*.cs")) {
    $text = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in $rx.Matches($text)) {
        $kind = @{ Get = "str"; GetBool = "bool"; GetInt = "int" }[$m.Groups[1].Value]
        $key = $m.Groups[2].Value
        $def = $m.Groups[3].Value.Trim()
        if (-not $map.ContainsKey($key)) { $map[$key] = @{ kinds = @{}; defaults = @{}; files = @{} } }
        $map[$key].kinds[$kind] = 1
        $map[$key].defaults[$def] = 1
        $map[$key].files[$f.Name] = 1
    }
}
function Esc([string]$s) { '"' + $s.Replace('\', '\\').Replace('"', '\"') + '"' }
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append("{`"count`": $($map.Count), `"keys`": [`n")
$keys = $map.Keys | Sort-Object { $_ } -CaseSensitive
$i = 0
foreach ($k in $keys) {
    $e = $map[$k]
    $kinds = ($e.kinds.Keys | Sort-Object | ForEach-Object { Esc $_ }) -join ", "
    $defs = ($e.defaults.Keys | Sort-Object | ForEach-Object { Esc $_ }) -join ", "
    $files = ($e.files.Keys | Sort-Object | ForEach-Object { Esc $_ }) -join ", "
    $i++
    $sep = if ($i -lt $map.Count) { "," } else { "" }
    [void]$sb.Append("  {`"key`": $(Esc $k), `"kinds`": [$kinds], `"defaults`": [$defs], `"files`": [$files]}$sep`n")
}
[void]$sb.Append("]}`n")
$out = Join-Path $root "rust\tests\golden\settings-keys.json"
[System.IO.File]::WriteAllText($out, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "golden: settings-keys.json ($($map.Count) keys)"
