param(
    [string]$ExePath = ""
)

# Regenerates rust\tests\golden\*.json from the C# Tyg.exe. Run after every C# sync.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$outDir = Join-Path $root "rust\tests\golden"
$builtExe = $null
if ([string]::IsNullOrEmpty($ExePath)) {
    # Fresh build so the golden matches the current src, never a stale Tyg.exe
    $builtExe = Join-Path $env:TEMP ("tyg_golden_src_" + [Guid]::NewGuid().ToString("N") + ".exe")
    & cmd /c "`"$(Join-Path $root 'build.cmd')`" `"$builtExe`"" | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $builtExe)) { throw "C# build failed" }
    $ExePath = $builtExe
}
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exportExe = Join-Path $env:TEMP ("tyg_golden_export_" + [Guid]::NewGuid().ToString("N") + ".exe")
try {
    & $csc /nologo /platform:x64 /out:$exportExe /r:System.dll /r:System.Core.dll (Join-Path $PSScriptRoot "Export.cs")
    if ($LASTEXITCODE -ne 0) { throw "Export.cs failed to compile" }
    & $exportExe $ExePath $outDir
    if ($LASTEXITCODE -ne 0) { throw "Export failed with exit code $LASTEXITCODE" }
    $sha = (git -C $root rev-parse --short HEAD).Trim()
    [System.IO.File]::WriteAllText((Join-Path $outDir "SOURCE.txt"), "C# source commit: $sha`r`n", (New-Object System.Text.UTF8Encoding($false)))
}
finally {
    if (Test-Path $exportExe) { Remove-Item $exportExe -Force -ErrorAction SilentlyContinue }
    if ($builtExe -and (Test-Path $builtExe)) { Remove-Item $builtExe -Force -ErrorAction SilentlyContinue }
}
