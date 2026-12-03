# Roadmap Paritas Penuh Tyg Rust

Tanggal: 2026-12-03
Status: Digantikan oleh `2026-12-03-rust-hybrid-roadmap.md` (pengguna memilih jalur hybrid). Bagian 2, 3, dan matriks berkas tetap jadi acuan.
Melengkapi: `docs/superpowers/specs/2026-12-03-rust-migration-stage1-shell-design.md` (roadmap 4 tahap) dan `docs/superpowers/plans/2026-12-03-rust-stage1-shell.md` (rencana Tahap 1).

## 1. Tujuan

Akhirnya **semua** fitur Tyg berjalan dari binary Rust dengan perilaku yang sama seperti `Tyg.exe` C# saat ini, lalu binary Rust menggantikan C# sebagai `Tyg.exe` resmi. Dokumen ini menjawab tiga hal:

1. Apa arti "sama" secara terukur.
2. Bagaimana setiap fitur C# dijamin punya padanan Rust yang terbukti setara, bukan hanya "ada".
3. Urutan tahap dari Tahap 1 sampai cutover, dengan setiap berkas C# di `src/` sudah punya tempat.

## 2. Definisi "sama" (paritas)

Sebuah fitur dianggap setara hanya kalau lolos ketujuh lapis ini:

| Lapis | Artinya | Cara membuktikan |
|---|---|---|
| Perilaku | Input yang sama menghasilkan keluaran atau aksi yang sama | Tes golden dari C# (bagian 3.2) dan port 94 cek `tests/VerifyAll.cs` |
| Pengaturan | Setiap kunci `settings.ini` dibaca dengan bawaan, rentang, dan nilai lama yang sama | Registri kunci hasil ekstraksi C# (bagian 3.4) |
| Data | Berkas di `%APPDATA%\Tyg` bisa dibaca dan ditulis bolak-balik oleh kedua binary | Tes round-trip lintas binary (bagian 3.5) |
| Antarmuka luar | CLI, server hook agent, status line, protokol HP, berkas hook agent | Tes kontrak dengan rekaman nyata (bagian 3.6) |
| Tampilan dan gerak | Tata letak, warna, material, animasi, teks Indonesia/Inggris | Perbandingan frame `TYG_DUMP` dan daftar skenario yang dicek pengguna (bagian 3.7) |
| Aksesibilitas | Pembaca layar, navigasi keyboard, kurangi gerak, ikut terekam atau tidak | Daftar skenario Narrator/NVDA per tahap |
| Performa | CPU dan memori **tidak lebih buruk** dari C# pada kondisi yang sama | Alat ukur yang sama dengan `docs/performa.md` (bagian 3.8) |

Yang **boleh** berbeda: detail piksel karena GDI+ diganti Direct2D (antialias, hinting huruf), selama tata letak, warna, dan gerak tidak berubah secara kasatmata. Selisih seperti ini dicatat di matriks, bukan disembunyikan.

## 3. Mekanisme penjamin paritas

### 3.1 Matriks paritas

Bagian 6 memetakan **setiap** berkas `src/*.cs` (169 berkas, 70.118 baris per 2026-12-03, sinkron sampai commit `e87e24d`) ke tahap dan modul Rust. Saat dikerjakan, setiap baris mendapat status:

- `belum`: belum dikerjakan
- `ada`: kode Rust sudah ada, belum terbukti setara
- `setara`: lolos lapis yang berlaku di bagian 2
- `beda-dicatat`: ada selisih yang disengaja, alasannya ditulis di kolom catatan

Tahap tidak boleh ditutup selama ada baris tahap itu yang bukan `setara` atau `beda-dicatat`.

### 3.2 Tes golden dari C# (inti paritas perilaku)

C# adalah sumber kebenaran. Untuk logika murni, jawaban C# direkam lalu tes Rust wajib menghasilkan jawaban yang sama:

1. Tambah `tests/golden/Export.cs`: seperti `VerifyAll.cs`, memuat `Tyg.exe` lewat reflection, menjalankan fungsi murni dengan sekumpulan input, lalu menulis `rust/tests/golden/<modul>.json` berisi pasangan input dan keluaran.
2. Tes Rust membaca JSON itu dan membandingkan hasil fungsi Rust.
3. Golden diregenerasi setiap sinkronisasi C# (bagian 3.9). Perubahan golden muncul di diff, jadi perubahan perilaku C# tidak lolos diam-diam.

Kandidat golden (logika murni yang mudah dibandingkan): `Settings.ParseLine` dan tulis ulang, `desk.prev`, `Lang` (seluruh tabel), `AppMatch` (skor cari aplikasi), `StartFind` (frecency), `Touchpad` (mesin keadaan), `AltTab` (`StartKey`, urutan MRU, pengelompokan), `Reminders` (jadwal sholat Kemenag per kota dan tanggal), `Ibadah`, `Ics` (parser iCal dan pengulangan), `Qr`, `PdfLite`, `Words` (kamus, pengganti, snippet, kata pengisi), `Perintah` dan `PerintahTyg` (parser perintah Indonesia/Inggris, satuan, hitungan), `Kendali`, `OpenApp` (pencocokan nama), `AgentRisk`, `Quota` (parser status line dan log), `Adapters`, `Plan`, `Lyrics` dan `LyricOffset` (parser LRC, pengurai judul YouTube), `NotifOnce` (dedup), `NotifLists`, `Except`, `Tidy` (pemetaan jenis berkas), `Converter` (format yang tersedia per jenis berkas), `Colors` (turunan palet dan kontras), `AlbumAccent`, `Timers`, `Schedule`, `Place` (geometri pil), `Telemetry` (format teks).

### 3.3 Port `tests/VerifyAll.cs`

Ke-94 cek di `VerifyAll.cs` dan cek statis di `tests/verify.ps1` diport ke tes Rust di tahap fitur masing-masing. Satu baris di matriks menunjuk cek mana yang menjadi padanannya. Cek baru yang ditambahkan ke C# setelah ini ikut diport saat sinkronisasi.

### 3.4 Registri kunci pengaturan

Skrip `rust/tools/settings-keys.ps1` mengekstrak semua kunci dari C# (`Get("`, `GetBool("`, `GetInt("`, `Set(` beserta bawaannya) menjadi `rust/tests/golden/settings-keys.json`. Tes Rust memastikan setiap kunci punya pembaca di Rust dengan bawaan yang sama, termasuk kunci lama yang dimigrasi (`glass=0` menjadi `material=solid`, `tabs` menjadi `panel.tabs`, `dictate.engine` saat `ai.stt` kosong). Kunci yang ditulis C# tapi belum dipakai Rust **tidak boleh dihapus** dari `settings.ini`.

### 3.5 Kompatibilitas berkas data

Setiap berkas di `%APPDATA%\Tyg` punya tes round-trip: contoh yang ditulis C# dibaca Rust, ditulis ulang, lalu dibaca lagi oleh C# (lewat reflection) tanpa kehilangan isi. Berkas yang diketahui saat ini:

`settings.ini`, `catatan.md`, `shelf.txt`, `start-usage.txt`, `pengingat-sekali.txt`, `rapikan.txt`, `dikte.txt`, `naskah` dan `prompter.txt`, `obrolan.json`, `templat-chat.txt`, `statusline.json`, `lyrics\` (termasuk `offsets.txt`), `rapat\`, `themes\`, `drops\`, `whisper\`, `home\`, `tyg.log`, serta rahasia terenkripsi DPAPI `calendars.vault`, `kulia.session`, `notion.vault`, `todoist.vault`, `spotify.vault`, `phone.key`.

Rahasia DPAPI wajib dibaca Rust tanpa login ulang. Format byte-nya sudah diuji di Tahap 1 Task 1.

### 3.6 Kontrak antarmuka luar

Hal-hal ini dipakai program lain, jadi harus identik byte demi byte atau sesuai protokol:

- **CLI**: `--restore`, `--after <pid>`, `--relay <agent>`, `--notify ... [--progress n --id x]`, `--run "<cmd>"`, `--statusline`. Kode keluar dan keluaran stdout sama.
- **Server hook** `http://127.0.0.1:<agent.port>/hook` dan `/notify`: token, penolakan request dari browser, format JSON event Claude/Codex/Antigravity/Copilot, timeout izin `agent.wait`, sidik SHA-256 untuk **Selalu**. Diuji dengan rekaman event nyata dari keempat agent.
- **Berkas hook agent** yang ditulis `HookSetup` dan `AgentSetup` (`settings.json` Claude per profil, `hooks.json` Codex dan Antigravity, `settings.json` Copilot, cadangan `.bak-tyg`, pemulihan status line lama).
- **Protokol HP (Tepi Android)**: pasangan kode 12 karakter dan QR, AES-256 + HMAC-SHA256, kirim/terima berkas, OTP, izin agent. Diuji dengan rekaman paket dari APK Tepi yang asli; HP yang sudah dipasangkan ke C# tetap tersambung ke Rust tanpa pasang ulang.
- **Registry**: `HKCU\...\Run\Tyg` hanya disentuh saat cutover (bagian 5).

### 3.7 Tampilan dan gerak

- Rust mendukung `TYG_DUMP=<folder>` dengan format nama frame yang sama seperti C#. Untuk setiap skenario di daftar uji, frame C# dan Rust dibandingkan berdampingan: tata letak (posisi elemen), warna rata-rata per area, dan urutan frame animasi.
- Perbandingan piksel tepat tidak dipakai karena mesin gambarnya berbeda. Ambang selisihnya dicatat per skenario.
- Setiap tahap punya **daftar skenario** yang dicek pengguna sendiri di layar (misalnya "buka panel dengan hover, pindah ke tab Musik, lirik menyapu, klik baris lirik"). Tahap ditutup setelah pengguna menyetujui daftar itu.

### 3.8 Performa

- Alat ukur mengikuti `docs/performa.md`: salinan uji `TYG_DIR`, kondisi tenang 4 detik lalu ukur 8 detik, median beberapa putaran, C# dan Rust bergantian di mesin yang sama.
- Memori dibandingkan dengan **metrik yang sama** (private working set dan working set). Catatan: `performa.md` mencatat C# 8 MB private working set saat diam dan 11–28 MB dengan Bar atas + Dock, sedangkan spec Tahap 1 menyebut 47 MB working set. Angka pembanding C# diukur ulang di awal setiap tahap sebelum klaim penghematan dibuat.
- Gerbang per tahap: CPU dan memori Rust tidak lebih buruk dari C# di setiap kondisi tabel `performa.md` yang relevan. Target Tahap 1 (`< 25 MB` working set) tetap berlaku.

### 3.9 Sinkronisasi dengan C# yang masih berkembang

C# masih mendapat fitur baru (contoh: commit `e87e24d` menambah suhu laptop, ekstra focus mode, dan drop dari browser). Supaya paritas tidak tertinggal:

1. Header matriks mencatat commit C# terakhir yang sudah dipetakan (sekarang `e87e24d`).
2. Di awal setiap tahap dan sebelum menutupnya: jalankan `git log <commit-terakhir>..HEAD -- src/ tests/`, petakan berkas dan fitur baru ke matriks, regenerasi golden, port cek baru, lalu perbarui commit di header.
3. Fitur C# baru yang menyentuh tahap yang sudah ditutup membuka ulang baris itu di matriks.
4. Mulai Tahap 4, fitur C# dibekukan: fitur baru ditulis langsung di Rust.
5. Pekerjaan C# sebaiknya di branch sendiri, bukan di `feat/rust-stage1-shell`, supaya PR Rust tetap bisa ditinjau terpisah.

## 4. Tahapan

Setiap tahap berjalan dengan pola yang sama: spec, lalu rencana per task (seperti rencana Tahap 1), implementasi dengan tes golden lebih dulu, lalu tinjauan paritas. Ukuran tahap ditulis dalam baris C# yang dipindahkan, sebagai gambaran besarnya pekerjaan.

### Tahap 1: Fondasi dan shell desktop (sedang berjalan)

Rencana: `2026-12-03-rust-stage1-shell.md`. Task 1–3 selesai (`dc4be8c`, `8709f52`, `0da6cfd`). Task 4–10 tetap seperti di rencana.

### Tahap 1b: Melengkapi paritas Dock dan Bar atas

Rencana Tahap 1 sengaja menunda beberapa bagian Dock dan Bar atas yang **sudah ada di C#**. Karena targetnya sama persis, bagian ini dikerjakan tepat setelah Task 10, sebelum Tahap 2:

| Fitur C# | Berkas C# | Catatan |
|---|---|---|
| Animasi minimize ke ikon (`dockbar.fly`) | `WinFly.cs` | Ikut mati saat kurangi gerak |
| Angka notifikasi di ikon (`dockbar.badges`) | `DockApps.cs`, `DockPaint.cs` | Dari badge Windows |
| Kartu notifikasi dan kalender (Win+N, klik jam) | `DockCal.cs` | Rencana Tahap 1 baru membuat kalender; daftar notifikasi menunggu pembaca notifikasi Tahap 2b, jadi bagian itu ditutup di Tahap 2b |
| Win+W (cuaca), Win+X (menu), Win+T (pilih aplikasi dock dengan keyboard) | `DockKeys.cs`, `DockWeather.cs` | Win+W butuh layanan cuaca Tahap 2a |
| Daftar Wi-Fi dan masuk jaringan baru di Pengaturan cepat | `Wifi.cs`, `DockQuick.cs` | Termasuk jaringan dengan login (`Feeds.cs`, Tahap 2a) |
| Baterai perangkat Bluetooth dan nama perangkat output | `Bluetooth.cs`, `Devices.cs` | |
| Tyg Start: halaman Pengaturan Tyg, akun, menu daya, indeks Windows Search | `DockSettings.cs`, `DockStart.cs`, `StartFind.cs` | Fallback pemindaian folder tetap ada |
| Unduhan: cincin progres selama mengunduh, klik kanan buka folder | `DockStacks.cs`, `Downloads.cs` | |
| Jatuhkan berkas ke Recycle Bin dan Rak, termasuk drop dari browser | `DockInput.cs`, `DropIn.cs` | Rak penuh ada di Tahap 2a |
| Sakelar `dockbar.search`, `dockbar.taskview`, `dockbar.tray`, `dockbar.capture` | `DockLayout.cs`, `DockWindow.cs` | |
| Menu tertutup saat klik di luar | `Menus.cs` | |
| AltGr tetap mengetik di keyboard Jerman/Polandia | `AltGr.cs` | |
| Suhu laptop di bar dan widget | `Temp.cs`, `Thermal.cs` | Baru di `e87e24d` |

Widget Dock yang butuh layanan Tahap 2 (`media`, `ai`, `timer`, `weather`, `pray`, `notes`, Rak) diaktifkan di tahap layanannya, lalu baris Dock-nya ditutup di sana.

### Tahap 2a: Dynamic Island inti dan layanan sistem

Bingkai island dan semua yang tampil tanpa jaringan. Sekitar 20 ribu baris C#.

- Bingkai dan tampilan: island (notch, pil, pojok, sisi), Mini, mata, morph spring, garis cahaya, efek, panel dan tab, material Liquid/Frost/Hitam, tema, aksen, palet sendiri.
- Layanan sistem: volume dan HUD, kecerahan, perangkat output dan mixer per aplikasi, mikrofon, kamera dipakai, Caps/Num/Scroll Lock, bahasa input, flashdisk, unduhan browser, baterai dan charger, Wi-Fi login, mode rapat, berbagi layar, layar penuh, aturan per aplikasi.
- Fitur lokal: Kontrol, Timer dan fokus (termasuk ekstra `FocusMode`), pengingat sholat/minum/mata/peregangan, ibadah kustom, catatan kilat, Rak dan clipboard, preview screenshot, Ringkasan (kartu lokal), `Undo`, toast.
- Pintasan global yang bisa diubah, navigasi keyboard Ctrl+Alt+I, pengumuman pembaca layar.
- Penutup Tahap 1b: widget Dock `timer`, `pray`, `notes`, dan Rak.

### Tahap 2b: Musik, pesan, dan data online

Sekitar 12 ribu baris C#.

- Musik: kontrol media Windows, pengurai judul YouTube, lirik LRCLIB/NetEase, geser lirik per lagu, visualizer WASAPI, jendela lirik, aksen dari sampul.
- Pesan: pembaca notifikasi Windows, dedup satu banner per pesan, chip per aplikasi, klik membuka chat, pengirim prioritas, Senyap, banner Otomatis/Tyg, Tyg penerima utama.
- Data online: lapisan HTTP aman (`Sources.cs`), cuaca Open-Meteo dan peringatan hujan, Kulia, Notion, Todoist, kalender iCal, jadwal kelas dan tenggat.
- Penutup Tahap 1b: widget `media`, `weather`, Win+W, dan daftar notifikasi di kartu jam.

### Tahap 3: Pengaturan, agent coding, HP

Sekitar 15 ribu baris C#.

- Jendela Pengaturan lengkap: semua halaman di `docs/pengaturan.md`, kolom cari, ekspor/impor/setel ulang, Apa yang baru, Tur, Siapkan suara dan AI (termasuk `TYG_SIM`, `TYG_OPEN`), paket tema, warna sendiri, sketsa letak island. Menu tray dan klik kanan lengkap.
- Agent coding: server hook, `--relay`, `--notify`, `--run`, `--statusline`, pasang/lepas hook keempat agent, kartu izin dengan diff dan kunci risiko, rencana kerja, kuota keempat agent, chat ke terminal sesi, suara agent.
- HP: server LAN, pasangan kode dan QR, enkripsi, OTP, notifikasi, kirim berkas.
- Penutup Tahap 1b: widget `ai`.

### Tahap 4: Suara, AI, utilitas, dan cutover

Sekitar 17 ribu baris C#.

- Suara: dikte tahan tombol (Groq, OpenAI, kustom, whisper.cpp offline beserta unduhan model dan runtime), kamus dan snippet, Dengarkan terus, perintah bebas, transkrip rapat dua sumber, riwayat di tab Bicara.
- AI: Suruh Tyg (perintah offline dan jendela obrolan), perbaiki dan terjemahkan teks, semua layanan teks, Spotify dan lagu favorit.
- Utilitas: OCR dan salin teks dari layar, editor screenshot, ambil warna, teleprompter, cermin kamera, ubah format dan kompres (termasuk `PdfLite`), rapikan Downloads.
- Pembaruan otomatis: unduh, cek SHA-256 dan tanda tangan Authenticode, tukar, mulai ulang.
- Cutover (bagian 5).

## 5. Cutover: Rust menjadi `Tyg.exe`

Syarat masuk: semua baris matriks `setara` atau `beda-dicatat`, semua golden dan port `VerifyAll` lulus, pengguna sudah menyetujui daftar skenario semua tahap, dan performa tidak lebih buruk.

1. Binary Rust diberi nama `Tyg.exe` dengan resource versi yang melanjutkan nomor C# (`AssemblyInfo.cs`, `app.manifest`).
2. Pembaru di versi C# terakhir harus bisa memasang rilis Rust: nama aset, SHA-256, tanda tangan, dan `--after <pid>` sama. Diuji dengan menjalankan pembaru C# rilis terakhir terhadap rilis Rust uji.
3. Hook agent menyimpan lokasi `Tyg.exe`; karena nama dan lokasinya sama, hook tetap jalan. Diuji dengan keempat agent.
4. `HKCU\...\Run\Tyg`, pintasan **Pulihkan taskbar (Tyg)**, dan berkas data tidak perlu migrasi karena formatnya sudah sama.
5. `build.yml` dan `release.yml` beralih ke build Rust. Build C# tetap tersedia sebagai rilis cadangan selama satu versi.
6. Setelah satu versi tanpa laporan regresi, `src/` C# diarsipkan.

## 6. Matriks paritas per berkas C#

Sinkron sampai commit `e87e24d`. Semua status awal `belum`, kecuali yang disebut.

| Tahap | Berkas C# | Modul Rust (rencana) | Status |
|---|---|---|---|
| 1 | `Base.cs` (Settings, Spring, Anim) | `config.rs`, `anim.rs` | Settings `setara` (golden parse, baca bertipe, byte `settings.ini`); Spring/Anim `ada` |
| 1 | `Lang.cs` | `lang.rs` (tabel dihasilkan dari `Lang.cs`) | `ada`: subset Tahap 1 cocok dengan golden, 2.109 entri C# belum semua |
| 1 | `Taskbar.cs` | `taskbar.rs` | `ada` |
| 1 | `Program.cs` (`--restore`, `--after`) | `main.rs`, `lifecycle.rs` | `ada`; `--relay`, `--notify`, `--run`, `--statusline` di Tahap 3 |
| 1 | `Memory.cs` | `memory.rs` | `ada` |
| 1 | `Wallpaper.cs` | `frost.rs` | `ada` |
| 1 | `DockFrost.cs` | `frost.rs` | `beda-dicatat` (calon): C# membaca layar di belakang Dock, Rust Tahap 1 memakai wallpaper; perlu keputusan apakah kaca harus ikut jendela di belakangnya |
| 1 | `Native.cs` | tersebar per modul (`windows` crate) | |
| 1 | `Dock.cs`, `DockApps.cs`, `DockLayout.cs`, `DockPaint.cs`, `DockInput.cs`, `DockWindow.cs` | `dock.rs`, `app_watch.rs`, `telemetry.rs` | |
| 1 | `DockCard.cs` | `dock_card.rs` | |
| 1 | `DockSheet.cs` | `popups/mod.rs` | |
| 1 | `DockShell.cs` | `shell.rs`, `app_watch.rs` | |
| 1 | `DockStart.cs`, `StartFind.cs`, `AppMatch.cs` | `popups/start.rs` | |
| 1 | `DockQuick.cs`, `Awake.cs`, `WinTheme.cs`, `Mic.cs` | `popups/quick.rs` | |
| 1 | `DockCal.cs` | `popups/calendar.rs` | Daftar notifikasi di Tahap 2b |
| 1 | `DockTray.cs` | `tray_host.rs` | |
| 1 | `DockKeys.cs` | `input_thread.rs` | Win+W/X/T di Tahap 1b |
| 1 | `TopBar.cs` | `topbar.rs` | |
| 1 | `AltTab.cs` | `alttab.rs`, `input_thread.rs` | |
| 1 | `Touchpad.cs` | `input_thread.rs` | |
| 1 | `Audio.cs`, `Mixer.cs` | `audio.rs` | HUD volume di Tahap 2a |
| 1b | `WinFly.cs` | `winfly.rs` | |
| 1b | `DockStacks.cs`, `Downloads.cs` | `dock_stacks.rs`, `downloads.rs` | Progres di island di Tahap 2a |
| 1b | `DockSettings.cs` | `popups/start.rs` | |
| 1b | `DockWeather.cs` | `popups/weather.rs` | Butuh `weather.rs` Tahap 2b |
| 1b | `Wifi.cs` | `wifi.rs` | |
| 1b | `Bluetooth.cs`, `Devices.cs` | `bluetooth.rs`, `audio.rs` | |
| 1b | `DropIn.cs` | `dropin.rs` | |
| 1b | `Menus.cs` | `menu.rs` | |
| 1b | `AltGr.cs` | `input_thread.rs` | |
| 1b | `Temp.cs`, `Thermal.cs` | `thermal.rs` | |
| 2a | `Island.cs`, `Live.cs`, `Views.cs`, `Life.cs` | `island/` | |
| 2a | `Panel.cs`, `Tabs.cs`, `Parts.cs` | `island/panel.rs`, `ui/` | |
| 2a | `Kit.cs`, `KitFlow.cs`, `Ink.cs`, `Glass.cs` | `ui/`, `gfx.rs`, `frost.rs` | |
| 2a | `Theme.cs`, `Colors.cs`, `AppTint.cs` | `theme.rs` | |
| 2a | `Eyes.cs`, `EdgeLight.cs`, `Effects.cs` | `island/` | |
| 2a | `Mini.cs`, `Side.cs`, `Place.cs`, `Slots.cs` | `island/place.rs` | |
| 2a | `Except.cs`, `Share.cs`, `Meeting.cs` | `island/rules.rs` | |
| 2a | `A11y.cs`, `Keyboard.cs`, `Hotkeys.cs` | `a11y.rs`, `hotkeys.rs` | |
| 2a | `Undo.cs`, `ToastFeel.cs` | `island/toast.rs` | |
| 2a | `Overview.cs` | `island/overview.rs` | |
| 2a | `Control.cs` | `island/control.rs` | |
| 2a | `Locks.cs`, `Drives.cs`, `Feeds.cs` | `system/` | |
| 2a | `Timers.cs`, `FocusMode.cs` | `timers.rs` | |
| 2a | `Reminders.cs`, `Ibadah.cs` | `reminders.rs` | |
| 2a | `Notes.cs` | `notes.rs` | |
| 2a | `Shelf.cs`, `ShelfMore.cs`, `Clips.cs`, `Shots.cs` | `shelf.rs`, `clips.rs`, `shots.rs` | |
| 2b | `Media.cs`, `Music.cs`, `TabMusik.cs` | `media.rs`, `island/music.rs` | |
| 2b | `Lyrics.cs`, `LyricOffset.cs`, `LyricWindow.cs` | `lyrics.rs`, `lyric_window.rs` | |
| 2b | `AlbumAccent.cs` | `theme.rs` | |
| 2b | `Notifs.cs`, `NotifChips.cs`, `NotifLists.cs`, `NotifOnce.cs`, `NotifOpen.cs` | `notifs/` | |
| 2b | `Sources.cs` | `net.rs` | |
| 2b | `Weather.cs` | `weather.rs` | |
| 2b | `Kulia.cs`, `Notion.cs`, `Todoist.cs`, `Ics.cs`, `Schedule.cs` | `tasks/` | |
| 3 | `Prefs.cs`, `PrefsAi.cs`, `PrefsDikte.cs`, `PrefsDock.cs`, `PrefsIbadah.cs`, `PrefsPlace.cs`, `PrefsTabs.cs` | `prefs/` | |
| 3 | `SettingsIO.cs`, `WhatsNew.cs`, `Tour.cs`, `Siap.cs`, `Integrations.cs` | `prefs/` | |
| 3 | `Agents.cs`, `Adapters.cs`, `AgentRisk.cs`, `Plan.cs`, `Quota.cs`, `Terminal.cs`, `AgentPrompt.cs` | `agents/` | |
| 3 | `HookSetup.cs`, `AgentSetup.cs`, `Relay.cs`, `Run.cs`, `Plugin.cs`, `Sound.cs` | `agents/`, `cli.rs` | |
| 3 | `Phone.cs`, `Handset.cs`, `Qr.cs` | `phone/` | |
| 4 | `Dictate.cs`, `DictKeys.cs`, `DictPark.cs`, `Words.cs` | `dictate/` | |
| 4 | `Speech.cs`, `Hear.cs`, `Recorder.cs`, `Dengar.cs` | `voice/` | |
| 4 | `Rapat.cs` | `voice/rapat.rs` | |
| 4 | `Suruh.cs`, `SuruhChat.cs`, `Perintah.cs`, `PerintahTyg.cs`, `Kendali.cs`, `OpenApp.cs`, `Suara.cs` | `suruh/` | |
| 4 | `Ai.cs`, `Rewrite.cs`, `Putar.cs`, `Favorit.cs` | `ai/` | |
| 4 | `Ocr.cs`, `ScreenText.cs`, `Redact.cs`, `ColorPicker.cs` | `tools/` | |
| 4 | `Prompter.cs`, `Mirror.cs` | `prompter.rs`, `mirror.rs` | |
| 4 | `Converter.cs`, `ConvertPage.cs`, `ConvertView.cs`, `PdfLite.cs` | `convert/` | |
| 4 | `Tidy.cs` | `tidy.rs` | |
| 4 | `Update.cs`, `Signature.cs`, `AssemblyInfo.cs` | `update.rs`, `build.rs` | |

Cek kelengkapan matriks (harus mencetak `0`):

```powershell
$doc = Get-Content docs\superpowers\plans\2026-12-03-rust-parity-roadmap.md -Raw; (Get-ChildItem src\*.cs | Where-Object { $doc -notmatch [regex]::Escape('`' + $_.Name + '`') }).Count
```

## 7. Risiko yang sudah terlihat

| Risiko | Dampak | Penanganan |
|---|---|---|
| C# terus berubah selama migrasi | Paritas tertinggal tanpa disadari | Sinkronisasi wajib di bagian 3.9; pembekuan mulai Tahap 4 |
| Klaim hemat RAM belum terukur dengan metrik yang sama | Target bisa menyesatkan | Ukur ulang C# di awal setiap tahap (bagian 3.8) |
| API WinRT (media, notifikasi, OCR, ucapan, radio) dari Rust | Lebih banyak kode `unsafe` dan COM | Modul terpisah per API, tes integrasi di mesin nyata |
| Pengenal ucapan Windows (SAPI/WinRT) dan whisper.cpp | Perilaku sulit diuji otomatis | Rekaman audio contoh sebagai golden untuk tahap pasca-pengenalan |
| Protokol HP dan hook agent | Salah satu byte memutus sambungan | Tes kontrak dengan rekaman nyata sebelum fitur dinyatakan `setara` |
| Tampilan GDI+ vs Direct2D | Selisih piksel kecil | Perbandingan struktur dan warna, persetujuan pengguna per skenario |
| Jendela Pengaturan sangat besar (`Prefs*` sekitar 3.200 baris) | Tahap 3 lama | Dipecah per kategori halaman, tiap kategori bisa dipakai sendiri |

## 8. Langkah berikutnya

1. Pengguna menyetujui roadmap ini.
2. Lanjutkan Tahap 1 Task 4–10.
3. Sebelum Task 4: buat `tests/golden/Export.cs` dan `rust/tools/settings-keys.ps1` (bagian 3.2 dan 3.4), lalu golden pertama untuk `Settings`, `Lang`, `AppMatch`, `Touchpad`, dan `AltTab`, supaya sisa Tahap 1 langsung diuji terhadap C#.
4. Tulis rencana Tahap 1b setelah Task 10.
