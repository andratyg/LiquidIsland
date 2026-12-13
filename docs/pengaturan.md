# Pengaturan

[← Kembali ke README](../README.md)

Klik ikon gear di pojok kanan atas panel, atau klik kanan ikon Tyg lalu **Pengaturan**. Jendelanya punya kolom cari dan bagian di samping; setiap perubahan langsung berlaku tanpa perlu menyimpan.

Seperti System Settings di macOS, setiap halaman punya baris sendiri di samping, dengan ikon berwarna, dikelompokkan di bawah label **Umum**, **Tampilan**, **Dynamic Island**, **Dock dan taskbar**, **Fitur**, dan **Bantuan**. Cukup satu klik untuk membuka halaman mana pun; baris yang terbuka disorot dengan warna aksen. Jendela langsung membuka halaman **Dasar**. Judul halaman menunjukkan kategorinya, misalnya **Dynamic Island › Ringkasan**; klik nama kategori di judul itu atau tekan **Alt+←** untuk melihat semua halaman kategori itu beserta keterangan singkatnya.

### Umum

- **Dasar**: bahasa, format jam (24 jam, atau 12 jam dengan am/pm; jam besar di island tanpa am/pm), mulai bersama Windows (juga tersedia di menu klik kanan tray, otomatis menyinkronkan lokasi `Tyg.exe` dan status Startup Windows), cek versi baru, folder data, ekspor dan impor pengaturan (token agent, port, pasangan HP, dan sesi Kulia tidak pernah ikut; impor hanya menerima kunci yang dikenal Tyg; dikte dan lagu favorit ikut, hitungan kata tidak), serta setel ulang pengaturan dengan integrasi, agen, dan HP tetap tersambung.
- **Siapkan suara dan AI**: status mikrofon (dengan **Buka izin** kalau izin mikrofon Windows mati, atau **Nyalakan** kalau mikrofon dimatikan), mesin dikte (dengan **Unduh runtime** kalau mesin offline butuh Visual C++ runtime), dan layanan teks. Selama dikte atau layanan teks belum siap, **Pilih cara** memandu langkah demi langkah lewat Groq, Offline, Ollama, atau Lainnya (OpenAI, Claude, Gemini, OpenRouter, DeepSeek, Mistral); setelah key disimpan, hanya bagian yang belum jalan yang dipindah ke layanan itu. Halaman ini dicek ulang setiap jendela Pengaturan kembali aktif.
- **AI**: baris panduan ke Siapkan suara dan AI (**Belum siap** dan **Buka panduan** kalau ada yang kurang), layanan teks untuk ringkasan rapat, Suruh Tyg, dan perbaiki atau terjemahkan teks; key, tombol Tes, dan model tiap layanan; alamat server kustom; mesin suara (Groq, OpenAI, kustom, atau offline) beserta unduhan model offline.
- **HP**: hubungkan HP lewat kode pasangan, ganti HP, serta pilih apakah notifikasi pesan dan kode OTP dari HP ditampilkan.
- **Integrasi**: Kulia, Notion, Todoist, dan kalender iCal untuk tab Tugas dan Jadwal, dengan tautan **Buat token Notion** dan **Ambil token Todoist**; serta Spotify (Client ID dari **Dashboard Spotify**, butuh akun Premium) supaya lagu yang diminta lewat Suruh Tyg main di Spotify.

### Tampilan

- **Tema dan warna**: tema (gelap, terang, atau otomatis mengikuti mode aplikasi Windows), material (Liquid, Frost, Hitam), aksen (termasuk **Sian Tyg** dan dari sampul album: warna paling mencolok di sampul lagu yang diputar, diterangkan atau digelapkan sampai terbaca di island; dan dari wallpaper: warna paling mencolok di gambar desktop monitor island, ikut berganti saat wallpaper atau slideshow berganti; setiap pergantian aksen berpindah halus sekitar 0,4 detik di island, Dock, dan Bar atas, atau langsung kalau Kurangi gerak menyala), preset warna siap pakai, serta warna sendiri (pilih latar, teks, dan aksen dari preset, ambil dari layar, atau warna bebas; warna lain diturunkan dari ketiganya secara otomatis, kontras teks ditampilkan, dan hasilnya bisa disimpan jadi paket tema).
- **Paket tema**: paket, suara sapaan paket, dan folder paket.

### Dynamic Island

- **Letak dan bentuk**: letak lewat sketsa layar (atas tengah, pojok kiri atas, pojok kanan atas, sisi kiri, sisi kanan; di sisi kiri dan kanan island berdiri tegak dan panelnya mekar ke samping), lalu geser, jarak dari pojok, atau tinggi sesuai letaknya; menempel di tepi layar, garis cahaya, lebar panel, layar, dan sisakan ruang di tepi atas. Panel terbuka sebentar selama diatur supaya hasilnya terlihat.
- **Perilaku**: mode (Normal, Mini, Otomatis), notifikasi saat Mini, buka panel dengan arahkan kursor atau klik beserta jedanya, dan aplikasi yang membuat island menyingkir atau menahan notifikasi saat jendelanya di depan.
- **Saat diam**: wajah saat diam (mata atau jam), sapa saat kembali (setelah terkunci 1 jam atau lebih, mata bangun lalu island menyapa dengan cuaca dan kelas berikutnya, paling sering sekali per 3 jam, ditahan saat layar penuh, Senyap, rapat, atau berbagi layar), animasi cas (kilau dan lingkaran di toast baterai saat charger dicolok, dicabut, atau baterai penuh), suara UI dan volumenya (mati bawaan), serta isi kiri dan kanan (kosong, jam, tanggal, baterai, cuaca).
- **Mata**: pratinjau hidup (mata berkedip, melirik, dan mengikuti kursor; klik untuk mencolek, atau tekan tombol Senang, Kaget, Kedip sebelah, Lirik, Sedih, Cemas, Pusing, Ngantuk, Tidur, Fokus, Lesu, Irama, Sayang, Berbinar, dan Penasaran untuk mencoba tiap ekspresi). Tampilan: gaya mata lewat kartu bergambar (Klasik, Lensa, Titik, Piksel), warna (ikut tema, ikut aksen, atau warna sendiri), ukuran, dan jarak. Ekspresi: kekuatan (Halus, Normal, Kuat) dan lama ditahan (Singkat, Normal, Lama). Perilaku: kedipan (Jarang, Normal, Sering), lirikan acak, ekspresi sendiri (sesekali penasaran, melirik, tersenyum, atau mengedip sendiri tiap satu sampai dua menit saat island diam; berhenti saat Hemat daya), ikuti kursor, main dengan mata, ngantuk dan tidur (mengantuk larut malam atau saat ditinggal, tidur dengan zzz setelah 5, 10, 15, atau 30 menit, kaget saat kamu kembali), ikut irama musik (mati bawaan), dan reaksi ke kejadian.
- **Ringkasan**: urutan kartu (Otomatis: yang sedang berjalan naik; atau Sesuai daftar) dan kartu yang tampil beserta urutannya: kuota AI, musik, agen, timer, kuliah, pesan, rak, cuaca, baterai, clipboard, sholat, sistem, dan catatan. Klik kanan kartu di Ringkasan untuk menyembunyikannya.
- **Tab panel**: gaya tab (otomatis, ikon, titik), pindah tab dengan klik atau cukup diarahkan kursor (gulir roda mouse selalu bisa), tab yang terbuka pertama, serta tab yang tampil beserta urutannya (seret pegangan di kiri ikon, atau fokuskan lalu tekan panah atas dan bawah).

### Dock

- **Dock**: tampilan desktop (Biasa atau Bar atas, dengan tombol jendela macOS, opsi menu aplikasi, disk, kecepatan internet, sistem, GPU, dan FPS / Layar di bar), lalu bar aplikasi dan widget di tepi bawah, mati sampai dinyalakan. Ganti taskbar Windows (Start, tray, Quick Settings, dan jam pindah ke dock; taskbar kembali saat dimatikan), bentuk (mengambang atau selebar layar), ukuran ikon, perbesar saat disorot, sembunyikan dock (selalu tampil, otomatis, atau saat tertutup jendela), tetap tampil di desktop kosong, tampil di rekaman layar, sisakan ruang, pratinjau jendela, **Gestur 3 jari touchpad** (Mati, Otomatis saat mengganti taskbar, atau Selalu), bagian **Alt+Tab** (**Pengganti Alt+Tab gaya macOS**, tombol **Pratinjau**, **Pengelompokan Alt+Tab** Per jendela atau Per aplikasi, **Bentuk** Kartu/Ikon/Grid, **Ukuran** 70–140%, **Sudut** 0–32 px, **Kartu per baris** 3–10, **Animasi** Timbul/Pudar/Zoom/Tanpa, **Posisi** Tengah/Atas/Bawah, dan **Layar tampil** Jendela aktif/Kursor/Layar utama), angka notifikasi, tombol cari dan semua jendela, tombol Windows membuka Tyg Start, widget (termasuk sakelar tampilkan saat Bar atas: jam, musik, kuota AI dan agen, timer, cuaca, baterai, CPU dan RAM, GPU, FPS / Layar, disk, kecepatan internet, sholat, catatan), dan aplikasi tersemat.

### Fitur

- **Musik**: lirik di island, jendela lirik, lirik online, visualizer, dan lagu favorit (tautan YouTube yang diputar saat kamu bilang "putar lagu biasa").
- **Pesan**: notifikasi pesan dan isinya, aplikasi chat tambahan, pengirim prioritas (nama atau kata yang tetap muncul saat Senyap dan rapat). Banner pesan (Otomatis atau Tyg) dan mode berbagi layar (Otomatis, Nyala, Mati). **Tyg penerima utama** mematikan banner Windows untuk aplikasi chat, panggilan, dan Snipping Tool sekali klik (notifikasinya tetap di pusat notifikasi untuk dibaca Tyg), dan **Kembalikan banner Windows** membatalkannya.
- **Sistem**: HUD Caps Lock, Num Lock dan Scroll Lock, bahasa input, tombol volume (HUD Tyg menggantikan pop-up volume Windows); pengingat cabut charger di 80, 85, atau 90%, flashdisk; suhu laptop (peringatan panas berlebih, satuan °C atau °F, batas 70 sampai 95°C, ingatkan lagi tiap 1, 3, 5, atau 10 menit, suara, dan tombol uji); kelas yang berlangsung, progres unduhan, mode rapat.
- **Rak dan berkas**: rak berkas, simpan isi rak, kosongkan rak otomatis; ubah format, riwayat clipboard, preview screenshot.
- **Agen**: hubungkan atau lepas tiap agent, satu sakelar **Kuota agent** untuk kuota semua agent, suara saat agen minta izin atau selesai dan saat `--run` selesai (suara bawaan Windows, diam saat Senyap atau layar penuh), port server hook (termasuk **Ganti port acak**), dan berapa lama izin ditahan.
- **Dikte**: nyalakan dikte, tombol yang ditahan (Ctrl kanan atau Alt kanan), bahasa ucapan, mesin dikte (diatur di halaman AI; tombol **Siapkan** muncul kalau belum siap), kamus dan snippet, buang kata pengisi, perintah baris baru, gaya per aplikasi, kecilkan musik, rekam rapat, ringkasan dan to-do, folder transkrip, serta hitungan kata.
- **Pengingat**: sholat (kota dan menit sebelum), cuaca dan hujan, cuaca hidup di island (efek halus sesuai cuaca kota saat island diam; diam di tempat saat Kurangi gerak, Penghemat baterai, atau kursor di atas island), minum (selang dan target), istirahat mata, peregangan, lama istirahat fokus, tahan notifikasi saat fokus, siklus fokus otomatis dan istirahat panjang, penjaga fokus beserta daftar aplikasi pengganggu.

### Bantuan

- **Aksesibilitas**: tampil di rekaman layar, umumkan ke pembaca layar, kurangi gerak, gerak (Tenang tanpa pantulan, Bawaan, atau Lincah), Senyap, dan Senyap ikut Jangan ganggu Windows.
- **Pintasan**: ganti atau kosongkan setiap pintasan, termasuk pintasan teleprompter. Klik pintasannya lalu tekan kombinasi baru (Backspace mengosongkan, Esc batal). Kombinasi yang sudah dipakai aplikasi lain ditolak saat itu juga, dan saat Tyg dibuka island memberi tahu kalau ada pintasan yang direbut aplikasi lain. **Kembalikan** memasang lagi semua pintasan bawaan. Di keyboard yang punya AltGr (misalnya Jerman atau Polandia), AltGr tetap mengetik karakternya walau kombinasinya sama dengan pintasan Ctrl+Alt Tyg.
- **Tentang**: versi, cek pembaruan, **Apa yang baru**, ulangi **Tur Tyg**, info pembuat dan tautan portofolio, serta **Dukung Tyg**: tombol **Tampilkan QRIS** membuka QRIS Andra untuk dipindai dari e-wallet atau m-banking apa saja, dengan tombol **Simpan gambar**.

Island yang ikut terekam tidak bisa memakai efek kaca, karena kaca membaca layar di belakangnya dan akan ikut membaca dirinya sendiri. Selama opsi itu menyala, latarnya polos.

## Pengaturan lanjutan

Semua kunci di `%APPDATA%\Tyg\settings.ini` (ubah saat Tyg tidak berjalan):

| Kunci | Bawaan | Fungsi |
|---|---|---|
| `material` | `liquid` | `liquid`, `frost`, atau `solid` (hitam pekat). Kunci lama `glass=0` dibaca sebagai `solid` |
| `look.round` | `bawaan` | Sudut panel, kartu, dan Dock: `tegas`, `bawaan`, atau `bulat`. Pil tetap bulat penuh |
| `look.clear` | `bawaan` | Kejernihan kaca: `pekat`, `bawaan`, atau `bening`. Batas kontras teks tetap berlaku; tidak berpengaruh pada material `solid` |
| `theme` | `gelap` | `gelap`, `terang`, atau `otomatis` (mengikuti mode aplikasi Windows) |
| `lyrics` | `1` | Lirik tersinkron di island |
| `lyrics.online` | `1` | Cari lirik di LRCLIB dan NetEase |
| `lyrics.win` | `0` | Jendela lirik terpisah; selama terbuka, island tidak menampilkan lirik |
| `lyrics.win.top` | `1` | Jendela lirik selalu di atas jendela lain |
| `lyrics.win.look` | `album` | Latar jendela lirik: `album`, `kaca` (wallpaper di belakangnya, blur tipis), atau `tembus` |
| `lyrics.win.text` | `100` | Ukuran huruf jendela lirik, persen (80–160) |
| `lyrics.win.at` | kosong | Posisi dan ukuran jendela lirik dalam piksel: `x,y,lebar,tinggi` |
| `visualizer` | `1` | Visualizer musik |
| `music.view` | `auto` | `auto`, `lyrics`, atau `album` |
| `notif` | `1` | Notifikasi pesan |
| `notif.content` | `1` | Tampilkan isi pesan |
| `notif.apps` | kosong | Aplikasi chat tambahan, dipisah koma, dicocokkan dengan nama aplikasi |
| `notif.vip` | kosong | Nama pengirim atau kata, dipisah koma; pesan yang memuatnya tetap muncul saat Senyap |
| `agent.port` | acak | Port server hook; instalasi lama memakai `47821` |
| `agent.wait` | `110` | Detik menahan permintaan izin |
| `sound.agent` | `0` | Suara saat agen minta izin atau selesai, dan saat `--run` selesai |
| `update.check` | `1` | Cek versi baru sekali sehari |
| `accent` | kosong | Warna aksen, misalnya `#4C8DFF`; kosong untuk monokrom; `album` mengambil warna dari sampul lagu yang diputar; `wallpaper` mengambil warna dari gambar desktop monitor island |
| `monitor` | kosong | Monitor tempat island tampil; kosong untuk monitor utama |
| `focus.break` | `5` | Menit istirahat setelah fokus |
| `focus.cycle` | `0` | Fokus berikutnya mulai sendiri sesudah istirahat |
| `focus.long` | `15` | Menit istirahat panjang tiap 4 sesi saat siklus nyala |
| `focus.guard` | `0` | Ingatkan saat aplikasi atau situs pengganggu muncul selama fokus |
| `focus.apps` | kosong | Daftar pengganggu, dipisah koma, dicocokkan dari judul jendela |
| `dock` | `1` | Menempel di tepi layar; `0` untuk mengambang (di Bar atas: pil di tengah bar, bar 42 px) |
| `island.gap` | kosong | Jarak pil mengambang dari tepi atas, `2` sampai `30` px (**Jarak dari atas**); kosong berarti `9` px, atau `4` px di Bar atas. Di Bar atas, bar ikut meninggi supaya pil tetap di tengah |
| `position` | `0` | Geser island, `-40` (kiri) sampai `40` (kanan), persen dari ruang kosong |
| `place` | `top` | Letak island: `top`, `top-left`, `top-right`, `left`, `right` |
| `place.inset` | `16` | Jarak dari pojok untuk `top-left` dan `top-right`, px |
| `place.y` | `22` | Tinggi island di sisi kiri atau kanan, persen dari atas layar |
| `home.cards` | `quota,media,agents,timer,class,messages,shelf,system,notes` | Kartu Ringkasan dan urutannya; tambahan: `weather`, `battery`, `clips`, `pray` |
| `home.sort` | `auto` | `auto`: yang sedang berjalan naik; `list`: sesuai `home.cards` |
| `desk` | `biasa` | `biasa` atau `bar` (bar atas + Dock bersih); setelan Dock dan letak island sebelumnya disimpan di `desk.prev` dan dikembalikan saat kembali ke `biasa` |
| `bar.disk`, `bar.net` | `1`, `1` | Disk dan kecepatan internet di bar atas |
| `bar.system`, `bar.gpu`, `bar.fps` | `0`, `0`, `0` | Sistem (CPU dan RAM GB), GPU 3D, dan FPS (RTSS) / refresh rate layar di bar atas |
| `bar.temp` | `0` | Suhu laptop di bar atas; kuning dekat batas, merah lewat batas |
| `bar.hide` | `0` | Bar atas tersembunyi dan muncul dari tepi atas; tanpa memesan ruang layar |
| `bar.winbtns`, `bar.menus` | `1`, `1` | Titik tutup/minimalkan/maksimalkan bergaya macOS dan menu teks Berkas sampai Bantuan di bar atas |
| `dockbar.topwidgets` | `0` | Izinkan kapsul widget Dock bawah tetap tampil saat mode `Bar atas` aktif |
| `dockbar.on` | `0` | Dock di tepi bawah |
| `dockbar.replace` | `0` | Dock menggantikan taskbar Windows; taskbar kembali saat dimatikan atau Tyg keluar |
| `dockbar.reserve` | `1` | Jendela yang dimaksimalkan berhenti di atas dock |
| `dockbar.magnify` | `1` | Ikon dock membesar saat disentuh kursor |
| `dockbar.mag` | `150` | Besar ikon saat disorot, persen; `100` sama dengan mati |
| `dockbar.style` | `float` | `float`: satu kapsul mengambang di tengah; `full`: satu bar selebar layar |
| `dockbar.size` | `m` | Ukuran ikon dock: `s`, `m`, `l` |
| `dockbar.tiles` | `1` | Kotak di balik ikon Dock saat diam. Mode terang selalu tanpa kotak, kecuali saat disorot |
| `dockbar.hide` | `never` | `never`; `auto`: muncul saat kursor menyentuh tepi bawah; `smart`: menyingkir saat jendela menutupinya |
| `dockbar.previews` | `1` | Pratinjau jendela saat kursor di atas aplikasi yang terbuka |
| `dockbar.alttab` | `1` | Pengganti `Alt+Tab` bergaya macOS dengan kapsul kaca dan kartu pratinjau langsung per jendela |
| `dockbar.alttab.group` | `win` | Pengelompokan kartu `Alt+Tab`: `win` (satu kartu per jendela terbuka) atau `app` (satu kartu per aplikasi beserta jumlah jendelanya) |
| `dockbar.alttab.layout` | `cards` | Bentuk tampilan `Alt+Tab`: `cards` (kartu pratinjau langsung), `icons` (deretan ikon ringkas), atau `grid` (kisi multi-baris) |
| `dockbar.alttab.size` | `100` | Skala ukuran kapsul, kartu, ikon, dan teks `Alt+Tab`, persen (`70`–`140`) |
| `dockbar.alttab.radius` | `22` | Kelengkungan sudut kapsul dan kartu `Alt+Tab` dalam px (`0`–`32`; `0` = kotak) |
| `dockbar.alttab.perrow` | `6` | Batas kartu atau ikon sebaris sebelum digulir atau turun ke baris baru di mode `grid` (`3`–`10`) |
| `dockbar.alttab.anim` | `rise` | Animasi buka/tutup `Alt+Tab`: `rise` (timbul), `fade` (pudar), `zoom` (membesar), atau `none` (tanpa) |
| `dockbar.alttab.pos` | `center` | Posisi vertikal `Alt+Tab` di layar: `center`, `top`, atau `bottom` |
| `dockbar.alttab.monitor` | `window` | Monitor target `Alt+Tab`: `window` (layar jendela aktif), `cursor` (layar kursor), atau `primary` (layar utama) |
| `dockbar.touchpad` | `auto` | Gestur geser 3 jari touchpad Precision: `auto` (aktif saat mengganti taskbar), `always` (selalu aktif), atau `off` (mati); kiri/kanan membuka pengalih jendela, atas ke semua jendela, bawah ke desktop |
| `dockbar.clickmin` | `1` | Klik ikon aplikasi yang sedang di depan untuk meminimalkan jendelanya; `0`: pindah ke jendela berikutnya |
| `dockbar.fly` | `1` | Jendela mengecil masuk ke ikonnya saat diminimalkan lewat Dock, dan tumbuh lagi saat dibuka |
| `dockbar.badges` | `1` | Angka notifikasi Windows di ikon aplikasi |
| `dockbar.shelf` | `1` | Tombol Rak di ujung deretan aplikasi: jatuhkan berkas untuk menyimpannya, klik untuk membuka tab Rak |
| `dockbar.downloads`, `dockbar.trash` | `1` di bar atas, `0` di Biasa | Tombol Unduhan dan Recycle Bin setelah Rak |
| `dockbar.search`, `dockbar.taskview` | `1`, `0` | Tombol cari dan semua jendela saat menggantikan taskbar |
| `dockbar.tray` | `1` | Ikon tray pindah ke dock saat menggantikan taskbar |
| `dockbar.capture` | `0` | Dock ikut screenshot dan screen share; kacanya diganti latar polos |
| `dockbar.w.clock`, `dockbar.w.media`, `dockbar.w.ai`, `dockbar.w.timer`, `dockbar.w.weather`, `dockbar.w.battery`, `dockbar.w.system`, `dockbar.w.gpu`, `dockbar.w.temp`, `dockbar.w.fps`, `dockbar.w.disk`, `dockbar.w.net`, `dockbar.w.pray`, `dockbar.w.notes` | `1` (`system`, `gpu`, `temp`, `fps`, `disk`, `net`, `notes`: `0`) | Widget dock; `system` CPU dan RAM (GB); `gpu` beban GPU 3D via Windows PDH; `temp` suhu laptop (dibaca tiap 3 detik); `fps` FPS dan frame time aktif dari RivaTuner (RTSS) atau refresh rate layar; `disk` satu bar per drive tetap, paling banyak empat, ruang kosong saat disorot (dibaca tiap menit); `net` kecepatan unduh dan unggah dengan grafik semenit terakhir (tiap 2 detik); `pray` jadwal sholat berikutnya; `notes` catatan kilat terakhir, klik untuk menulis, melihat, menyalin, atau menghapus catatan |
| `dockbar.pins` | dari taskbar | Aplikasi tersemat dipisah `\|`: shortcut, exe, atau `shell:AppsFolder\<id>`; diisi dari taskbar Windows saat dock pertama kali nyala |
| `notif.muted` | kosong | Aplikasi yang banner Windows-nya dimatikan oleh Tyg penerima utama |
| `panel.width` | `560` | Lebar panel, `440` sampai `640`; dari sekitar `570` Ringkasan memakai tiga kolom |
| `panel.tabs` | semua | Tab yang tampil dan urutannya: `home`, `music`, `agents`, `class`, `messages`, `shelf`, `control`, `remind`, `convert`, `phone`. Kunci lama `tabs` dipindahkan sekali |
| `panel.first` | kosong | Tab yang terbuka pertama, misalnya `music`; kosong untuk tab pertama di urutan |
| `panel.open`, `panel.delay` | `hover`, `330` | Panel terbuka saat kursor diam di island (`hover`) atau saat diklik (`click`); jeda hover dalam ms, `150` sampai `800` |
| `corners.tl`, `corners.tr`, `corners.bl`, `corners.br` | `none` | Pojok layar: kursor diam 250 ms di pojok (tanpa tombol mouse ditekan, bukan di atas aplikasi layar penuh) menjalankan `desktop`, `taskview`, `lock`, `start`, `shelf`, `focus` (fokus 25 menit), atau `screensaver` (layar mati kalau screensaver Windows tidak diatur). Hanya pojok luar; pojok di antara dua monitor dilewati. Pojok atas mengalah pada Bar atas di monitornya dan pada island yang diletakkan di pojok |
| `zones.on`, `zones.layout` | `0`, `halves` | Zona jendela: seret jendela sambil menahan Shift, lalu lepas di zona. Susunan `halves` (dua bagian), `thirds` (tiga kolom), `grid` (empat kotak), atau `focus` (2/3 dan 1/3). Zona dihitung dari area kerja monitor (tanpa Dock atau Bar atas), dan bingkai tak terlihat jendela ikut diperhitungkan. Jendela yang dimaksimalkan, layar penuh, tidak bisa diubah ukurannya, jendela alat, dan jendela Tyg dilewati. Tanpa Shift, Snap Windows berjalan seperti biasa |
| `island.except` | kosong | Aturan per aplikasi, dipisah koma: `exe:hide:Nama` menyembunyikan island, `exe:quiet:Nama` menahan notifikasi biasa selama jendela aplikasi itu di depan |
| `tabs.style` | `auto` | `auto` (titik bila lebih dari tujuh tab), `icons`, atau `dots` |
| `tabs.trigger` | `click` | `hover`: tab terbuka saat kursor diam sebentar di atasnya |
| `mini` | `auto` | `normal`, `mini`, atau `auto` (Mini saat tepi atas tertutup atau setelah diam semenit) |
| `mini.notif` | `1` | Notifikasi pesan tetap muncul saat Mini |
| `island.eyes`, `island.follow` | `1`, `1` | Mata di sliver Mini, dan mata mengikuti kursor |
| `island.eyes.play` | `1` | Main dengan mata: goyang kursor membuatnya pusing, klik wajah di Ringkasan, kursor diam di atasnya membuatnya senang |
| `island.eyes.style` | `classic` | Gaya mata: `classic`, `lens` (iris dan kilau), `dot` (bulat), atau `pixel` (kotak, kedip bertahap); `accent` lama dibaca sebagai `classic` berwarna aksen |
| `island.eyes.color` | `theme` | Warna mata: `theme` (teks tema), `accent`, atau `#RRGGBB` |
| `island.eyes.size`, `island.eyes.gap` | `100`, `100` | Ukuran mata (70 sampai 140) dan jarak antar mata (70 sampai 150), dalam persen |
| `island.eyes.mood.size`, `island.eyes.mood.hold` | `normal`, `normal` | Kekuatan ekspresi (`soft`, `normal`, `strong`) dan lama ditahan (`short` 0,9 detik, `normal` 1,5 detik, `long` 3 detik) |
| `island.eyes.blink`, `island.eyes.glance` | `normal`, `1` | Kedipan (`rare`, `normal`, `often`) dan lirikan acak saat diam |
| `island.eyes.sleep`, `island.eyes.sleep.after` | `1`, `10` | Ngantuk larut malam atau setelah 5 menit ditinggal, tidur dengan zzz setelah sekian menit tanpa input, kaget saat kembali |
| `island.eyes.music` | `0` | Mata memantul mengikuti bass saat lagu diputar di island Mini; menyalakan penangkap suara visualizer selama itu |
| `island.eyes.react` | `1` | Ekspresi dari kejadian: senang saat agen, timer, atau cas selesai dan charger dicolok, kaget saat pesan masuk, menyipit selama blok fokus, lesu saat baterai 20% atau kurang tanpa charger |
| `island.greet` | `1` | Sapa saat kembali setelah terkunci 1 jam atau lebih, dan mata bangun saat Tyg mulai |
| `island.chargefx` | `1` | Kilau dan lingkaran di toast baterai saat charger dicolok, dicabut, atau baterai penuh |
| `sound.ui` | `0` | Suara UI halus: panel dibuka, pesan masuk, timer selesai (menggantikan bunyi Windows), charger dicolok, dicabut, atau penuh, dan Alt-Tab. Diam saat Senyap, Jangan Ganggu Windows, fokus (kecuali timer selesai), rapat, berbagi layar, dan layar penuh |
| `sound.ui.volume` | `40` | Volume suara UI, `5` sampai `100` persen. Bunyinya dibuat oleh Tyg dan disimpan di folder `ui-sounds` |
| `agent.quota` | `1` | Pasang status line Tyg untuk kuota Claude saat Claude Code dihubungkan; diatur bersama `agent.quota.agents` oleh sakelar **Kuota agent** |
| `agent.quota.agents` | `1` | Kuota Codex, Antigravity, dan Copilot di tab Agen, termasuk status line Tyg di Antigravity CLI; diatur bersama `agent.quota` |
| `prompter.wpm` | `140` | Kecepatan teleprompter, kata per menit |
| `prompter.size` | `19` | Ukuran huruf teleprompter, px |
| `prompter.mirror` | `0` | Teleprompter dicerminkan |
| `prompter.width`, `prompter.height`, `prompter.bg` | `560`, `150`, `55` | Ukuran teleprompter dalam px (diubah dengan menyeret tepinya) dan kepekatan latar dalam persen |
| `lang` | `id` | `id` atau `en` |
| `clock.24` | `1` | `1` jam 24 (14.30), `0` jam 12 (2.30 pm) |
| `capture.show` | `0` | Island ikut terekam saat screenshot dan rekam layar (tanpa efek kaca) |
| `a11y.announce` | `1` | Bacakan toast ke pembaca layar yang sedang aktif |
| `notif.banner` | `auto` | `auto`: Tyg muncul hanya untuk aplikasi yang banner Windows-nya mati; `tyg`: selalu |
| `share.mode` | `auto` | Mode berbagi layar: `auto`, `on`, atau `off` |
| `idle.left`, `idle.right` | kosong | Isi samping island diam: `clock`, `date`, `battery`, `weather`, `temp` (suhu laptop, misalnya `78°C`) |
| `tidy` | `0` | Rapikan Downloads |
| `tidy.layout` | `type` | `type` (per jenis) atau `year` (tahun, lalu jenis) |
| `tidy.nudge` | `15` | Jumlah berkas lepas sebelum Tyg bertanya; `0` tidak pernah |
| `clipboard` | `0` | Riwayat clipboard |
| `screentime.on` | `0` | Waktu layar: detik per aplikasi dari jendela di depan, per hari di `waktu-layar\YYYY-MM-DD.txt`, disimpan 30 hari. Tidak dihitung saat terkunci, layar mati, diam lebih dari 2 menit, atau Tyg di depan. Kartu **Waktu layar** di Ringkasan dan laporan 7 hari memakai data ini |
| `downloads` | `1` | Progres unduhan |
| `class.island` | `1` | Kelas yang sedang berjalan tampil di island |
| `shelf` | `1` | Rak berkas |
| `shelf.keep`, `shelf.expire` | `0`, `0` | Simpan jalur rak di `shelf.txt`; kosongkan otomatis setelah `24` atau `72` jam |
| `convert` | `1` | Kotak **Ubah format** saat berkas diseret ke island |
| `shots` | `1` | Preview screenshot |
| `drives` | `1` | Flashdisk dicolok dan dikeluarkan |
| `meeting` | `1` | Mode rapat |
| `keys.caps`, `keys.num`, `keys.lang` | `1`, `0`, `1` | HUD Caps Lock, HUD Num Lock dan Scroll Lock, HUD bahasa input |
| `keys.volume` | `1` | Tombol volume diurus Tyg: HUD Tyg tampil, pop-up volume Windows tidak |
| `osd.hide` | `1` | Pop-up kecerahan dan volume Windows disembunyikan begitu muncul, HUD Tyg yang tampil; selama island tersembunyi pop-up Windows tetap muncul |
| `battery.percent` | `off` | Persentase baterai di samping ikon baterai di Dock dan bar atas: `off`, `battery` (saat tidak mengecas), atau `always` |
| `battery.unplug` | `0` | Ingatkan cabut charger di `80`, `85`, atau `90` persen; `0` mati |
| `power.saver` | `auto` | Hemat daya: `auto` saat pakai baterai atau Penghemat energi Windows nyala, `on` selalu, `off` tidak pernah. Selama hemat, bagian yang hidup 1,5 kali lebih jarang digambar, kaca membaca layar paling cepat tiap 600 ms (biasanya 250 ms), visualizer 16 fps, dan efek napas, kilau, serta cuaca berhenti |
| `temp.warn` | `1` | Peringatan panas berlebih; bila mati bersama semua tampilan suhu, suhu tidak dibaca sama sekali |
| `temp.unit` | `c` | Satuan suhu: `c` atau `f` |
| `temp.limit` | `85` | Batas peringatan dalam °C, `70` sampai `95` |
| `temp.cooldown` | `5` | Menit sebelum peringatan diulang selama masih panas: `1`, `3`, `5`, atau `10` |
| `temp.sound` | `0` | Bunyikan suara Windows saat peringatan suhu muncul |
| `note.to` | `rak` | Tujuan catatan kilat: `rak`, `todoist`, atau `notion` |
| `dnd` | `0` | Senyap: hanya izin, tenggat, sholat, dan timer yang muncul |
| `dnd.follow` | `0` | Senyap ikut menyala selama Jangan ganggu Windows aktif |
| `motion.reduce` | `auto` | `auto` mengikuti efek animasi Windows, `1` selalu tenang, `0` selalu penuh |
| `motion.feel` | `bawaan` | `tenang` (lebih lambat, tanpa pantulan), `bawaan`, atau `lincah` (lebih cepat, pantulan lebih besar). `motion.reduce` tetap menang |
| `pray`, `pray.city`, `pray.before` | `0`, kosong, `10` | Pengingat sholat, kota, menit sebelum |
| `drink`, `drink.every`, `drink.goal` | `0`, `60`, `8` | Pengingat minum, selang menit, target gelas |
| `eyes` | `0` | Istirahat mata 20-20-20 |
| `stretch`, `stretch.every` | `0`, `60` | Peregangan dan selangnya |
| `theme.pack` | kosong | Nama folder paket tema di `%APPDATA%\Tyg\themes` |
| `theme.voice` | `1` | Suara sapaan paket tema |
| `look.custom`, `look.bg`, `look.text`, `look.accent` | `0`, kosong | Warna sendiri dalam `#RRGGBB`, ditimpakan di atas paket tema |
| `weather` | `0` | Cuaca dan peringatan hujan, memakai kota `pray.city` |
| `island.weatherfx` | `1` | Cuaca hidup di island saat diam (cerah, berawan, kabut, gerimis, hujan, salju, badai), hanya kalau `weather` menyala |
| `phone`, `phone.notifs`, `phone.otp` | `0`, `1`, `1` | Sambungan HP, notifikasi pesan dari HP, kode OTP dari HP |
| `phone.port` | acak | Port sambungan HP, dipilih saat pertama dinyalakan |
| `key.hide`, `key.nav`, `key.mini`, `key.mic`, `key.note`, `key.mirror`, `key.picker` | `Ctrl+Alt+H`, `I`, `K`, `M`, `N`, `C`, kosong | Pintasan global, misalnya `Ctrl+Shift+F10` atau `Win+Alt+H`; `none` mematikannya |
| `key.prompter.pause`, `.restart`, `.back`, `.ahead`, `.faster`, `.slower`, `.setup`, `.stop` | `Ctrl+Alt+Space`, `R`, `Left`, `Right`, `=`, `-`, `P`, `X` | Pintasan teleprompter, hanya terpakai selama naskah berjalan |
| `kulia.url`, `kulia.key` | server kulia.live | Arahkan ke instance Kulia lain |
| `dictate` | `0` | Dikte. Hook keyboard hanya terpasang selama ini menyala |
| `dictate.key` | `rctrl` | Tombol yang ditahan: `rctrl` (Ctrl kanan) atau `ralt` (Alt kanan) |
| `dictate.engine` | `groq` | Dibaca hanya kalau `ai.stt` belum ada; `lokal` berarti whisper.cpp |
| `ai.stt` | `groq` | Mesin suara: `groq`, `openai`, `custom`, atau `lokal` |
| `ai.text` | `groq` | Layanan teks: `groq`, `openai`, `anthropic`, `gemini`, `openrouter`, `deepseek`, `mistral`, `ollama`, `lmstudio`, atau `custom` |
| `ai.<layanan>.model` | kosong | Model layanan teks; kosong berarti model pertama yang tersedia dari daftar Tyg |
| `ai.custom.url` | kosong | Alamat server kustom, `https://` atau `http://localhost` |
| `ai.custom.stt` | `whisper-1` | Model suara server kustom |
| `dictate.lang` | `id` | `id`, `en`, atau `auto`. Bawaan mengikuti bahasa Tyg |
| `dictate.model` | `seimbang` | Model offline: `cepat` (base), `seimbang` (small), `akurat` (large-v3-turbo) |
| `dictate.fillers`, `dictate.commands`, `dictate.style`, `dictate.duck` | `1` | Buang kata pengisi, perintah baris baru, gaya per aplikasi, kecilkan musik |
| `rapat.summary` | `1` | Ringkasan dan to-do di transkrip rapat, lewat layanan teks |
| `screenrec.area` | `screen` | Yang direkam pintasan Rekam layar: `screen` (seluruh layar tempat kursor) atau `window` (jendela paling depan) |
| `screenrec.sound`, `screenrec.mic` | `1`, `0` | Suara sistem dan mikrofon di rekaman layar |
| `screenrec.fps` | `30` | Frame per detik rekaman layar: `30` atau `60` |
| `screenrec.cursor` | `1` | Kursor tampil di rekaman layar |
| `screenrec.countdown` | `1` | Hitung mundur 3 detik sebelum rekaman layar mulai |
| `fav.music` | kosong | Tautan YouTube untuk "putar lagu biasa" |
| `edge.light` | `1` | Garis cahaya progres dan kilau pesan di tepi island |
| `reserve.top` | `0` | Sisakan ruang di tepi atas; jendela yang dimaksimalkan mulai di bawah island |
| `focus.hold` | `1` | Tahan notifikasi biasa selama sesi fokus, lalu rangkum |
| `key.suruh` | kosong | Pintasan untuk membuka jendela obrolan Suruh Tyg |
| `whatsnew.seen` | versi terpasang | Versi terakhir yang ringkasannya sudah tampil; kosongkan untuk melihatnya lagi saat Pengaturan dibuka |
| `tour.done` | `0` | Tur pengguna baru sudah selesai atau ditutup |
| `key.rapat`, `key.dictate.paste` | `Ctrl+Alt+T`, kosong | Mulai atau hentikan rekaman rapat; tempel dikte terakhir |
| `key.screenrec` | `F10` | Mulai, batalkan hitung mundur, atau hentikan rekam layar |

Variabel lingkungan untuk pengembangan:

- `TYG_FPS=1` mencatat fps, biaya tiap bagian frame, dan frame yang lambat ke `tyg.log`.
- `TYG_DUMP=<folder>` menyimpan frame yang dirender, karena efek kaca tidak terlihat di screenshot.
- `TYG_SCALE=<angka>` memaksa skala tampilan.
- `TYG_HOME=<folder>` memasang dan melepas hook di folder home lain, untuk menguji tanpa menyentuh konfigurasi agent yang asli.
- `TYG_DIR=<folder>` menjalankan salinan uji dengan data sendiri, berdampingan dengan Tyg yang sedang dipakai. Salinan uji tidak menulis registry autostart, tidak mengecek pembaruan, dan memasang hook di `<folder>\home`.
- `TYG_SIM=micdeny,novc,wblock` membuat Tyg bersikap seolah izin mikrofon ditolak, Visual C++ runtime belum terpasang, atau whisper.cpp diblokir, untuk menguji pesan dan halaman Siapkan suara dan AI. Boleh dipakai sebagian, misalnya `TYG_SIM=novc`.
- `TYG_OPEN=<id>` membuka halaman Pengaturan itu saat Tyg mulai, misalnya `TYG_OPEN=siap`. Hanya berlaku di salinan uji `TYG_DIR`.
- `build.cmd <keluaran.exe>` membangun ke lokasi lain, supaya exe yang sedang berjalan tidak tersentuh.
