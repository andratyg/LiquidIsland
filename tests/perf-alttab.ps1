# Hybrid roadmap H0: Alt-Tab latency of a Tyg build, measured from outside.
# Sends Alt+Tab with SendInput, cancels with Esc (no window switch), and pairs its own
# QueryPerformanceCounter stamps with the hook.tab / card.shown stamps the app writes to
# perf.txt under TYG_PERF. QPC is one clock across processes, so the numbers are end to end.
#
#   powershell -File tests\perf-alttab.ps1 -ExePath <Tyg.exe> [-Runs 20] [-Stress] [-Out file]
#
# -Stress sets TYG_PERF=stress: the app forces a full GC every 50 ms, the pause a .NET hook
# thread cannot escape. Runs in an isolated TYG_DIR; the newest low-level hook sees keys
# first and swallows Tab and Esc, so a Tyg already running is not disturbed.
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [int]$Runs = 20,
    [switch]$Stress,
    [string]$Out = "",
    # Copy of the run's tyg.log, for timings the app writes there
    [string]$Log = ""
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $ExePath)) { throw "Not found: $ExePath" }

Add-Type @"
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
public static class PerfKeys {
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Ki; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    // Returns the QPC stamp taken right before the key goes in
    public static long Key(ushort vk, bool up) {
        var i = new INPUT[1];
        i[0].Type = 1;
        i[0].Ki.Vk = vk;
        i[0].Ki.Flags = up ? 2u : 0u;
        long t = Stopwatch.GetTimestamp();
        SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        return t;
    }
    public static void CloseIsland(uint pid) {
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            var sb = new StringBuilder(16); GetWindowText(h, sb, 16);
            if (p == pid && sb.ToString() == "Tyg") { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); return false; }
            return true;
        }, IntPtr.Zero);
    }
}
"@

$VkTab = 0x09; $VkEsc = 0x1B; $VkLAlt = 0xA4
# Unassigned key between Alt down and up: the focused app does not enter menu mode
$VkNone = 0xE8
$freq = [Diagnostics.Stopwatch]::Frequency

$dir = Join-Path $env:TEMP ("tyg_perf_alttab_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $dir | Out-Null
[IO.File]::WriteAllText((Join-Path $dir "settings.ini"), "tour.done=1`r`ndockbar.alttab=1`r`n")

$prevDir = $env:TYG_DIR; $prevPerf = $env:TYG_PERF
$env:TYG_DIR = $dir
$env:TYG_PERF = $(if ($Stress) { "stress" } else { "1" })
$proc = $null
$sends = New-Object System.Collections.Generic.List[long]
try {
    $proc = Start-Process -FilePath $ExePath -PassThru
    Start-Sleep -Seconds 6
    for ($i = 0; $i -lt $Runs; $i++) {
        [void][PerfKeys]::Key($VkLAlt, $false)
        Start-Sleep -Milliseconds 30
        $sends.Add([PerfKeys]::Key($VkTab, $false))
        [void][PerfKeys]::Key($VkTab, $true)
        Start-Sleep -Milliseconds 350
        [void][PerfKeys]::Key($VkEsc, $false)
        [void][PerfKeys]::Key($VkEsc, $true)
        [void][PerfKeys]::Key($VkNone, $false)
        [void][PerfKeys]::Key($VkNone, $true)
        [void][PerfKeys]::Key($VkLAlt, $true)
        Start-Sleep -Milliseconds 400
    }
    # perf.txt is flushed every second
    Start-Sleep -Milliseconds 1500
}
finally {
    # Never leave Alt held down
    [void][PerfKeys]::Key($VkLAlt, $true)
    if ($proc -and -not $proc.HasExited) {
        [PerfKeys]::CloseIsland([uint32]$proc.Id)
        if (-not $proc.WaitForExit(10000)) { Stop-Process -Id $proc.Id -Force }
    }
    $env:TYG_DIR = $prevDir; $env:TYG_PERF = $prevPerf
}

$perfFile = Join-Path $dir "perf.txt"
if (-not (Test-Path $perfFile)) { throw "No perf.txt: the build has no TYG_PERF marks or Alt-Tab never opened" }
# Stages of opening the card, in order; builds without the at.* marks report only the ends
$stages = @("hook.tab", "at.ui", "at.list", "at.items", "at.card", "at.handle", "at.layout", "at.thumbs", "at.render", "card.shown", "at.live")
$marks = @{}
foreach ($s in $stages) { $marks[$s] = New-Object System.Collections.Generic.List[long] }
foreach ($line in [IO.File]::ReadAllLines($perfFile)) {
    $p = $line.Split(' ')
    if ($p.Length -ne 2 -or -not $marks.ContainsKey($p[0])) { continue }
    $marks[$p[0]].Add([long]$p[1])
}
$hooks = $marks["hook.tab"]
$cards = $marks["card.shown"]

# First mark at or after each send, before the next send
function Pair($marks) {
    $out = New-Object System.Collections.Generic.List[double]
    for ($i = 0; $i -lt $sends.Count; $i++) {
        $lo = $sends[$i]; $hi = $(if ($i + 1 -lt $sends.Count) { $sends[$i + 1] } else { [long]::MaxValue })
        $m = $marks | Where-Object { $_ -ge $lo -and $_ -lt $hi } | Select-Object -First 1
        if ($m) { $out.Add(($m - $lo) * 1000.0 / $freq) }
    }
    return , $out
}

function Stats($name, $xs) {
    if ($xs.Count -eq 0) { return "{0,-34} no samples" -f $name }
    $s = $xs | Sort-Object
    $med = $s[[int][Math]::Floor(($s.Count - 1) / 2)]
    $p95 = $s[[int][Math]::Min($s.Count - 1, [Math]::Ceiling($s.Count * 0.95) - 1)]
    return "{0,-34} n={1,-3} median={2,7:N2} ms  p95={3,7:N2} ms  max={4,7:N2} ms" -f $name, $s.Count, $med, $p95, $s[-1]
}

$mode = $(if ($Stress) { "stress (full GC every 50 ms)" } else { "normal" })
$lines = @(
    "Tyg Alt-Tab latency, $mode, $Runs runs, $(Get-Date -Format 'yyyy-MM-dd HH:mm')",
    "Build: $ExePath",
    (Stats "key -> hook" (Pair $hooks)),
    (Stats "key -> card shown" (Pair $cards))
)
# First stamp of a mark inside run i (from its send to the next send), or -1
function FirstIn($list, $i) {
    $lo = $sends[$i]; $hi = $(if ($i + 1 -lt $sends.Count) { $sends[$i + 1] } else { [long]::MaxValue })
    foreach ($m in $list) { if ($m -ge $lo -and $m -lt $hi) { return $m } }
    return -1
}

# Time spent in each stage: this mark minus the one before it, in runs that have both
$present = @($stages | Where-Object { $marks[$_].Count -gt 0 })
for ($k = 1; $k -lt $present.Count; $k++) {
    $d = New-Object System.Collections.Generic.List[double]
    for ($i = 0; $i -lt $sends.Count; $i++) {
        $a = FirstIn $marks[$present[$k - 1]] $i; $b = FirstIn $marks[$present[$k]] $i
        if ($a -ge 0 -and $b -ge $a) { $d.Add(($b - $a) * 1000.0 / $freq) }
    }
    $lines += (Stats ("  " + $present[$k - 1] + " -> " + $present[$k]) $d)
}
$lines | ForEach-Object { Write-Host $_ }
if ($Out) { Add-Content -Path $Out -Value ($lines + "") -Encoding UTF8 }
if ($Log -and (Test-Path (Join-Path $dir "tyg.log"))) { Copy-Item (Join-Path $dir "tyg.log") $Log -Force }
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
