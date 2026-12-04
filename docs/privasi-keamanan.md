# Privasi dan keamanan

[← Kembali ke README](../README.md)

## Privasi

Tyg hanya menghubungi layanan luar berikut, dan masing-masing bisa dimatikan. Notion, Todoist, dan kalender hanya dihubungi kalau kamu menghubungkannya sendiri:

| Layanan | Data yang dikirim | Kapan | Cara mematikan |
|---|---|---|---|
| [LRCLIB](https://lrclib.net) | Judul, artis, dan durasi lagu | Saat lagu baru diputar | **Pengaturan > Cari lirik online** |
| [NetEase Cloud Music](https://music.163.com) | Judul dan artis lagu | Saat LRCLIB sibuk atau tidak punya lirik bersinkron | **Pengaturan > Cari lirik online** |
| [Kulia](https://kulia.live) | Email, kode masuk, dan permintaan daftar tugas serta jadwalmu | Hanya kalau kamu masuk ke Kulia | Menu tray > **Kulia > Keluar dari Kulia** |
| [Notion](https://www.notion.so) | Token integrasi dan permintaan isi database yang kamu bagikan | Hanya kalau kamu menghubungkan Notion | **Pengaturan > Integrasi > Lepas** |
| [Todoist](https://todoist.com) | Token API dan permintaan daftar tugas aktif | Hanya kalau kamu menghubungkan Todoist | **Pengaturan > Integrasi > Lepas** |
| [YouTube](https://www.youtube.com) | Judul lagu yang kamu minta, sebagai pencarian; lalu videonya dibuka di browser bawaanmu | Saat kamu meminta lagu dengan judul dan Spotify Premium tidak tersambung | Jangan minta lagu dengan judul |
| [Spotify](https://developer.spotify.com) | Client ID app developer-mu, login, kata pencarian lagu yang kamu minta, dan perintah memutarnya di perangkat Spotify-mu | Hanya kalau kamu masuk di **Pengaturan > Integrasi > Spotify**; saat kamu meminta lagu dengan judul | **Pengaturan > Integrasi > Spotify > Lepas** |
| Kalender iCal | Permintaan isi kalender ke alamat yang kamu tempel | Hanya kalau kamu menambah kalender | **Pengaturan > Integrasi**, hapus kalendernya |
| [Open-Meteo](https://open-meteo.com) | Koordinat kota yang kamu pilih di Pengingat | Tiap 30 menit, hanya kalau **Cuaca dan hujan** dinyalakan | **Pengaturan > Pengingat > Cuaca dan hujan** |
| Mesin suara pilihanmu: [Groq](https://groq.com), [OpenAI](https://openai.com), atau server kustom | Rekaman suara dikte atau rapat, potongan suara setelah kata "Tyg", bahasa ucapan, dan istilah di Kamus (sebagai petunjuk ejaan) | Hanya kalau mesin suara itu dipilih dan key-nya diisi; saat kamu selesai dikte, menghentikan rekaman rapat, atau selesai mengucapkan perintah setelah "Tyg" dengan **Perintah bebas setelah Tyg** menyala | **Pengaturan > AI > Mesin suara > Offline**, atau **Lepas** key-nya |
| Layanan teks pilihanmu: Groq, OpenAI, [Anthropic](https://www.anthropic.com), Google Gemini, OpenRouter, DeepSeek, Mistral, server kustom, atau Lokal (Ollama dan LM Studio di laptop sendiri) | Ringkasan rapat: teks transkripnya. Suruh Tyg: kalimat perintahmu beserta hingga 15 pesan sebelumnya di obrolan yang sama, waktu sekarang, judul lagu yang diputar, judul tenggat terdekat, dan pengingat yang menunggu. Perbaiki dan terjemahkan: teks yang kamu blok. | Hanya saat fitur itu kamu jalankan, dan hanya kalau layanannya sudah diatur. Ollama dan LM Studio tidak keluar dari laptop. | **Lepas** key di **Pengaturan > AI**; timer, pengingat, catatan, dan hitungan tetap jalan offline |
| [Hugging Face](https://huggingface.co/ggerganov/whisper.cpp) dan GitHub ([whisper.cpp](https://github.com/ggml-org/whisper.cpp)) | Permintaan unduh model dan program whisper.cpp | Hanya saat kamu klik **Unduh** di **Pengaturan > AI** atau **Pengaturan > Siapkan suara dan AI** | Tidak mengunduh |
| GitHub | Permintaan rilis terbaru beserta SHA-256 `Tyg.exe`. Exe baru hanya diunduh saat kamu klik **Perbarui**. | Sekali sehari, dan saat **Cek pembaruan** diklik | `update.check=0` di `settings.ini` |

- Isi pesan, data agent, dan isi layar tidak pernah dikirim ke layanan luar. Mode berbagi layar hanya membaca judul dan kelas jendela yang terlihat, selama mikrofon dipakai. Server hook hanya bisa dijangkau dari komputer ini.
- Sambungan HP hanya berjalan di jaringan lokal, antara laptop dan HP yang kamu pasangkan, tanpa server perantara. Yang lewat: baterai HP, notifikasi pesan (isinya mengikuti setelan isi pesan di HP), kode OTP beserta nama aplikasinya, berkas yang kamu kirim, dan permintaan izin agen. Teks notifikasi lain tidak pernah dikirim.
- Lirik yang ditemukan disimpan di `%APPDATA%\Tyg\lyrics` supaya tidak diambil ulang.
- Efek kaca membaca layar di belakang island untuk membuat latar buramnya. Karena itu island tidak ikut terekam saat screenshot atau screen share. Nyalakan **Tampil di rekaman layar** di Pengaturan kalau island perlu ikut terekam. Selama teleprompter berjalan, island selalu disembunyikan dari rekaman.
- Naskah teleprompter hanya disimpan di komputer ini.
- Riwayat clipboard hanya ada di memori dan hilang saat Tyg ditutup atau fiturnya dimatikan. Teks yang ditandai rahasia oleh pengelola kata sandi tidak dicatat.
- Dock membaca judul jendela, jalur exe, ikon, dan ID aplikasi yang sedang terbuka, beban CPU dan RAM, beban GPU 3D lokal lewat Windows PDH, serta FPS dari shared memory lokal RivaTuner (`RTSSSharedMemoryV2`, jika RTSS berjalan) hanya di laptop ini untuk menggambar dirinya. Catatan kilat disimpan lokal di `%APPDATA%\Tyg\catatan.md`. Kaca dock dibuat dari salinan layar di belakangnya yang diperkecil dan diburamkan, tidak disimpan. Pratinjau jendela memakai thumbnail langsung dari Windows, tanpa menangkap atau menyimpan gambar.
- Saat dock menggantikan taskbar, ikon tray dari aplikasi lewat Tyg lalu diteruskan ke Explorer seperti biasa. Tyg hanya menyimpan salinan ikon dan tooltip-nya di memori untuk digambar.
- **Tyg penerima utama** dan **Ganti taskbar Windows** mengubah setelan Windows milikmu sendiri (banner per aplikasi, dan taskbar disembunyikan otomatis). Tyg mencatat keadaan semula dan mengembalikannya saat opsinya dimatikan, saat Tyg keluar, atau saat Tyg dibuka lagi setelah berhenti mendadak.
- Progres unduhan hanya membaca nama dan ukuran berkas sementara di folder Downloads.
- Suhu laptop dibaca di laptop ini saja: zona termal ACPI lewat Windows PDH, `nvml.dll` NVIDIA, atau WMI LibreHardwareMonitor/OpenHardwareMonitor yang sedang berjalan. Tidak ada yang dikirim keluar.
- Gambar yang diseret dari browser disimpan sebagai berkas di `%APPDATA%\Tyg\drops` dan dihapus otomatis setelah 7 hari.
- Rak hanya menyimpan jalur berkas, di memori, dan hilang saat Tyg ditutup. Kalau **Simpan isi rak** dinyalakan, jalurnya disimpan di `shelf.txt` di folder data.
- **Teks** di preview screenshot dibaca oleh OCR bawaan Windows di laptop ini; tombolnya hanya muncul kalau Windows punya bahasa OCR yang terpasang.
- Ubah format berjalan di laptop ini. Berkasmu tidak dikirim ke mana pun; ffmpeg, LibreOffice, Pandoc, dan Microsoft Word (untuk PDF ke DOCX dan TXT) dijalankan dari yang sudah terpasang, Word tanpa jendela dan dengan makro dimatikan. Kompres dan gabung PDF dikerjakan Tyg sendiri, dan OCR memakai mesin OCR bawaan Windows di laptop ini. Riwayat di tab Ubah hanya ada di memori.
- Jadwal sholat dihitung di laptop ini. Pengingat minum, mata, dan peregangan hanya membaca kapan terakhir ada input keyboard atau mouse, untuk tahu kamu sedang di depan laptop.
- Kecerahan, perangkat audio, Wi-Fi, dan Bluetooth diatur lewat API Windows di laptop ini.
- Dikte merekam mikrofon hanya selama tombol dikte ditahan, atau sampai kamu menyelesaikan dikte tanpa tangan. Rekamannya ada di memori dan dibuang setelah teksnya jadi. Dengan mesin offline, rekaman tidak keluar dari laptop ini; whisper.cpp membacanya dari berkas sementara yang langsung dihapus. Teks yang ditempel otomatis ditandai supaya tidak masuk riwayat clipboard Windows maupun riwayat clipboard Tyg. Kamus, pengganti, dan snippet ada di `dikte.txt` di folder data, dan hitungan kata hanya di `settings.ini`.
- Selama Dikte menyala, Tyg memasang hook keyboard untuk tahu kapan tombol dikte ditahan. Hook itu hanya memperhatikan tombol dikte, Esc, dan apakah tombol lain ikut ditekan (supaya Ctrl+C tidak dianggap dikte); tidak ada ketikan yang dicatat atau disimpan. Mematikan Dikte melepas hook-nya.
- Selama **Tombol volume** di Pengaturan › Sistem nyala (bawaan), hook keyboard hanya memperhatikan tombol Volume naik, Volume turun, dan Mute; tombol itu diganti Tyg dengan mengubah volume speaker langsung, sisanya diteruskan tanpa dibaca. Tidak ada ketikan yang dicatat atau disimpan. Mematikan opsinya langsung melepas hook tersebut.
- Selama **Pop-up kecerahan Windows** di Pengaturan › Sistem nyala (bawaan), Tyg memperhatikan jendela yang baru tampil, tanpa membaca isinya. Hanya pop-up kecerahan dan volume milik explorer yang disembunyikan; jendela lain tidak disentuh. Mematikan opsinya langsung melepas pemantauan tersebut, dan pop-up Windows kembali seperti biasa.
- Selama **Pengganti Alt+Tab gaya macOS** aktif, hook keyboard hanya memperhatikan `Alt+Tab`, panah/Home/End/Enter/Esc saat kapsul terbuka, dan pelepas tombol `Alt`; ketikan biasa maupun pintasan aplikasi lain diteruskan langsung dan tidak pernah dicatat atau disimpan. Mematikan opsinya di Pengaturan › Dock langsung melepas hook tersebut.
- Saat **Gestur 3 jari touchpad** aktif (otomatis ketika taskbar diganti atau saat disetel ke `Selalu`), Tyg membaca Raw Input Precision Touchpad Windows (`UsagePage 0x0D / Usage 0x05`) hanya untuk mengenali geser 3 jari (kiri, kanan, atas, bawah) secara lokal di memori; posisi sentuhan maupun masukan 1, 2, atau 4 jari tidak pernah dicatat atau disimpan, dan mengubah setelannya ke `Mati` langsung melepas pendaftaran Raw Input tersebut.
- Rekaman rapat ditulis ke `%APPDATA%\Tyg\rapat\sementara` selama berjalan dan dihapus setelah transkrip jadi, juga saat rekaman dibatalkan. Transkripnya disimpan sebagai Markdown di `%APPDATA%\Tyg\rapat`.
- Suara UI dibuat oleh Tyg sendiri, tanpa unduhan, dan disimpan sebagai berkas WAV kecil di folder `ui-sounds` di folder data. Berkasnya dibuat ulang saat volume diubah.
- Waktu layar mati sampai kamu menyalakannya. Selama menyala, Tyg mencatat nama exe aplikasi di depan, nama tampilnya, dan jumlah detiknya, tanpa judul jendela atau isi apa pun, di `waktu-layar\YYYY-MM-DD.txt` di folder data. Waktu saat terkunci, layar mati, diam lebih dari 2 menit, atau Tyg sendiri di depan tidak dihitung. Berkas yang berumur 30 hari dihapus otomatis, dan **Hapus riwayat waktu layar** di Pengaturan › Sistem menghapus semuanya. Tidak ada yang dikirim ke mana pun.
- Pengingat dari Suruh Tyg disimpan di `pengingat-sekali.txt` di folder data dan dihapus begitu muncul. Riwayat dikte dan perintah di tab Bicara hanya ada di memori.
- Obrolan Suruh Tyg (200 pesan terakhir) disimpan di `obrolan.json` di folder data, hanya di laptop ini. **Obrolan baru** mengosongkannya.
- Layanan teks di Suruh Tyg hanya bisa memanggil aksi yang sudah ditentukan: pengingat, timer, catatan, tugas, musik, volume, membuka aplikasi yang terdaftar di Start, memutar lagu dari judulnya (YouTube di browser, atau Spotify kalau tersambung), Wi-Fi, Bluetooth, mode gelap, kecerahan, mikrofon, Senyap, Terjaga, kunci layar, dan jawaban. Nama aplikasi dicocokkan dengan daftar Start; tidak ada jalur berkas, argumen, atau perintah shell yang bisa dijalankan dari jawabannya.
- Saat kamu meminta lagu dari YouTube, Tyg menjeda media lain yang sedang main, lalu mencari tab YouTube yang sedang memutar lagu (atau yang dibuka Tyg sebelumnya) di browser bawaanmu, dengan membaca judul tab lewat UI Automation Windows. Kalau ketemu, Tyg memilih tab itu, menekan Ctrl+L, memastikan yang terfokus memang bilah alamat, mengisi alamat video baru, lalu Enter; kalau bilah alamat tidak terfokus, Tyg tidak mengetik apa pun. Setelah itu fokus dikembalikan ke aplikasi yang sedang kamu pakai, dan browser diminimalkan lagi kalau tadinya diminimalkan atau belum terbuka. Tab YouTube lain yang sedang dijeda tidak disentuh. Judul tab hanya dibaca saat itu dan tidak disimpan.
- **Dengarkan terus** mengenali perintah dengan pengenal ucapan bawaan Windows di laptop ini. Selama menyala, 20 detik terakhir suara mikrofon ada di memori dan terus ditimpa, tidak pernah disimpan ke disk, supaya kalimat setelah "Tyg" bisa dipotong utuh. Mati saat mikrofon dimatikan, saat aplikasi lain memakai mikrofon, saat dikte, dan saat rekam rapat.
- **Pasang** di **Pengaturan > Siapkan suara dan AI** menjalankan `Add-WindowsCapability` bawaan Windows untuk pengenal ucapan Inggris (`Language.Basic` dan `Language.Speech` en-US) dengan hak administrator, setelah kamu menyetujui prompt UAC. Tidak ada perintah lain yang dijalankan dengan hak itu.
- **Perintah bebas setelah Tyg** mati secara bawaan. Kalau dinyalakan, hanya potongan suara dari kata "Tyg" sampai kamu diam (paling lama 12 detik) yang ditranskrip oleh mesin suara pilihanmu. Dengan mesin offline, potongan itu tidak keluar dari laptop ini. Teks transkripnya tidak dicatat di log kecuali `listen.debug=1`.
- Semua pengaturan dan cache ada di `%APPDATA%\Tyg`.

## Keamanan

- Server hook hanya mendengarkan di `127.0.0.1`, jadi tidak bisa dijangkau dari jaringan, dan memegang portnya secara eksklusif. Setiap request wajib membawa token acak 48 karakter, dan request yang datang dari browser ditolak. Token diperiksa sebelum isi request dibaca, koneksi serentak dibatasi, dan request yang tidak selesai dalam 10 detik diputus.
- Port acak per instalasi membuat pengguna Windows lain di komputer yang sama sulit menebak dan menyerobot port saat Tyg tidak berjalan. Model ancamannya: program lain yang berjalan sebagai akunmu sendiri tetap bisa mengubah config agent secara langsung, jadi Tyg tidak berusaha melindungi dari itu.
- Kartu izin menampilkan perintah atau isi perubahan berkas secara utuh. **Izinkan** terkunci sampai isi yang lebih dari 10 baris digulir habis, terkunci permanen bila teksnya terlalu panjang untuk island, dan juga selama 0,8 detik pertama setelah kartu muncul supaya klik yang kebetulan mendarat di sana tidak ikut mengizinkan.
- Kalau Tyg tidak jalan atau tidak menjawab, agent kembali ke prompt izinnya sendiri. Tyg tidak pernah mengizinkan apa pun tanpa klikmu.
- Tautan tugas Kulia hanya dibuka kalau alamatnya `http` atau `https`.
- Key semua layanan AI disimpan terenkripsi dengan DPAPI untuk akun Windows-mu (`groq.key` dan `ai-<layanan>.key`), sama seperti token integrasi, dan tidak ikut ekspor pengaturan. Alamat server kustom hanya diterima kalau `https://`, atau `http://` untuk localhost.
- Rapikan Downloads hanya memindah berkas di tingkat teratas Downloads, tidak pernah menimpa atau menghapus berkas, dan mencatat pindahannya di `rapikan.txt` supaya bisa diurungkan selama satu jam.
- Banner pesan membaca pengaturan notifikasi Windows per aplikasi (`ShowBanner`, `Enabled`) tanpa mengubahnya.
- Permintaan agent yang berisiko (hapus massal, unduh lalu jalankan, menyentuh `.env` atau kunci, push paksa) tidak bisa diizinkan "selalu" dan tidak ikut izin "selalu" yang sudah ada.
- whisper.cpp (rilis `b5454`) dan model offline dicek SHA-256-nya terhadap nilai yang tertanam di Tyg sebelum dipakai. Berkas yang tidak cocok dihapus dan tidak pernah dijalankan.
- Tidak ada pembaruan diam-diam. Exe hanya berubah saat kamu klik **Perbarui**. Tyg hanya menerima `Tyg.exe` dari alamat rilis repo ini, mengunduhnya lewat HTTPS, lalu mencocokkan SHA-256-nya dengan digest yang dicatat GitHub untuk berkas itu. Kalau tidak cocok, exe lama tidak disentuh dan halaman rilis dibuka. Exe lama disimpan sebagai `Tyg.old.exe` sampai Tyg baru jalan, lalu dihapus. Kalau folder exe tidak bisa ditulis (misalnya di Program Files), Tyg membuka halaman rilis. Begitu rilis Tyg ditandatangani (Authenticode), exe baru juga wajib bertanda tangan sah dari penerbit yang sama dengan exe yang sedang jalan.
- `Tyg.exe --notify` dan `/notify` dijaga token yang sama dengan hook agent. Teks dari skrip dibersihkan dari karakter kontrol, dipotong panjangnya, dan dibatasi satu toast per setengah detik.
- **Chat** di tab Agen hanya mengetik setelah Windows memastikan terminal sesi itu sudah di depan, dan memeriksanya lagi tepat sebelum mengetik.
- `settings.ini` dan sesi Kulia ditulis lewat berkas sementara lalu ditukar, jadi tidak pernah setengah tertulis.
- Rak menolak jalur jaringan (UNC) dan berkas pintasan (`.lnk`, `.url`, `.scf`, `.library-ms`, `.searchConnector-ms`), karena ikonnya bisa memicu koneksi keluar.
- Sambungan HP mati sampai kamu menyalakannya. Kunci dibuat dari kode pasangan (PBKDF2-SHA256, 60.000 putaran) dan disimpan dengan DPAPI. Setiap pesan dienkripsi AES-256 dan ditandatangani HMAC-SHA256 beserta waktu dan nonce, jadi pesan yang diubah atau diputar ulang ditolak. Berkas dari HP disimpan dengan nama yang dibersihkan dan ditandai sebagai unduhan, sehingga SmartScreen tetap memeriksanya sebelum dijalankan. Tyg tidak pernah menjalankan apa pun yang datang dari HP.
- Menemukan celah? Laporkan secara privat lewat tab **Security > Report a vulnerability** di repo ini, jangan lewat issue publik.

## Tanda tangan kode

Rilis Tyg belum ditandatangani, karena itu SmartScreen bisa memperingatkan saat pertama dijalankan. Cara memastikan exe yang kamu pegang asli:

- Setiap exe rilis dibangun dari repo ini oleh [GitHub Actions](../.github/workflows/build.yml).
- SHA-256 tertulis di catatan setiap rilis, dan GitHub mencatat digest yang sama untuk berkasnya. Cek dengan `Get-FileHash Tyg.exe` di PowerShell.
- Atau build sendiri dari sumbernya (lihat [Build sendiri](../README.md#build-sendiri)).

Tyg tidak mengirim data apa pun ke luar kecuali ke layanan di bagian [Privasi](privasi-keamanan.md#privasi), dan semuanya bisa dimatikan.
