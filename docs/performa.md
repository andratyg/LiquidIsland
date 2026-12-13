# Performa

[← Kembali ke README](../README.md)

Ringan. Island tidak menggambar apa pun selama tidak ada yang bergerak; bagian kecil yang hidup (visualizer, lirik, spinner, timer) digambar ulang sendiri, tepat pada refresh layar. Diukur di laptop Intel Core i3-1115G4 pada 1 November 2026, bergantian dengan versi 2.1 memakai lagu dan lirik tiruan yang sama, 45 detik per putaran, median 3 putaran:

| Kondisi | 2.1 | 2.4 |
|---|---|---|
| Musik diputar, lirik di island | 3,8% CPU | 2,6% CPU |
| Panel terbuka selagi musik diputar | 0,7% CPU | 0,6% CPU |
| Memori saat panel terbuka | sekitar 21 MB | sekitar 22 MB |

Persen CPU dihitung terhadap satu core; Task Manager membaginya lagi dengan jumlah thread, jadi angka di sana lebih kecil. Sejak 2.2, bagian yang hidup digambar tepat pada refresh layar, tanpa frame kosong di antaranya, jadi musik sekitar sepertiga lebih ringan. Di 2.5, visualizer turun ke 24 kali per detik dan penangkap suaranya hanya bangun sekali per frame. Diukur 2 November 2026 dengan menghitung siklus CPU, 2.5 dan 2.4 berjalan berdampingan: musik dengan visualizer 7% lebih ringan, island diam dengan musik 10% lebih ringan, panel terbuka sama, memori selisih 1 MB. Sambungan HP mati sampai dinyalakan; selama menyala, Tyg hanya menunggu pesan dari HP.

## Hemat daya

Pengaturan › Sistem › **Hemat daya** (`power.saver`). **Otomatis** (bawaan) menyala saat laptop tidak dicolok charger atau Penghemat energi Windows nyala; **Selalu** juga menyala saat dicas, untuk laptop yang cepat panas; **Mati** tidak pernah. Sebelumnya Tyg hanya melambat saat Penghemat energi Windows nyala.

Selama hemat daya:

- Bagian yang hidup (mata, visualizer, lirik, timer) digambar 1,5 kali lebih jarang dan ikut timer, bukan setiap refresh layar. Misalnya gerak 30 fps jadi 20 fps, visualizer 24 jadi 16 fps.
- Penangkap suara visualizer menghitung FFT tiap 63 ms, bukan 42 ms.
- Kaca island dan Dock membaca layar paling cepat tiap 600 ms (biasanya 250 ms), dan saat latar diam paling jarang tiap 6 detik (biasanya 3 detik). Kaca panel paling sering sekali per detik (biasanya 400 ms).
- Napas mata, kilau kaca saat kursor lewat, dan cuaca hidup berhenti.

Status daya dibaca paling sering tiap 2 detik. Pengaruhnya ke CPU dan suhu belum diukur; ukur dengan `TYG_FPS=1` seperti di bawah.

## 3.0: Gerak

Diukur 4 Desember 2026, panel dibuka dan ditutup tiga kali dengan kursor, `TYG_FPS=1` tanpa `TYG_DUMP`, di layar 60 Hz.

| Kondisi | Frame telat (lebih dari 25 ms) | Jeda terburuk |
|---|---|---|
| Jam lama (`DwmFlush`) | 1,4 sampai 3,4% | 32 sampai 46 ms |
| Jam vblank monitor | 0,4% | 25 ms |

`DwmFlush` kadang tidur melewati dua refresh. Island sekarang menunggu vblank monitor lewat driver (`D3DKMTWaitForVerticalBlankEvent`) di thread terpisah, dengan `DwmFlush` sebagai cadangan; `TYG_VSYNC=dwm` mengembalikan jam lama. Dock, Alt-Tab, kontrol Pengaturan, fade jendela, zona, dan pojok layar kini juga berdetak per refresh, bukan dengan timer 15 ms yang jatuh di kisi 15,6 ms dan tersendat.

Kode gambar island dikompilasi di belakang sekitar tiga detik setelah Tyg menyala (2.096 method, sekitar 1,3 detik di satu core). Hover pertama tidak lagi menunggu JIT 15 sampai 20 ms. Hanya island dan pembantu gambarnya yang dipanaskan; seluruh aplikasi menambah memori 10 MB dengan manfaat kecil.

Kurva gerak mengikuti gaya macOS: ukuran island memakai damping 0,84 (sebelumnya 0,75), switch dan segmen 0,9 tanpa pantulan, gelembung 0,78. Peregangan "jelly" saat bergerak tinggal separuh.

## 3.0: Alt-Tab

Diukur 3 Desember 2026 di laptop yang sama dengan `tests/perf-alttab.ps1`: Alt+Tab dikirim dengan SendInput, 30 putaran per kondisi, Tyg uji di `TYG_DIR` terpisah. Waktunya dari tombol ditekan sampai kartu tampil, ujung ke ujung. Sebelum dan sesudah diukur berurutan di sesi yang sama:

| Kondisi | Sebelum (median / p95 / maks) | 3.0 (median / p95 / maks) |
|---|---|---|
| Normal | 26,9 / 48,6 / 229 ms | 8,3 / 20,0 / 21,8 ms |
| GC penuh dipaksa tiap 50 ms | 26,3 / 47,7 / 138 ms | 8,2 / 24,8 / 169 ms |

Yang berubah:

- Kartu tidak ditutup lagi, hanya disembunyikan, lalu dipakai ulang di Alt-Tab berikutnya. Membuat jendela baru tiap kali makan 2 sampai 4 ms.
- Pratinjau jendela (thumbnail DWM) disimpan per jendela dan dipakai ulang. Yang jendelanya sudah tertutup dilepas.
- Frame pertama digambar tanpa memanggil DWM sama sekali. Panggilan DWM pertama setelah kartu muncul menunggu frame DWM berikutnya (8 sampai 17 ms), padahal frame pertama kartu hampir transparan. Pratinjau menyusul satu pesan kemudian, rata-rata 16 ms setelah kartu tampil, saat kartu masih memudar masuk.
- Dua menit setelah Alt-Tab terakhir, pratinjau dan kanvas kartu dilepas lagi.

Lonjakan di baris GC dipaksa adalah jeda GC itu sendiri yang jatuh di tengah pembukaan kartu; tanpa paksaan, lonjakan terbesar 21,8 ms. Mode ikon tidak memakai pratinjau. Kalau kartu tampil tanpa animasi (**Kurangi gerakan**, atau gerakan Alt-Tab dimatikan), pratinjau tetap didaftarkan di frame pertama seperti sebelumnya, karena kartu langsung tampil penuh.

## 3.0: Diam

Diukur 4 Desember 2026 di laptop yang sama, saat laptop juga dipakai bekerja. 2.6.8 dan 3.0 dijalankan bergantian dengan pengaturan bawaan, masing-masing terpisah dari Tyg yang terpasang; tiap putaran dibiarkan tenang 30 detik setelah mulai lalu diukur 30 detik diam, median 3 putaran. CPU dihitung terhadap satu inti; memori adalah private bytes. Dock digambar di luar layar dan tidak mengganti taskbar.

| Kondisi | 2.6.8 | 3.0 |
|---|---|---|
| Island diam, CPU | 0,68% | 0,47% |
| Island dan Dock diam, CPU | 0,94% | 0,94% |
| Island diam, memori | 45,3 MB | 46,1 MB |
| Island dan Dock diam, memori | 55,3 MB | 55,1 MB |

Selisih CPU masih di dalam sebaran antar putaran (0,4 sampai 2,1%). Draf pertama 3.0 memakai 2 sampai 3 MB lebih banyak: seluruh kode island (2138 metode) dikompilasi di latar supaya sentuhan pertama tidak tersendat, makan 1 sampai 1,5 detik CPU. Halaman panel sudah digambar di luar layar saat mulai, jadi sekarang hanya jalur hover, morph, dan frame yang dikompilasi: 196 metode dalam 34 ms, hemat sekitar 3 MB. Buka panel pertama tetap sama mulusnya (celah terburuk 18 sampai 21 ms, dengan dan tanpa pemanasan).

## 2.6.3

Diukur 27 November 2026 di laptop yang sama, saat laptop juga dipakai bekerja. Tyg uji berjalan terpisah dari Tyg yang terpasang, dengan pengaturan sendiri, lagu dan wallpaper tiruan, dan semua jendelanya di luar layar. Tiap kondisi dibiarkan tenang 4 detik lalu diukur 8 detik.

2.6.2.1 dan 2.6.3 dijalankan bergantian dengan alat ukur yang sama, dua kali masing-masing (median 6 putaran; panel Musik 15 putaran):

| Kondisi | 2.6.2.1 | 2.6.3 |
|---|---|---|
| Island diam | 0,7% CPU | 0,7% CPU |
| Musik, lirik di island | 2,4% CPU | 2,4% CPU |
| Musik, panel Musik terbuka | 3,5% CPU | 3,9% CPU |
| Dock tanpa widget | 0,7% CPU | 0,4% CPU |

Selisih di panel Musik masih di dalam derau: rentang putarannya 2,5–6,6% untuk 2.6.2.1 dan 2,7–5,6% untuk 2.6.3.

Fitur baru, median 9 putaran dalam pengukuran terpisah. Baris pertama diukur ulang di putaran yang sama sebagai pembanding, jadi angkanya berbeda dari tabel di atas:

| Kondisi | CPU |
|---|---|
| Musik, lirik di island | 3,3% |
| Musik, jendela lirik terbuka, latar sampul album | 1,6% |
| Musik, jendela lirik terbuka, latar kaca | 1,8% |
| Dock tanpa widget | 0,8% |
| Dock dengan widget disk dan internet | 1,2% |
| Bar atas dan Dock | 1,2% |
| Bar atas dan Dock, musik diputar | 4,1% |

Selama jendela lirik terbuka, island berhenti menyapu lirik, jadi CPU saat musik justru turun. Disk dibaca sekali semenit (0,07 ms) dan kecepatan internet tiap 2 detik (0,14 ms). Kaca bar atas dan jendela lirik dipotong dari salinan wallpaper berukuran seperempat yang hanya dibuat ulang saat wallpaper berganti. Mode **Sembunyikan bar atas otomatis** memeriksa posisi kursor 10 kali per detik, sekitar 5 µs sekali periksa, dan hanya selama mode itu menyala.

| Memori (private working set) | MB |
|---|---|
| Island diam | 8 |
| Jendela lirik terbuka | 18–22 |
| Bar atas, Dock, dan widget | 11–28 |
| Tyg terpasang setelah 12 menit dipakai (bar atas, Dock, widget sistem) | 23 |

Exe 2.6.3 berukuran 1.976 KB, naik 93 KB dari 2.6.2.1.

## 2.6.2

Diukur 17 November 2026 di laptop yang sama, saat laptop juga menjalankan pekerjaan lain (terminal dan beberapa proses build), jadi angkanya lebih berisik daripada pengukuran sebelumnya. Tiap kondisi dibiarkan tenang 4 detik lalu diukur 8 detik; angka di bawah adalah median dari 3 putaran.

| Kondisi | CPU |
|---|---|
| Island diam | 0,6% (putaran: 0,8 · 0,2 · 0,6) |
| Timer fokus di island | 2,7% (1,4 · 2,9 · 2,7) |
| Panel terbuka, rata-rata 11 tab | 1,2% (1,2 · 0,7 · 1,5) |

| Memori (private working set) | MB |
|---|---|
| Diam, setelah panel ditutup | 6 |
| Diam, sesaat setelah start | 18 |
| Panel terbuka | 18–27 |

Membuka panel dan pindah tab rata-rata 3–6 ms per frame (`TYG_FPS=1`). Saat pindah tab beruntun, frame terlama 14 ms; gambar pertama sebuah halaman bisa sampai 39 ms.

Di 2.6.2 island tidak lagi bereaksi pada gerakan kursor dan kursor teks di seluruh Windows: hanya perpindahan jendela utuh yang membangunkan kaca dan pemeriksaan Dock.

## Semua tampilan, keadaan tenang

Diukur 5 November 2026 dengan data asli (Kulia, lirik, naskah prompter): tiap tampilan diberi 4 detik untuk tenang, lalu CPU dihitung selama 8 detik.

| Kondisi | CPU |
|---|---|
| Island diam, mata mengikuti kursor | 0,2–1% |
| Mini | 0,2% |
| Panel terbuka, tab apa pun | 0–0,8% |
| Timer, stopwatch, atau fokus di island | 1,2–1,8% |
| Dikte sedang mendengar | 2,3% |

Membuka Pengaturan sekitar 120 ms, berpindah halaman 18–66 ms. Menyalin screenshot 4K kini hanya menahan island kurang dari 1 ms (sebelumnya 165 ms): thumbnail dan berkasnya dibuat di belakang.

Untuk mengukur sendiri, jalankan dengan `TYG_FPS=1`: log mencatat fps, frame lambat beserta bagiannya, dan pembagian CPU antara thread UI dan kaca. Jangan pasang `TYG_DUMP` saat mengukur, karena setiap frame yang bergerak ikut disimpan sebagai PNG dan angkanya jadi berlipat.
