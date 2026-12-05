<div align="center">

<img src="docs/tyg-icon.png" width="96" height="96" alt="Ikon Tyg">

# Tyg

Dynamic island dan dock bergaya Liquid Glass untuk Windows, dibuat native dengan C# dan .NET Framework 4.8.

[![Build Tyg](https://github.com/andratyg/LiquidIsland/actions/workflows/build.yml/badge.svg)](https://github.com/andratyg/LiquidIsland/actions/workflows/build.yml)
[![Rilis Terbaru](https://img.shields.io/github/v/release/andratyg/LiquidIsland?label=rilis&color=38BDF8)](https://github.com/andratyg/LiquidIsland/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%20(.NET%204.8)-0B111E?logo=windows)](https://github.com/andratyg/LiquidIsland)
[![Lisensi GPL-3.0](https://img.shields.io/badge/lisensi-GPL--3.0-1E293B)](LICENSE)

[Unduh Tyg.exe](https://github.com/andratyg/LiquidIsland/releases/latest/download/Tyg.exe) · [Semua Rilis](https://github.com/andratyg/LiquidIsland/releases) · [Daftar Fitur](docs/fitur.md) · [Portofolio Pembuat](https://www.naraandratyaga.my.id/)

</div>

---

## Ringkasan Fitur

Tyg menyatukan kontrol layar, pemantauan agen coding, dikte suara, utilitas berkas, dan dock desktop dalam satu berkas executable.

| Area | Kemampuan Utama | Panduan |
| --- | --- | --- |
| Island & Tampilan | Posisi fleksibel (atas tengah, pojok, atau sisi kiri/kanan tegak), mode kompak (jam, tanggal, baterai, suhu), kartu Ringkasan (kuota, media, agen, sistem, catatan), garis progres cahaya, gaya tampilan siap pakai (sudut, kejernihan kaca, mode terang putih susu), animasi pegas yang mengikuti refresh layar, mata yang bisa diajak main, cuaca hidup, serta kustomisasi warna (termasuk dari wallpaper) dan paket tema. | [Paket Tema](docs/paket-tema.md) |
| Dock & Bar Atas | Bar kaca di tepi bawah serta mode Bar atas dengan pratinjau jendela Windows, pengganti `Alt+Tab` bergaya macOS dengan kartu ikon dan pratinjau langsung, telemetri (CPU, RAM GB, GPU 3D, FPS RTSS / layar, disk, kecepatan internet), jadwal sholat, catatan interaktif, Tyg Start, mode pengganti taskbar, pojok layar (hot corners), zona jendela dengan Shift+seret, dan laporan waktu layar. | [Pengaturan](docs/pengaturan.md) |
| Media & Perangkat | Kontrol putar/jeda media, pencarian serta cache lirik lokal, pengaturan volume dan perangkat audio, kecerahan layar, Wi-Fi, dan Bluetooth. | [Daftar Fitur](docs/fitur.md) |
| Suara, Rapat & AI | Dikte tahan tombol ke semua aplikasi (`whisper.cpp` offline atau API), perintah suara terus-menerus, transkrip rapat (`Ctrl+Alt+T`), rekam layar ke MP4 (`Ctrl+Alt+Shift+R`), perbaikan teks, serta asisten **Suruh Tyg**. | [Integrasi](docs/integrasi.md) |
| Agen Coding | Pemantauan sesi aktif dan kuota untuk Claude Code, Codex, Antigravity, dan Copilot CLI via hook lokal `127.0.0.1` dengan kartu izin perintah yang aman. | [Agen](docs/agen.md) |
| Utilitas Cepat | Editor screenshot (samarkan, potong, coret, OCR Windows), konversi dan kompresi PDF/media lokal, rak berkas sementara, clipboard RAM, teleprompter, dan perapih Downloads. | [Teleprompter](docs/teleprompter.md) |

Layanan **Suruh Tyg** mendukung Groq, OpenAI, Anthropic (Claude), Google Gemini, OpenRouter, DeepSeek, Mistral, Ollama, LM Studio, dan server kustom yang kompatibel. Seluruh kunci API disimpan terenkripsi menggunakan DPAPI Windows di komputer lokal.

---

## Cara Memasang

1. Unduh berkas executable tunggal [**Tyg.exe**](https://github.com/andratyg/LiquidIsland/releases/latest/download/Tyg.exe) dari halaman rilis terbaru.
2. Jalankan `Tyg.exe`. Bila Windows SmartScreen menampilkan peringatan karena rilis belum ditandatangani secara digital (Authenticode), cek keaslian berkas terlebih dahulu lewat `Get-FileHash Tyg.exe` di PowerShell dan cocokkan SHA-256-nya dengan catatan rilis atau log [GitHub Actions](.github/workflows/build.yml).
3. Atur preferensi awal lewat menu tray atau jendela **Pengaturan**. Seluruh data aplikasi, lirik, transkrip, dan paket tema tersimpan di `%APPDATA%\Tyg`.

Untuk menyambungkan pendamping HP di jaringan lokal lewat enkripsi AES-256 dan HMAC-SHA256, lihat [panduan sambungan HP](docs/hp.md).

---

## Pembaruan Otomatis (Auto-Update)

Tyg memeriksa rilis terbaru dari `andratyg/LiquidIsland` melalui HTTPS dan hanya mengunduh `Tyg.exe` saat kamu menekan tombol **Perbarui**. Sebelum mengganti aplikasi yang berjalan, Tyg mencocokkan hash SHA-256 berkas unduhan dengan digest resmi dari GitHub API. Executable lama disimpan sementara sebagai `Tyg.old.exe` hingga Tyg versi baru berhasil berjalan lalu dihapus otomatis.

Pemeriksaan pembaruan harian dapat dimatikan kapan saja dengan mengatur `update.check=0` di `%APPDATA%\Tyg\settings.ini`.

---

## Build dari Kode Sumber

Kompilasi langsung menggunakan compiler C# bawaan Windows (.NET Framework 4.8) tanpa perlu menginstal SDK tambahan:

```powershell
git clone https://github.com/andratyg/LiquidIsland.git
cd LiquidIsland
.\build.cmd
```

Skrip `build.cmd` akan mengompilasi seluruh berkas di `src\*.cs`, menyematkan `src\app.manifest` beserta ikon multi-resolusi `src\Tyg.ico`, dan menghasilkan `Tyg.exe` di folder utama. Detail skrip dan argumen CLI (`--notify`, `--run`) tersedia di [panduan skrip](docs/skrip.md).

---

## Dokumentasi

| Topik | Isi Dokumen |
| --- | --- |
| [fitur.md](docs/fitur.md) | Daftar lengkap modul, pintasan keyboard bawaan, dan cara pemakaian |
| [pengaturan.md](docs/pengaturan.md) | Penjelasan tiap kategori pengaturan dan kunci konfigurasi `settings.ini` |
| [agen.md](docs/agen.md) | Integrasi Claude Code, Codex, Antigravity, Copilot CLI, serta kartu izin |
| [integrasi.md](docs/integrasi.md) | Pengaturan mesin suara, provider AI, Kulia, Open-Meteo, dan iCal |
| [paket-tema.md](docs/paket-tema.md) | Struktur folder tema `%APPDATA%\Tyg\themes\<nama>\` dan aset visual |
| [teleprompter.md](docs/teleprompter.md) | Mode naskah melayang dan penyembunyian otomatis saat berbagi layar |
| [hp.md](docs/hp.md) | Pemasangan lewat QR lokal, notifikasi, OTP, dan pengiriman berkas HP |
| [skrip.md](docs/skrip.md) | Integrasi CLI `--notify` / `/notify` dan penjadwalan skrip lokal |
| [privasi-keamanan.md](docs/privasi-keamanan.md) | Rincian aliran data keluar, penyimpanan DPAPI, dan model ancaman |
| [performa.md](docs/performa.md) | Catatan efisiensi CPU, RAM, dan penyembunyian kaca saat diam |

---

## Pembuat & Lisensi

Dikembangkan dan dirawat oleh **Nara Andra Tyaga** (`@andratyg`).

- GitHub: [github.com/andratyg](https://github.com/andratyg)
- Portofolio: [naraandratyaga.my.id](https://www.naraandratyaga.my.id/)

Kode dirilis di bawah lisensi [GNU GPL-3.0](LICENSE). Silakan pakai, pelajari, dan ubah kodenya. Siapa pun yang membagikan Tyg atau versi ubahannya wajib menyertakan kode sumbernya di bawah lisensi yang sama, tetap mencantumkan hak cipta dan kredit pembuat, dan menandai bagian yang diubah.

Rilis sampai **v2.6.10** terbit di bawah lisensi MIT, dan salinan rilis itu tetap MIT. Semua versi sesudahnya hanya GPL-3.0.

### Nama, ikon, dan build resmi

Lisensi GPL-3.0 hanya mencakup **kode**. Nama **Tyg**, ikon, dan klaim "versi resmi" tetap milik pembuat (ketentuan tambahan GPL-3.0 pasal 7). Versi ubahan yang dibagikan ke orang lain wajib:

1. memakai nama dan ikon yang berbeda dari Tyg,
2. mencantumkan kredit *"Berbasis Tyg oleh Nara Andra Tyaga"* beserta tautan ke repo ini, dan
3. tidak mengaku atau memberi kesan dibuat, didukung, atau diterbitkan oleh Nara Andra Tyaga.

Rilis resmi hanya dibangun oleh GitHub Actions di repo ini dan hanya diterbitkan di [halaman Rilis](https://github.com/andratyg/LiquidIsland/releases). Untuk mengecek salinanmu, buka **Pengaturan › Tentang**: build resmi bertanda **Build resmi**, sedangkan build lain bertanda **Build tidak resmi**. Rincian lengkapnya ada di [NOTICE](NOTICE).
