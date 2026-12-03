# Roadmap Hybrid Tyg: C# + Rust

Tanggal: 2026-12-03
Status: Disetujui arahnya oleh pengguna ("Ya, hybrid"). H0 dan H1 selesai, menunggu keputusan setelah hasil H0
Menggantikan: `2026-12-03-rust-parity-roadmap.md` (migrasi penuh). Dokumen lama disimpan sebagai acuan matriks berkas dan mekanisme paritas.

## 1. Keputusan

Tyg **tidak** dipindah seluruhnya ke Rust. `Tyg.exe` C# tetap aplikasi utama: island, Dock, Bar atas, Pengaturan, agent, suara, AI, HP, dan semua fitur lain. Rust hanya mengambil bagian yang paling diuntungkan oleh kode native tanpa GC, sebagai **proses pendamping** `tyg-rs.exe` yang diluncurkan dan diawasi oleh C#.

Alasan:

- Migrasi penuh berarti memindahkan 169 berkas (70.118 baris) lewat Tahap 1–4 dan cutover. Biayanya sangat besar.
- Hemat RAM dari migrasi penuh kecil. C# diam sekitar 8 MB private working set (`docs/performa.md`), Rust Tahap 1 sekitar 4,5 MB.
- Sebagian besar fitur adalah UI dan logika biasa. Rust tidak memberi keuntungan yang terasa di sana.

Yang **tidak** dijanjikan hybrid: RAM total lebih kecil. C# tetap memuat .NET, jadi pendamping Rust **menambah** beberapa MB. Keuntungannya ada di respons input: hook keyboard dan touchpad tidak ikut berhenti saat GC .NET berjalan, dan kartu Alt-Tab tidak menunggu thread UI island yang sedang sibuk menggambar.

## 2. Pembagian kepemilikan

| Bagian | Pemilik | Berkas C# | Catatan |
|---|---|---|---|
| Alt-Tab gaya macOS: hook keyboard, mesin keadaan, daftar jendela, MRU, kelompok per aplikasi, kartu kaca dengan ikon dan pratinjau langsung | **Rust** | `AltTab.cs` (1.370 baris) | Golden `alttab.json` sudah ada |
| Gesture touchpad: raw input, pelacak 3 jari, buka Alt-Tab, Task View, Tampilkan desktop | **Rust** | `Touchpad.cs` (570 baris) | Golden `touchpad.json` sudah ada. Pindah bersama Alt-Tab karena gesture menggerakkan mode sentuh Alt-Tab |
| Daftar jendela dan ikon yang dipakai Alt-Tab | **Rust** (salinan sendiri) | bagian dari `AppWatch.cs` | C# tetap memakai `AppWatch` untuk Dock |
| Semua yang lain | **C#** | 166 berkas lainnya | Tidak berubah |

Kandidat berikutnya hanya kalau ada bukti masalah (lag terukur, laporan pengguna): penjaga taskbar, hook global lain. Dock **tidak** dipindah kecuali ada keputusan baru.

## 3. Arsitektur

### 3.1 Proses dan masa hidup

- C# meluncurkan `tyg-rs.exe --companion --parent <pid C#>` saat island siap, hanya kalau flag aktif (3.2) dan berkasnya ada di samping `Tyg.exe`.
- Pendamping menunggu handle proses induk. Begitu C# keluar (normal, crash, atau pembaruan), pendamping ikut keluar. Tidak pernah ada pendamping yatim.
- Mutex pendamping `Local\TygCompanion` (ditambah akhiran `TYG_DIR` seperti mutex island) mencegah dua pendamping.
- Pendamping punya jendela pesan tersembunyi (kelas `TygCompanion`). C# menemukannya untuk jabat tangan.
- **Cadangan aman**: C# baru mematikan hook Alt-Tab dan touchpad miliknya setelah pendamping menjawab jabat tangan. Kalau pendamping gagal start atau mati di tengah jalan, C# memasang lagi hook-nya sendiri. Pengguna tidak pernah kehilangan Alt-Tab.
- Pendamping tidak menampilkan island atau ikon tray. Pill `IslandStub` dan tray dari Tahap 1 Task 4 tetap ada di kode untuk mode mandiri, tidak dipakai di mode pendamping.

### 3.2 Flag dan pengaturan

- Kunci baru `rust.input` (bawaan `0` selama uji, jadi `1` setelah pengguna menyetujui H5). Dibaca kedua binary dengan bawaan yang sama, dan tercatat di registri kunci (`settings-keys.json`).
- Kunci lama tetap berlaku dan dibaca Rust dengan bawaan yang sama seperti C#: `dockbar.alttab`, `dockbar.alttab.group`, `dockbar.touchpad`, `dockbar.replace`, `dockbar.on`, `dockbar.capture`, `material`, `motion.feel`, `motion.reduce`, `lang`.
- Perubahan dari Pengaturan C# sampai ke Rust lewat watcher `settings.ini` yang sudah teruji (Task 4). Tidak perlu IPC untuk pengaturan.

### 3.3 Titik sambung yang dulu lewat `Island`, sekarang diurus Rust sendiri

| Dulu di C# | Di Rust |
|---|---|
| `ActiveMonitorHandle` (monitor island) | Cari jendela island C# (judul `Tyg`, proses induk) lalu `MonitorFromWindow` |
| `DockIconOfKey` (cache ikon Dock) | Cache ikon sendiri, seperti cadangan `ownWatch` di C# |
| `AltTabForeground` dari hook WinEvent island | Hook `EVENT_SYSTEM_FOREGROUND` sendiri |
| `AltTabChanged` saat material atau gerak berubah | Watcher `settings.ini` |
| `dormant` (terkunci atau layar mati) mengabaikan touchpad, reset tombol saat kunci | `WTSRegisterSessionNotification` + notifikasi daya layar sendiri |
| `GlassOn`, `LiquidOn` | Dibaca dari `material` dan `dockbar.capture` |
| Task View, Tampilkan desktop | Kirim Win+Tab dan verb `ToggleDesktop` sendiri |
| `Update.cs` menutup kartu Alt-Tab sebelum restart | Pendamping keluar sendiri saat induk keluar |

Akibatnya IPC cukup untuk masa hidup dan jabat tangan saja.

## 4. Penjamin kesamaan perilaku

Mekanisme dari roadmap lama tetap dipakai, hanya untuk bagian yang pindah:

- **Golden**: `alttab.json` dan `touchpad.json` hasil `tests/golden/export.ps1`. Tes Rust wajib menghasilkan keputusan, perintah, dan indeks yang sama.
- **Registri kunci**: `golden_settings_keys` memastikan setiap kunci yang dibaca Rust punya bawaan yang sama dengan C#.
- **Tampilan**: kartu Alt-Tab dibandingkan berdampingan dengan C# lewat `TYG_DUMP` dan daftar skenario yang dicek pengguna (buka, geser, kelompok per aplikasi, pratinjau langsung, mode sentuh, kurangi gerak, Liquid/Frost/Hitam).
- **Respons**: diukur sebelum dan sesudah, dengan cara ukur yang sama untuk kedua versi: waktu dari Alt+Tab ditekan sampai kartu tampil, dan jeda terpanjang hook saat island sibuk. Pendamping layak dinyalakan bawaan hanya kalau angkanya tidak lebih buruk dari C#.
- **Memori**: dilaporkan jujur sebagai C# + pendamping, dibanding C# saja.

## 5. Tahapan hybrid

| Tahap | Isi | Berkas | Selesai kalau |
|---|---|---|---|
| H0 | Ukur dasar C#: latensi Alt-Tab dan jeda hook saat island sibuk | skrip ukur di `tests/` | Angka dasar tercatat |
| H1 | Kerangka pendamping: `--companion --parent`, mutex, jendela pesan, ikut keluar bersama induk. Di C#: peluncur, flag `rust.input`, jabat tangan, cadangan hook | `rust/src/companion.rs`, `src/Island.cs` (peluncur), `src/AltTab.cs` dan `src/Touchpad.cs` (lewati hook saat pendamping aktif) | Pendamping hidup-mati mengikuti C#, cadangan teruji dengan membunuh pendamping |
| H2 | Touchpad: raw input, `TouchpadTracker`, Task View, Tampilkan desktop, abaikan saat dormant | `rust/src/touchpad.rs` | Golden `touchpad.json` lulus, uji gesture nyata oleh pengguna |
| H3 | Alt-Tab inti: hook keyboard di thread sendiri, mesin keadaan, daftar jendela, MRU dari hook foreground, kelompok per aplikasi, aktifkan jendela | `rust/src/alttab.rs`, `rust/src/app_watch.rs` | Golden `alttab.json` lulus, urutan MRU sama dengan C# |
| H4 | Kartu Alt-Tab: kapsul kaca Direct2D, ikon, pratinjau DWM langsung, animasi spring, mode sentuh dari H2, pembaca layar | `rust/src/alttab_card.rs` | Daftar skenario tampilan disetujui pengguna |
| H5 | Rilis: `build.yml`/`release.yml` ikut membangun dan menandatangani `tyg-rs.exe`, pembaru memasang keduanya, `rust.input` jadi bawaan `1` | CI, `src/Update.cs` | Respons tidak lebih buruk dari H0, pengguna setuju |

Kode C# Alt-Tab dan Touchpad **tidak dihapus**. Kode itu tetap menjadi cadangan selama pendamping ada.

### 5.1 Hasil H0 (2026-12-03)

Diukur dengan `tests/perf-alttab.ps1` pada build C# branch ini, 30 putaran per kondisi, `TYG_DIR` terisolasi. Stempel QPC dari luar (SendInput) dipasangkan dengan stempel di dalam aplikasi (`TYG_PERF`), jadi angkanya ujung ke ujung.

| Kondisi | Tombol sampai hook (median / p95 / maks) | Tombol sampai kartu tampil (median / p95 / maks) |
|---|---|---|
| Normal | 0,15 / 0,63 / 1,30 ms | 21,9 / 34,2 / 73,8 ms |
| Tekanan GC (GC penuh tiap 50 ms) | 0,15 / 0,66 / 0,83 ms | 22,1 / 33,8 / 95,7 ms |

Kesimpulan:

- **Hook keyboard C# tidak terhambat GC.** Latensinya di bawah 1 ms, bahkan saat GC dipaksa terus. Alasan utama di bagian 1 ("hook tidak ikut berhenti saat GC") **tidak terbukti** untuk Alt-Tab.
- Biaya yang terlihat ada di **munculnya kartu**: sekitar 22 ms median (sedikit di atas satu frame 60 Hz), dengan lonjakan sesekali sampai 74–96 ms.
- Artinya H2–H4 hanya layak kalau targetnya mempercepat munculnya kartu, dan itu juga bisa dikejar dengan mengoptimalkan jalur `AltTabHost.Open` di C#. Keputusan lanjut atau tidak ada di pengguna (bagian 8).

### 5.2 Status H1 (2026-12-03)

Selesai di branch `feat/rust-stage1-shell`:

- Rust: `tyg-rs.exe --companion --parent <pid>`, mutex `Local\TygCompanion`, jendela pesan `TygCompanion`, jawaban `TygCompanionHello` (protokol 1, klaim 0). Tes integrasi menjalankan binary asli.
- C#: `src/Companion.cs` (peluncur, jabat tangan, pantau keluar, cadangan hook), `rust.input` (bawaan 0), `ApplyAltTab`/`ApplyTouchpad` mundur hanya untuk fitur yang diklaim. 11 cek baru di `VerifyAll.cs`.
- Uji nyata: jabat tangan `0x10000`; pendamping dimatikan, C# mencatat kembali ke hook sendiri; C# ditutup, pendamping keluar 16 ms kemudian; C# dibunuh paksa, pendamping keluar 36 ms kemudian. Memori pendamping 1,4 MB private.
- Catatan: C# tidak memantau `settings.ini` dari luar. Mengubah `rust.input` dengan tangan butuh restart Tyg. Pendamping yang mati tidak diluncurkan ulang otomatis. C# langsung memakai hook sendiri lagi.

## 6. Nasib pekerjaan Rust yang sudah ada

| Modul | Di jalur hybrid |
|---|---|
| `config` (settings.ini, watcher, DPAPI), `lang` | Dipakai |
| `lifecycle` (mutex, `TYG_DIR`, argumen) | Dipakai, ditambah mode `--companion` |
| `gfx` (Direct2D, DIB, present), `anim` (spring, gerak), `memory` | Dipakai untuk kartu Alt-Tab |
| `frost` (warna dari wallpaper) | Dipakai kalau material kartu butuh |
| `taskbar` | Tidak dipakai sekarang. Disimpan untuk kandidat berikutnya |
| `island_stub`, `stub_window`, `tray_icon` | Mode mandiri saja, tidak dipakai di mode pendamping |
| Tooling golden (`tests/golden/`) | Dipakai. `appmatch.json` tidak dipakai sampai ada keputusan baru |

Rencana Tahap 1 lama: Task 5 hanya diambil bagian daftar jendela dan aktifkan jendela (masuk H3). Task 6–9 (Dock, Bar atas, Start, AppMatch) **dibatalkan**. Task 10 (Alt-Tab dan Touchpad) menjadi H2–H4.

## 7. Risiko

- **Dua hook sekaligus**: kalau C# dan Rust sama-sama memasang hook, Alt-Tab bisa dobel. Dicegah dengan jabat tangan di H1. C# hanya mundur setelah pendamping menjawab.
- **Pembaruan**: pembaru wajib mengganti kedua berkas. Versi yang tidak cocok ditolak saat jabat tangan (versi ikut dikirim), lalu C# memakai hook sendiri.
- **Antivirus**: exe tak bertanda tangan yang memasang hook keyboard global mudah dicurigai. `tyg-rs.exe` ditandatangani seperti `Tyg.exe` sebelum H5.
- **C# terus berkembang**: perubahan C# di `AltTab.cs` atau `Touchpad.cs` setelah ini wajib diikuti regenerasi golden dan port ke Rust. Bagian lain C# bebas berubah tanpa menyentuh Rust.
- **Branch**: perubahan kecil C# untuk peluncur dan flag ikut branch hybrid karena satu fitur. Pekerjaan C# lain tetap di branch sendiri.

## 8. Langkah berikutnya

1. H0 dan H1 selesai (bagian 5.1 dan 5.2).
2. Keputusan pengguna berdasarkan hasil H0: lanjut H2–H4 di Rust, atau percepat munculnya kartu Alt-Tab langsung di C# dan hentikan jalur pendamping di H1.
3. Kalau lanjut: H2, H3, H4, H5 dengan pola yang sama, yaitu rencana, golden dulu, implementasi, lalu tinjauan. Ukuran keberhasilan H4: kartu tampil lebih cepat dari angka H0 di kedua kondisi.
