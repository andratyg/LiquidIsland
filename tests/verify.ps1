param(
    [string]$ExePath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($ExePath)) { $ExePath = Join-Path $root "Tyg.exe" }
if (-not (Test-Path $ExePath)) { throw "Tyg.exe not found at $ExePath" }

# 1. Static checks: Lang.cs duplicates, required WhatsNew/UI keys, version sync, and em-dash hygiene
$langText = [System.IO.File]::ReadAllText((Join-Path $root "src\Lang.cs"), [System.Text.Encoding]::UTF8)
$pairRegex = [regex]'\{\s*"((?:[^"\\]|\\.)*)"\s*,\s*"((?:[^"\\]|\\.)*)"\s*\}'
$pairMatches = $pairRegex.Matches($langText)
$seen = New-Object 'System.Collections.Generic.HashSet[string]'
$dups = New-Object 'System.Collections.Generic.List[string]'
foreach ($m in $pairMatches) {
    $k = $m.Groups[1].Value.Replace('\"', '"')
    if (-not $seen.Add($k)) { $dups.Add($k) }
}
if ($dups.Count -gt 0) { throw ("Duplicate Lang keys: " + ($dups -join ", ")) }
Write-Host ("Static: Lang pairs=" + $pairMatches.Count + ", Duplicates=0")

$requiredKeys = @(
    "GPU", "FPS / Layar", "{0} FPS", "{0} ({1}%)", "GPU 3D: {0}", "{0} FPS ({1} ms)", "RTSS tidak aktif",
    "CPU, RAM, GPU, FPS, dan disk", "CPU dan pemakaian RAM (GB), dibaca tiap 2 detik", "Beban GPU 3D (Windows WDDM)",
    "FPS aktif via RivaTuner (RTSS), atau refresh rate layar", "Layar", "Sistem di bar atas",
    "CPU dan pemakaian RAM (GB), sejajar Kecepatan internet", "GPU di bar atas", "FPS / Layar di bar atas",
    "Tampilkan widget di Dock saat Bar atas", "Menampilkan widget Dock bawah meski memakai Bar atas",
    "Buka berkas", "Ketik catatan terlebih dahulu", ("Enter simpan " + [char]0x00B7 + " Esc tutup"),
    "Tulis di atas lalu tekan Enter untuk menyimpan", "Catatan dihapus",
    "Mulai bersama Windows", "Buka Tyg otomatis saat masuk ke Windows",
    "Ditahan Startup Windows; nyalakan lagi untuk mengaktifkan",
    "Tombol jendela macOS", "Menu aplikasi di bar atas",
    "Pengganti Alt+Tab gaya macOS", "Kapsul kaca dengan kartu ikon dan pratinjau langsung per jendela",
    "Diperkecil", ("Tab pilih " + [char]0x00B7 + " Esc batal"),
    "Perbaikan sakelar Bar atas di Pengaturan", "Pembaruan langsung ke rilis terbaru",
    "Stabilitas ikon & kursor Alt+Tab", "Pengelompokan Alt+Tab", "Per jendela", "Per aplikasi",
    "Gestur 3 jari touchpad", "Geser kiri atau kanan untuk ganti jendela, atas untuk semua jendela, bawah untuk desktop",
    "Suhu laptop", "Peringatan panas berlebih", "Siklus fokus dan penjaga fokus", "Gambar dari browser",
    "Pratinjau", "Pratinjau pengalih jendela", "Bentuk Alt+Tab", "Ukuran Alt+Tab", "Sudut Alt+Tab",
    "Kartu per baris", "Animasi Alt+Tab", "Posisi Alt+Tab", "Layar tampil",
    "Kartu", "Grid", "Kotak", "Timbul", "Pudar", "Zoom", "Tengah", "Atas", "Bawah",
    "Jendela aktif", "Kursor", "Layar utama", ("Pratinjau " + [char]0x00B7 + " Esc tutup"),
    "Kustomisasi tampilan & animasi Alt+Tab", "Perbaikan gestur 3 jari touchpad",
    "Tombol volume", "Pop-up kecerahan Windows", "Disembunyikan, HUD Tyg yang tampil",
    "Pop-up volume Windows hilang", "Taskbar Windows tetap tersembunyi", "Mulai otomatis lebih awet",
    "Pintasan Win+X seperti Windows", "Alt+Tab bertingkat", "Ikon mengecas selalu terlihat",
    "Island lebih mulus", "Pop-up kecerahan Windows hilang", "Lirik tepat waktu", "Dukung Tyg", "Tampilkan QRIS", "Simpan gambar", "Dukung Tyg lewat QRIS", "Persentase baterai", "Saat tidak mengecas", "Persentase baterai di samping ikon", "Tyg di Android", "Jarak dari atas", "Jarak island bisa diatur", "Dengarkan terus dihapus", "Rekam layar ke MP4", "Island mengambang di bar atas", "Tombol F jadi pintasan", "Mati: pil mengambang di tengah bar atas, seperti MacBook",
    "Gerak lebih mulus", "Mode terang putih susu", "Gaya tampilan", "Mata yang bisa diajak main", "Pojok layar", "Zona jendela", "Waktu layar", "Cuaca hidup", "Aksen dari wallpaper", "Sapaan dan animasi cas", "Suara UI halus",
    "Agen tetap tersambung sesudah pembaruan", "Dock dan Taskbar terpisah", "Geser 3 jari cuma pengalih Tyg", "Laporan masalah",
    ("Batas cek GitHub tercapai " + [char]0x00B7 + " coba lagi {0}"), ("Batas cek GitHub tercapai " + [char]0x00B7 + " coba lagi nanti"),
    "Halaman pengaturan Mata", "Stempel build resmi dan cek pembaruan", "Suhu CPU lebih akurat", "Sensor CPU akurat", "Pengaturan bergaya macOS", "Hemat daya saat pakai baterai", "Mata dengan ekspresi baru", "Kilau di tepi island", "Lebih aman untuk berkas dan agen", "Tidak macet saat Tidur atau Explorer sibuk", "Mata lebih ekspresif", "Kaca dan cuaca lebih hidup", "Tyg tidak lagi tertutup karena galat di latar"
)
$missing = @($requiredKeys | Where-Object { -not $seen.Contains($_) })
if ($missing.Count -gt 0) { throw ("Missing Lang keys: " + ($missing -join ", ")) }

$lifeText = [System.IO.File]::ReadAllText((Join-Path $root "src\Life.cs"), [System.Text.Encoding]::UTF8)
$manifestText = [System.IO.File]::ReadAllText((Join-Path $root "src\app.manifest"), [System.Text.Encoding]::UTF8)
$whatsNewText = [System.IO.File]::ReadAllText((Join-Path $root "src\WhatsNew.cs"), [System.Text.Encoding]::UTF8)

if ($lifeText -notmatch 'AppVersion\s*=\s*"([^"]+)"') { throw "AppVersion not found in src\Life.cs" }
$appVer = $Matches[1]
if ($manifestText -notmatch 'assemblyIdentity\s+version="([^"]+)"') { throw "assemblyIdentity version not found in src\app.manifest" }
$manVer = $Matches[1]
if (-not ($manVer -eq $appVer -or $manVer -eq ($appVer + ".0"))) {
    throw "Version mismatch: Life.cs AppVersion=$appVer vs app.manifest=$manVer"
}
if ($whatsNewText -notmatch 'Version\s*=\s*"([^"]+)"' -or $Matches[1] -ne $appVer) {
    throw "Top WhatsNew version does not match AppVersion=$appVer"
}
Write-Host "Static: Version sync OK ($appVer / manifest $manVer)"

# Verify every string inside newest WhatsNew note has a Lang.cs entry
$firstNoteBlock = [regex]::Match($whatsNewText, 'Version\s*=\s*"' + [regex]::Escape($appVer) + '".*?Items\s*=\s*new\[\]\s*\{(.*?)\r?\n\s{16}\},', [System.Text.RegularExpressions.RegexOptions]::Singleline)
if (-not $firstNoteBlock.Success) { throw "Could not locate newest WhatsNew block for $appVer" }
$rowRegex = [regex]'new\[\]\s*\{\s*"((?:[^"\\]|\\.)*)"\s*,\s*"((?:[^"\\]|\\.)*)"\s*,'
$rowMatches = $rowRegex.Matches($firstNoteBlock.Groups[1].Value)
if ($rowMatches.Count -eq 0) { throw "No items found inside WhatsNew block for $appVer" }
$missingNotes = New-Object 'System.Collections.Generic.List[string]'
foreach ($rm in $rowMatches) {
    $title = $rm.Groups[1].Value.Replace('\"', '"')
    $detail = $rm.Groups[2].Value.Replace('\"', '"')
    if (-not $seen.Contains($title)) { $missingNotes.Add($title) }
    if (-not $seen.Contains($detail)) { $missingNotes.Add($detail) }
}
if ($missingNotes.Count -gt 0) { throw ("Missing WhatsNew Lang translations: " + ($missingNotes -join " | ")) }

$checkFiles = @(
    "README.md",
    "docs\fitur.md",
    "docs\pengaturan.md",
    "docs\privasi-keamanan.md",
    "src\AccentFx.cs",
    "src\Greet.cs",
    "src\WeatherFx.cs",
    "src\UiSound.cs", "src\HotCorners.cs", "src\ScreenTime.cs", "src\WindowZones.cs", "src\VBlank.cs",
    "src\AltTab.cs",
    "src\AltTabLook.cs",
    "src\Touchpad.cs",
    "src\Thermal.cs",
    "src\Temp.cs",
    "src\Kit.cs",
    "src\VolKeys.cs",
    "src\MenuKeys.cs",
    "src\Base.cs",
    "src\DictPark.cs",
    "src\Dock.cs",
    "src\DockApps.cs",
    "src\DockKeys.cs",
    "src\Island.cs",
    "src\Prefs.cs",
    "src\PrefsDock.cs",
    "src\StartFind.cs",
    "src\TopBar.cs",
    "src\Update.cs",
    "src\Life.cs",
    "src\WhatsNew.cs",
    "tests\VerifyAll.cs",
    "tests\verify.ps1"
)
foreach ($rel in $checkFiles) {
    $full = Join-Path $root $rel
    if (-not (Test-Path $full)) { continue }
    $txt = [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8)
    if ($txt.Contains([char]0x2014)) { throw "Em-dash found in $rel" }
}
Write-Host "Static: Em-dash check OK"

# 2. Compile & run C# regression tests into %TEMP% so the repo stays clean
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$testExe = Join-Path $env:TEMP ("tyg_verify_all_" + [Guid]::NewGuid().ToString("N") + ".exe")
$prevTygDir = $env:TYG_DIR
$tempTygDir = Join-Path $env:TEMP ("tyg_ps_ci_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tempTygDir -Force | Out-Null
try {
    & $csc /nologo /platform:x64 /out:$testExe `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        (Join-Path $PSScriptRoot "VerifyAll.cs")
    if ($LASTEXITCODE -ne 0) { throw "VerifyAll.cs failed to compile" }
    $env:TYG_DIR = $tempTygDir
    & $testExe $ExePath
    if ($LASTEXITCODE -ne 0) { throw "VerifyAll.exe failed with exit code $LASTEXITCODE" }
}
finally {
    $env:TYG_DIR = $prevTygDir
    if (Test-Path $tempTygDir) { Remove-Item $tempTygDir -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path $testExe) { Remove-Item $testExe -Force -ErrorAction SilentlyContinue }
}
