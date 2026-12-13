using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Tyg
{
    // Release highlights, shown once per version
    static class WhatsNew
    {
        public class Note
        {
            public string Version;
            // Title, detail, icon from Settings
            public string[][] Items;
        }

        // Newest first; Indonesian source, English in Lang
        public static readonly Note[] Notes =
        {
            new Note
            {
                Version = "3.2.0",
                Items = new[]
                {
                    new[] { "Pengaturan bergaya macOS", "Pengaturan kini punya daftar halaman di samping seperti System Settings di Mac, dengan ikon berwarna untuk tiap halaman, dan langsung membuka halaman Umum.", "" },
                    new[] { "Hemat daya saat pakai baterai", "Saat laptop memakai baterai, Tyg menggambar lebih jarang dan kaca membaca layar lebih jarang supaya laptop tidak cepat panas. Atur di Pengaturan › Sistem › Suhu laptop › Hemat daya: Otomatis, Selalu, atau Mati.", "" },
                    new[] { "Mata dengan ekspresi baru", "Mata bisa sayang saat lama dielus, berbinar saat baterai penuh, dan penasaran. Saat island diam, mata sesekali berekspresi sendiri. Matikan di Pengaturan › Mata › Ekspresi sendiri.", "" },
                    new[] { "Kilau di tepi island", "Liquid Glass berkilau di lengkung kiri atas. Saat island membesar, cahaya meluncur di tepi atasnya, dan klik pada pil mengirim dua titik cahaya di sepanjang tepi.", "" },
                    new[] { "Lebih aman untuk berkas dan agen", "PDF yang rusak tidak lagi bisa menutup Tyg, berkas dari browser ditandai seperti unduhan, dan lebih banyak perintah agen yang berisiko kini selalu minta izin dulu.", "" },
                },
            },
            new Note
            {
                Version = "3.1.3",
                Items = new[]
                {
                    new[] { "Tidak macet saat Tidur atau Explorer sibuk", "Tidur dan Hibernasi dari menu Tyg tidak lagi membuat Tyg tampak macet dan mengirim laporan palsu. Dock juga tidak ikut tertahan saat Explorer sibuk atau baru bangun dari tidur.", "" },
                },
            },
            new Note
            {
                Version = "3.1.2",
                Items = new[]
                {
                    new[] { "Mata lebih ekspresif", "Mata kini punya alis saat sedih atau cemas, pipi merona saat senang, spiral saat pusing, napas pelan saat diam, dan zzz yang melayang saat tidur. Goyang ikut musik juga tampil di island diam dan Beranda.", "" },
                    new[] { "Kaca dan cuaca lebih hidup", "Kaca berkilau mengikuti kursor dan membiaskan latar di tepinya. Cahaya pesan baru berbentuk komet. Hujan berlapis, badai berkilat, dan bintang berkelip di malam cerah.", "" },
                    new[] { "Tyg tidak lagi tertutup karena galat di latar", "Alamat AI kustom yang salah atau balasan server yang rusak kini muncul sebagai pesan biasa, bukan menutup Tyg. Setelah pindah port, hook Claude Code untuk port lama ikut dibersihkan.", "" },
                },
            },
            new Note
            {
                Version = "3.1.1",
                Items = new[]
                {
                    new[] { "Suhu CPU lebih akurat", "Suhu dari sensor ACPI kini mengabaikan zona yang angkanya nyangkut, yang di sebagian laptop membuat suhu tampak 20 derajat lebih tinggi. Untuk angka yang sama dengan HWMonitor, nyalakan Sensor CPU akurat di Pengaturan > Sistem > Suhu laptop: cukup izin Admin sekali, lalu Tyg membaca sensor CPU langsung lewat driver PawnIO.", "" },
                },
            },
            new Note
            {
                Version = "3.1.0",
                Items = new[]
                {
                    new[] { "Halaman pengaturan Mata", "Semua pengaturan mata kini berkumpul di Pengaturan > Dynamic Island > Mata: pratinjau hidup dengan 12 tombol ekspresi, gaya baru Titik dan Piksel, warna, ukuran, jarak, tidur dengan zzz saat ditinggal, serta ikut irama musik di mode Mini.", "" },
                    new[] { "Stempel build resmi dan cek pembaruan", "Rilis dari GitHub Releases kini menyertakan stempel build resmi. Cek pembaruan juga memakai ETag agar tidak memakan kuota API saat belum ada versi baru, dan menampilkan pesan jelas beserta jam coba lagi saat batas GitHub tercapai.", "" },
                },
            },
            new Note
            {
                Version = "3.0.9",
                Items = new[]
                {
                    new[] { "Dengarkan terus dihapus", "Perintah suara yang selalu mendengarkan sering salah dengar musik atau suara ruangan, lalu membuka aplikasi, menaikkan volume, dan memutar lagu sendiri, terutama saat laptop baru dibuka. Fitur ini dihapus. Suruh Tyg lewat ketik atau tahan tombol, dikte, dan rekam rapat tetap ada.", "" },
                },
            },
            new Note
            {
                Version = "3.0.8",
                Items = new[]
                {
                    new[] { "Laporan masalah", "Kalau Tyg error, berhenti mendadak, atau macet, Tyg menawarkan kirim laporan ke Andra saat dibuka lagi. Isinya hanya data teknis tanpa data pribadi, dan bisa dilihat dulu. Atur di Pengaturan > Tentang > Laporan masalah.", "" },
                },
            },
            new Note
            {
                Version = "3.0.7",
                Items = new[]
                {
                    new[] { "Jarak island bisa diatur", "Pil mengambang kini bisa diberi jarak dari tepi atas, 2 sampai 30 px. Atur di Pengaturan > Dynamic Island > Bentuk > Jarak dari atas, saat Menempel di tepi layar dimatikan.", "" },
                },
            },
            new Note
            {
                Version = "3.0.6",
                Items = new[]
                {
                    new[] { "Geser 3 jari cuma pengalih Tyg", "Saat gestur 3 jari Tyg menyala, gestur bawaan Windows dimatikan supaya pengalih jendela tidak muncul dua. Berlaku setelah keluar-masuk akun, atau langsung lewat tombol di Pengaturan > Taskbar.", "" },
                },
            },
            new Note
            {
                Version = "3.0.5",
                Items = new[]
                {
                    new[] { "Rekam layar ke MP4", "Tekan F10, pilih seluruh layar atau satu jendela beserta suara sistem dan mikrofon, lalu F10 lagi untuk mulai. Island menghitung mundur, menampilkan titik merah dan durasi, dan videonya masuk ke folder Video > Tyg serta Rak.", "" },
                    new[] { "Island mengambang di bar atas", "Dengan Bar atas dan Menempel di tepi layar mati, island jadi pil mengambang di tengah bar, seperti MacBook.", "" },
                    new[] { "Tombol F jadi pintasan", "F1 sampai F12 kini bisa dipakai sendiri sebagai pintasan, tanpa Ctrl atau Alt. Atur di Pengaturan > Pintasan.", "" },
                },
            },
            new Note
            {
                Version = "3.0.4",
                Items = new[]
                {
                    new[] { "Persentase baterai di samping ikon", "Angka baterai bisa tampil di samping ikon baterai di Dock dan bar atas: selalu, atau hanya saat tidak mengecas. Atur di Pengaturan > Sistem > Persentase baterai.", "" },
                    new[] { "Tyg di Android", "Pengaturan dan tab HP kini menyebut aplikasi pendamping di HP sebagai Tyg di Android.", "" },
                },
            },
            new Note
            {
                Version = "3.0.3",
                Items = new[]
                {
                    new[] { "Dock dan Taskbar terpisah", "Pengaturan Dock kini punya dua halaman: Dock untuk tampilan, perilaku, widget, dan aplikasi tersemat; Taskbar untuk pengganti taskbar, bar atas, Alt+Tab, dan gestur.", "" },
                },
            },
            new Note
            {
                Version = "3.0.2",
                Items = new[]
                {
                    new[] { "Dukung Tyg lewat QRIS", "Pengaturan > Tentang kini punya QRIS Andra: pindai dari GoPay, OVO, DANA, ShopeePay, atau m-banking apa saja, atau simpan gambarnya.", "" },
                },
            },
            new Note
            {
                Version = "3.0.1",
                Items = new[]
                {
                    new[] { "Agen tetap tersambung sesudah pembaruan", "Notifikasi dan persetujuan dari agen, juga HP, tidak lagi macet sesudah Tyg memperbarui diri atau dibuka ulang dari Pengaturan.", "" },
                },
            },
            new Note
            {
                Version = "3.0.0",
                Items = new[]
                {
                    new[] { "Gerak lebih mulus", "Animasi island, panel, Dock, dan Alt+Tab kini mengikuti refresh layar dengan pegas bergaya macOS: tumbuh dengan sedikit pantulan, menyusut tanpa goyang, dan tidak tersendat saat pertama dibuka.", "" },
                    new[] { "Mode terang putih susu", "Tema terang memakai kaca putih susu seperti macOS: tetap terang walau jendela di belakangnya gelap, dengan garis tepi tipis dan ikon Dock tanpa kotak.", "" },
                    new[] { "Gaya tampilan", "Pilih gaya siap pakai (Bawaan Tyg, Mirip macOS, Kaca bening, Minimal, Klasik hitam), atau atur sendiri sudut, kejernihan kaca, dan kotak ikon Dock di Pengaturan > Tampilan.", "" },
                    new[] { "Mata yang bisa diajak main", "Goyangkan kursor di dekat mata sampai pusing, klik wajahnya di Ringkasan untuk mencolek, atau diamkan kursor di atasnya. Bisa dimatikan lewat Main dengan mata.", "" },
                    new[] { "Pojok layar", "Arahkan kursor ke pojok layar untuk menampilkan desktop, Task View, mengunci layar, dan lainnya, dengan riak kaca kecil. Atur di Pengaturan > Perilaku > Pojok layar.", "" },
                    new[] { "Zona jendela", "Seret jendela sambil menahan Shift lalu lepas di zona kaca untuk menyusunnya. Nyalakan di Pengaturan > Perilaku > Zona jendela.", "" },
                    new[] { "Waktu layar", "Lama pakai per aplikasi, kartu di Ringkasan, dan laporan 7 hari. Datanya tetap di laptop ini.", "" },
                    new[] { "Cuaca hidup", "Saat island diam, efek halus sesuai cuaca kotamu tampil di dalamnya: cerah, hujan, salju, sampai badai.", "" },
                    new[] { "Aksen dari wallpaper", "Warna aksen bisa diambil dari wallpaper dan ikut berganti dengan halus saat wallpaper berganti.", "" },
                    new[] { "Sapaan dan animasi cas", "Island menyapa dengan cuaca dan kelas berikutnya saat kamu kembali, dan toast baterai berkilau saat charger dicolok.", "" },
                    new[] { "Suara UI halus", "Bunyi lembut untuk panel, pesan masuk, timer, dan charger. Mati bawaan, dan diam sendiri saat fokus, rapat, atau layar penuh.", "" },
                },
            },
            new Note
            {
                Version = "2.6.12",
                Items = new[]
                {
                    new[] { "Pop-up kecerahan Windows hilang", "Saat kecerahan diubah lewat tombol Fn, pop-up Windows disembunyikan dan HUD Tyg yang tampil. Bisa dimatikan di Pengaturan > Sistem > Pop-up kecerahan Windows.", "" },
                    new[] { "Lirik tepat waktu", "Lirik tidak lagi telat 1 sampai 3 detik dari lagunya, termasuk saat penghemat baterai menyala.", "" },
                },
            },
            new Note
            {
                Version = "2.6.11",
                Items = new[]
                {
                    new[] { "Island lebih mulus", "Saat kursor pergi, island dan panel mengecil kembali tanpa memantul, dan gerakannya tidak lagi tersendat.", "" },
                },
            },
            new Note
            {
                Version = "2.6.10",
                Items = new[]
                {
                    new[] { "Pintasan Win+X seperti Windows", "Menu Win+X kini menerima huruf yang sama dengan Windows: U lalu U mematikan, U lalu H hibernasi, U lalu S tidur, I membuka Terminal. Hibernasi muncul di menu daya kalau dinyalakan di Opsi Daya.", "" },
                    new[] { "Alt+Tab bertingkat", "Lebih dari 6 jendela turun ke baris berikutnya, bukan bergeser ke samping. Panah atas dan bawah pindah satu baris.", "" },
                    new[] { "Ikon mengecas selalu terlihat", "Petir di ikon baterai kini terlihat di semua level baterai, juga saat baterai hampir habis.", "" },
                },
            },
            new Note
            {
                Version = "2.6.9",
                Items = new[]
                {
                    new[] { "Pop-up volume Windows hilang", "Tombol volume di keyboard kini hanya memunculkan HUD Tyg, tanpa pop-up Windows. Bisa dimatikan di Pengaturan > Sistem > Tombol volume.", "" },
                    new[] { "Taskbar Windows tetap tersembunyi", "Taskbar asli tidak muncul lagi saat Dock menggantikannya, termasuk sesudah Explorer dimulai ulang atau layar berganti.", "" },
                    new[] { "Mulai otomatis lebih awet", "Tyg tetap terbuka sendiri saat laptop dinyalakan, walau salinan Tyg lain sempat dijalankan dari folder Temp.", "" },
                },
            },
            new Note
            {
                Version = "2.6.8",
                Items = new[]
                {
                    new[] { "Suhu laptop", "Suhu CPU dan GPU tanpa Admin di Bar atas, widget Dock, samping island, dan kartu Sistem, dengan peringatan panas berlebih yang bisa diatur di Pengaturan > Sistem.", "\uE9D9" },
                    new[] { "Siklus fokus dan penjaga fokus", "Fokus berikutnya bisa mulai sendiri sesudah istirahat, dengan istirahat panjang tiap 4 sesi. Penjaga fokus mengingatkan saat aplikasi atau situs pengganggu dibuka, dan ringkasannya menghitung sesi hari ini.", "\uE916" },
                    new[] { "Gambar dari browser", "Gambar yang diseret dari Chrome atau browser lain kini bisa dilepas ke island dan Rak; disimpan di folder data dan dihapus setelah 7 hari.", "\uE896" },
                    new[] { "Kustomisasi tampilan & animasi Alt+Tab", "Menambah pengaturan bentuk (Kartu, Ikon, Grid), ukuran, kelengkungan sudut, jumlah kartu per baris, animasi (Timbul, Pudar, Zoom, Tanpa), posisi layar, multi-monitor, serta tombol Pratinjau di Pengaturan > Dock.", "\uE737" },
                    new[] { "Perbaikan gestur 3 jari touchpad", "Memperbaiki pembacaan struktur HID touchpad Precision agar geser 3 jari kiri/kanan pengalih jendela, atas, dan bawah terbaca normal di perangkat nyata.", "\uEFA5" },
                },
            },
            new Note
            {
                Version = "2.6.7",
                Items = new[]
                {
                    new[] { "Gestur 3 jari touchpad", "Mengembalikan gestur geser 3 jari touchpad Precision saat taskbar diganti (kiri/kanan untuk pengalih jendela macOS, atas untuk semua jendela, bawah untuk desktop) beserta setelannya di Pengaturan > Dock.", "\uEFA5" },
                },
            },
            new Note
            {
                Version = "2.6.6.4",
                Items = new[]
                {
                    new[] { "Pengaturan pengelompokan Alt+Tab", "Menambah pilihan mode Per jendela atau Per aplikasi di Pengaturan > Dock serta melengkapi ekspor pengaturan untuk mode Bar atas dan Dock.", "\uE737" },
                },
            },
            new Note
            {
                Version = "2.6.6.3",
                Items = new[]
                {
                    new[] { "Stabilitas ikon & kursor Alt+Tab", "Mencegah ikon Dock terlepas saat pengalih Alt+Tab dimatikan, menjaga pilihan tidak berpindah oleh posisi kursor diam saat animasi muncul, dan menyempurnakan penutupan jendela multi-monitor.", "\uE737" },
                },
            },
            new Note
            {
                Version = "2.6.6.2",
                Items = new[]
                {
                    new[] { "Pembaruan langsung ke rilis terbaru", "Memastikan tombol Perbarui langsung mengambil rilis terbaru yang tersedia, tahan terhadap error penutupan jendela, dan membersihkan sisa berkas pembaruan.", "\uE895" },
                },
            },
            new Note
            {
                Version = "2.6.6.1",
                Items = new[]
                {
                    new[] { "Perbaikan sakelar Bar atas di Pengaturan", "Memperbaiki sakelar Menu aplikasi, Tombol jendela macOS, dan status di Pengaturan > Dock agar perubahan langsung aktif dan tersimpan.", "\uE700" },
                },
            },
            new Note
            {
                Version = "2.6.6",
                Items = new[]
                {
                    new[] { "Pengganti Alt+Tab bergaya macOS", "Tekan Alt+Tab untuk menampilkan kapsul kaca mengambang berisi kartu ikon dan pratinjau langsung untuk setiap jendela terbuka, lengkap dengan animasi geser dan tombol tutup cepat, serta perbaikan fokus desktop saat menekan Alt.", "\uE737" },
                },
            },
            new Note
            {
                Version = "2.6.5.1",
                Items = new[]
                {
                    new[] { "Pembaruan satu klik lebih stabil", "Memperbaiki penutupan jendela Bar atas saat memasang pembaruan dari Pengaturan agar restart berjalan mulus tanpa error ObjectDisposedException.", "\uE72C" },
                },
            },
            new Note
            {
                Version = "2.6.5",
                Items = new[]
                {
                    new[] { "Bar atas minimalis bergaya macOS", "Menambah tombol jendela 1-klik (tutup, minimalkan, maksimalkan) bergaya macOS di kiri Bar atas dan opsi menyembunyikan menu teks Berkas sampai Bantuan.", "\uE921" },
                },
            },
            new Note
            {
                Version = "2.6.4.1",
                Items = new[]
                {
                    new[] { "Mulai bersama Windows lebih andal", "Menambah pilihan Mulai bersama Windows langsung dari menu tray, sinkronisasi otomatis jalur Tyg.exe saat berpindah folder, serta membaca dan memulihkan status Startup Windows.", "\uE7E8" },
                },
            },
            new Note
            {
                Version = "2.6.4",
                Items = new[]
                {
                    new[] { "Telemetri Bar atas dan Dock", "Menambah CPU, RAM (GB), GPU 3D, dan FPS (RTSS) atau refresh rate layar di Bar atas dan Ringkasan, serta opsi tetap menampilkan widget kapsul Dock di mode Bar atas.", "\uE9D9" },
                    new[] { "Catatan interaktif dan widget Sholat", "Jendela Catatan kini menampilkan isi catatan.md dengan tombol salin, hapus, dan buka berkas langsung dari Island maupun Dock, serta menambah widget Sholat di Dock.", "\uE70B" },
                    new[] { "Ketik lebih aman dan pencarian berkas", "Memulihkan status tombol Win yang tersangkut saat mengetik di browser seperti Chrome, serta menambah cadangan pemindaian folder jika indeks Windows Search tidak aktif.", "\uE721" },
                },
            },
            new Note
            {
                Version = "2.6.3.1",
                Items = new[]
                {
                    new[] { "Identitas dan pembaruan Tyg", "Memakai nama dan ikon dark Liquid Glass baru, dengan cek pembaruan diarahkan ke andratyg/LiquidIsland dan formulir saran lama dihapus.", "\uE713" },
                    new[] { "Preset warna dan gaya mata", "Menambah aksen Sian Tyg, preset warna bawaan di Pengaturan › Tampilan, serta pilihan gaya mata Klasik, Lensa, dan Aksen.", "\uE790" },
                    new[] { "Peka panggilan suara Tyg", "Mendukung variasi pelafalan kata \"Tyg\" atau \"Tyaga\" pada pengenal ucapan offline dan transkrip, ditambah pengatur kepekaan di Pengaturan › Dikte.", "\uE720" },
                    new[] { "Kilau kaca Dock dan bar atas", "Memperhalus tepian kaca Liquid pada Dock dan bar atas, serta menyelaraskan warna indikator aplikasi aktif.", "\uE781" },
                    new[] { "Kartu Ringkasan dan widget Dock baru", "Menambah kartu Sistem (CPU, RAM, GPU, FPS, disk) dan Catatan interaktif (tulis, salin, hapus) di Ringkasan, serta widget GPU, FPS / Layar, Sholat, dan Catatan di Dock dan Bar atas.", "\uE80F" },
                    new[] { "Masuk ke Kulia lewat browser", "Integrasi Kulia membuka halaman masuk di browser secara langsung agar verifikasi keamanan berjalan normal sebelum menyambungkan Tyg.", "" },
                },
            },
            new Note
            {
                Version = "2.6.3",
                Items = new[]
                {
                    new[] { "Tampilan bar atas", "Bar di tepi atas dengan menu aplikasi, status, dan jam, dan island jadi notch di tengahnya. Jendela berhenti di bawah bar, atau bar sembunyi sampai kursor menyentuh tepi atas. Pilih di Pengaturan › Dock; Biasa mengembalikan setelan lamamu.", "\uE7F4" },
                    new[] { "Jendela lirik", "Lirik pindah ke jendela sendiri yang bisa digeser dan diubah ukurannya, berlatar sampul album, kaca, atau tembus. Klik kanan satu baris untuk menyamakan waktunya.", "\uE8D6" },
                    new[] { "Volume, Rak, Unduhan, dan Recycle Bin di Dock", "Gulir di atas ikon aplikasi untuk mengatur volumenya. Jatuhkan berkas ke Rak atau Recycle Bin, dan klik Unduhan untuk sepuluh berkas terbaru.", "\uE8A9" },
                    new[] { "Disk dan kecepatan internet", "Widget baru di Dock dan bar atas: sisa ruang tiap disk dan kecepatan unduh serta unggah.", "\uEDA2" },
                    new[] { "Suruh Tyg mengatur Tyg", "Bilang \"Tyg, buka pengaturan dock\", \"buka jendela lirik\", \"Tyg, pakai bar atas\", atau \"Tyg, buka rak\". Jalan tanpa internet.", "\uE765" },
                },
            },
            new Note
            {
                Version = "2.6.2.1",
                Items = new[]
                {
                    new[] { "Lagu di YouTube Music", "Minta lagu lewat Suruh Tyg atau suara, misalnya \"putar Hindia\", sekarang dibuka di YouTube Music, bukan YouTube biasa. Lagu favoritmu juga.", "\uE8D6" },
                    new[] { "Langkah di Integrasi", "Kulia, Notion, Todoist, Spotify, dan kalender punya tombol Lihat langkah di Pengaturan › Integrasi. Untuk kalender, pilih Google, Outlook, iCloud, atau lainnya, lalu ikuti cara mengambil tautan iCal-nya.", "\uE897" },
                },
            },
            new Note
            {
                Version = "2.6.2",
                Items = new[]
                {
                    new[] { "Siapkan suara dan AI", "Halaman baru di Pengaturan yang mengecek mikrofon, mesin dikte, layanan teks, dan pengenal ucapan, lalu memandu yang kurang: key Groq gratis, model offline, Ollama, atau layanan lain.", "" },
                    new[] { "Dengarkan terus", "Ucapkan \"Tyg, pause\", \"Tyg, open Spotify\", atau \"Tyg, turn on wifi\" tanpa menekan tombol. Dikenali offline, dalam bahasa Inggris. Nyalakan di Pengaturan › Dikte.", "" },
                    new[] { "Perintah perangkat dan lagu", "Suruh Tyg menyalakan Wi-Fi dan Bluetooth, mengatur kecerahan, membuka aplikasi, dan memutar lagu dari judulnya, misalnya \"putar Evaluasi dari Hindia\".", "" },
                    new[] { "Lagu favorit", "Tempel tautan YouTube di Pengaturan › Musik, lalu bilang \"putar lagu biasa\".", "" },
                    new[] { "Pesan yang menunjukkan jalan", "Saat dikte, rapat, atau Dengarkan terus belum bisa jalan, notifikasinya menyebut sebabnya. Klik untuk membuka tempat memperbaikinya, misalnya izin mikrofon Windows.", "" },
                    new[] { "Dock lebih lengkap", "Pengaturan cepat bergaya Windows 11, pencarian Start yang paham singkatan seperti \"wa\" untuk WhatsApp dan bisa mencari berkas, serta jendela yang mengecil masuk ke ikonnya saat diminimalkan.", "" },
                    new[] { "Dari laporan pengguna", "Dock tetap di atas jendela lain, menu tertutup saat diklik di luar, klik ikon aplikasi yang di depan untuk meminimalkannya, dan tile Wi-Fi menyebut nama jaringan.", "" },
                    new[] { "Coret di Edit gambar", "Coret bebas di atas screenshot dengan pilihan warna dan ketebalan, lalu urungkan per langkah.", "" },
                    new[] { "Lebih halus", "Toggle dan Pengaturan bergerak lebih halus, lingkaran pengirim memakai warna aplikasinya, dan toast bisa digeser. Pesan, isi rak, dan tugas yang dihapus atau ditandai selesai bisa diurungkan selama 5 detik.", "" },
                },
            },
            new Note
            {
                Version = "2.6.1",
                Items = new[]
                {
                    new[] { "Island di mana saja", "Atas tengah, pojok atas, atau sisi kiri dan kanan layar dengan island berdiri tegak. Saat diam, island bisa menampilkan jam, tanggal, baterai, atau suhu di sampingnya.", "\uE759" },
                    new[] { "Dock", "Bar kaca di tepi bawah berisi aplikasi, pratinjau jendela, dan widget, yang bisa menggantikan taskbar Windows sepenuhnya. Nyalakan di Pengaturan › Dock.", "" },
                    new[] { "Ringkasan pilihanmu", "Pilih dan urutkan kartunya, termasuk cuaca, baterai, clipboard, dan sholat. Panel yang lebar memakai tiga kolom.", "\uE80F" },
                    new[] { "Ngobrol dengan Tyg", "Suruh Tyg punya jendela obrolan yang ingat percakapannya, dan bisa memakai Groq, OpenAI, Claude, Gemini, OpenRouter, DeepSeek, Mistral, AI lokal di laptop sendiri, atau server sendiri.", "\uE8F2" },
                    new[] { "Perbaiki dan terjemahkan teks", "Blok teks di aplikasi apa pun, tekan pintasannya, dan teks itu diganti versi yang sudah diperbaiki atau diterjemahkan.", "\uE8AC" },
                    new[] { "Ubah format lebih lengkap", "PDF ke Word dan teks, OCR untuk foto dan hasil scan, kompres PDF, gambar, video, dan audio, gabung PDF dan gambar jadi satu, serta slide ke gambar.", "\uE8AB" },
                    new[] { "Notifikasi lebih rapi", "Tyg bisa jadi penerima utama banner chat, panggilan, dan screenshot. Pesan dari HP dan laptop tampil sekali, dan isinya disamarkan saat berbagi layar.", "\uE8BD" },
                    new[] { "Screenshot dan Downloads", "Screenshot bisa disamarkan, dipotong, diputar, dan dibalik. Berkas lepas di Downloads bisa dirapikan per jenis dan diurungkan selama satu jam.", "\uE7B3" },
                    new[] { "Agent lebih hati-hati", "Perintah berisiko selalu ditanya ulang, island merangkum hasil kerja agent, klik notifikasinya membuka sesinya di tab Agen, dan kuota semua agent kini satu sakelar.", "\uE756" },
                    new[] { "Pengaturan baru", "Dikelompokkan per kategori: pilih satu untuk melihat daftar halamannya. Aksesibilitas, Pintasan, dan Tentang langsung ada di samping.", "\uE713" },
                },
            },
            new Note
            {
                Version = "2.6.0.2",
                Items = new[]
                {
                    new[] { "Dikte", "Tahan Ctrl kanan di aplikasi apa pun, bicara, lalu lepas: teksnya ditempel di tempat kursor. Ada kamus istilah dan snippet, lewat layanan AI pilihanmu atau offline.", "\uE720" },
                    new[] { "Suruh Tyg", "Ketik atau ucapkan \"ingetin minum 30 menit lagi\", \"timer 5:30\", \"15% dari 240.000\", atau \"5 km ke mil\". Pengingat, timer, catatan, hitungan, dan konversi satuan jalan tanpa internet.", "\uE765" },
                    new[] { "Transkrip rapat", "Rekam panggilan tanpa bot dengan Ctrl+Alt+T. Mic jadi Kamu, suara laptop jadi Lawan bicara, lengkap dengan ringkasan dan to-do.", "\uE7C8" },
                    new[] { "Tab Bicara", "Dikte, rekam rapat, Suruh Tyg, pengingat yang menunggu, dan riwayatnya di satu tab.", "\uE8A9" },
                    new[] { "Ringkasan setelah fokus", "Selama sesi fokus, pesan biasa ditahan. Begitu selesai, island merangkum siapa saja yang mengirim pesan.", "\uE7E7" },
                    new[] { "Garis cahaya", "Progres timer, unduhan, dan cas baterai menyala di tepi island. Saat tugas hari ini habis, island ikut merayakan.", "\uE781" },
                    new[] { "Salin teks dari layar", "Pilih area mana pun, teksnya langsung tersalin. Ada di menu klik kanan, dan pintasannya bisa dipasang di Pengaturan.", "\uE8C8" },
                    new[] { "Samarkan", "Kartu screenshot punya tombol Samarkan: seret di atas data pribadi sebelum gambarnya dibagikan.", "\uE7B3" },
                    new[] { "Tur dan Apa yang baru", "Pengguna baru dipandu sembilan langkah di bawah island, dan setiap pembaruan merangkum isinya di sini.", "\uE7C1" },
                    new[] { "Pengaturan lebih lega", "Jendelanya terbuka lebih besar, daftar di samping bisa digulir, dan ada opsi menyisakan ruang di tepi atas untuk jendela.", "\uE713" },
                    new[] { "Perbaikan kecil untuk agent", "Antigravity tidak lagi terblokir saat terhubung ke Tyg, setiap sesi agent kini bertanda Claude, Codex, atau Antigravity, dan sesi Codex atau Antigravity yang sudah diam 30 menit hilang sendiri dari daftar.", "\uE756" },
                    new[] { "Kuota semua agent", "Tab Agen kini menampilkan kuota Claude, Codex, Antigravity, dan Copilot dalam satu daftar, dengan nama AI di depan tiap baris.", "\uEC4A" },
                    new[] { "Copilot CLI", "Copilot CLI bisa dihubungkan dari Pengaturan › Agen: sesinya tampil di island, bertanda Copilot, dan ditutup rapi saat selesai.", "\uE756" },
                },
            },
            new Note
            {
                Version = "2.5.2",
                Items = new[]
                {
                    new[] { "Ibadah sendiri", "Tambahkan doa, kebaktian, meditasi, atau waktu ibadah lain dengan jam, hari, dan suaranya sendiri, di samping jadwal sholat.", "" },
                    new[] { "Suara pengingat", "Minum, Istirahat mata, dan Peregangan kini berbunyi, dan tiap pengingat bisa diberi suara sendiri, misalnya berkas adzan untuk waktu sholat.", "" },
                    new[] { "Pengingat yang benar-benar terbaca", "Selama pengingat tampil, notifikasi lain menunggu dan musik dikecilkan sebentar.", "" },
                    new[] { "Mata saat diam", "Island yang diam menampilkan mata, jam tetap bisa dipilih.", "" },
                    new[] { "Mini lebih mudah dibuka", "Cukup diamkan kursor di dekat tepi atas, tidak harus tepat di piksel teratas.", "" },
                },
            },
        };

        static Version Parse(string v)
        {
            Version r;
            return Version.TryParse(v ?? "", out r) ? r : new Version(0, 0);
        }

        // Unseen notes up to now, newest first
        public static List<Note> Since(string seen, string current)
        {
            var list = new List<Note>();
            Version cur = Parse(current), last = Parse(seen);
            foreach (var n in Notes)
            {
                var v = Parse(n.Version);
                if (v <= cur && (string.IsNullOrEmpty(seen) ? v == cur : v > last)) list.Add(n);
            }
            // A micro release brings its base release
            if (cur.Revision > 0)
            {
                var b = For(cur.Major + "." + cur.Minor + "." + cur.Build);
                if (b != null && !list.Contains(b)) list.Add(b);
            }
            return list;
        }

        public static Note For(string version)
        {
            foreach (var n in Notes) if (n.Version == version) return n;
            return null;
        }
    }

    partial class Island
    {
        // First Settings open after an update
        void OfferWhatsNew(Form owner)
        {
            string seen = settings.Get("whatsnew.seen", "");
            if (seen == AppVersion) return;
            settings.Set("whatsnew.seen", AppVersion);
            settings.Save();
            var notes = WhatsNew.Since(seen, AppVersion);
            if (notes.Count == 0) return;
            ShowWhatsNew(owner, notes);
        }

        void ShowWhatsNew(Form owner, List<WhatsNew.Note> notes)
        {
            using (var w = new WhatsNewWindow(notes)) w.ShowDialog(owner);
        }
    }

    class WhatsNewWindow : KitWindow
    {
        readonly List<WhatsNew.Note> notes;
        readonly Panel scroller = new Panel();
        readonly NoteList list = new NoteList();
        readonly KitButton done = new KitButton(), full = new KitButton();

        public WhatsNewWindow(List<WhatsNew.Note> notes)
        {
            this.notes = notes;
            list.Notes = notes;
            Text = Lang.T("Apa yang baru");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            scroller.AutoScroll = true;
            scroller.Controls.Add(list);
            done.Text = Lang.T("Oke");
            done.Primary = true;
            done.Click += delegate { Close(); };
            full.Text = Lang.T("Catatan lengkap");
            full.AccessibleDescription = "GitHub";
            full.Click += delegate { Island.OpenUrl("https://github.com/andratyg/LiquidIsland/releases/tag/v" + notes[0].Version); };
            Controls.Add(scroller);
            Controls.Add(done);
            Controls.Add(full);
            AcceptButton = done;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Relayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            done.Focus();
        }

        // Heading in the Settings voice
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(KitInk.Window);
            float s = Ui;
            // Micro digit drawn small: 2.6.2.1
            string[] parts = notes[0].Version.Split('.');
            string ver = parts.Length > 3 ? string.Join(".", parts, 0, 3) : notes[0].Version;
            string tail = parts.Length > 3 ? "." + string.Join(".", parts, 3, parts.Length - 3) : "";
            string head = Lang.F("Baru di Tyg {0}", ver);
            var at = new Point((int)(26 * s), (int)(22 * s));
            using (var f = UiFont(24f))
            {
                TextRenderer.DrawText(g, head, f, at, KitInk.Text, TextFormatFlags.NoPrefix);
                if (tail.Length == 0) return;
                const TextFormatFlags tight = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                using (var small = UiFont(14f))
                {
                    int padded = TextRenderer.MeasureText(g, head, f, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                    int bare = TextRenderer.MeasureText(g, head, f, Size.Empty, tight).Width;
                    float x = at.X + (padded - bare) / 2f + bare + 1 * s;
                    float baseline = at.Y + Ascent(f);
                    TextRenderer.DrawText(g, tail, small, new Point((int)Math.Round(x), (int)Math.Round(baseline - Ascent(small))), KitInk.Sub, tight);
                }
            }
        }

        static float Ascent(Font f) { return f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style); }

        public override void Relayout()
        {
            float s = Ui;
            Func<float, int> u = v => (int)Math.Round(v * s);
            BackColor = KitInk.Window;
            Native.DarkFrame(Handle, !Ink.Light);
            // Settings page metrics: 28 margin, 520 group
            int m = u(28), w = u(520), top = u(78), btnH = u(30);
            list.Width = w;
            list.Measure(s);
            var area = Screen.FromHandle(Handle).WorkingArea;
            int room = Math.Max(u(200), area.Height - top - btnH - u(200));
            bool scrolls = list.Height > room;
            scroller.BackColor = KitInk.Window;
            Native.ThemeScroll(scroller);
            scroller.SetBounds(m, top, w + (scrolls ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(list.Height, room));
            list.Location = Point.Empty;
            foreach (var b in new[] { done, full })
            {
                b.Font = UiFont(12.5f);
                b.Size = new Size(TextRenderer.MeasureText(b.Text, b.Font).Width + u(32), btnH);
            }
            int by = scroller.Bottom + u(18);
            done.Location = new Point(scroller.Left + w - done.Width, by);
            full.Location = new Point(done.Left - u(8) - full.Width, by);
            ClientSize = new Size(scroller.Right + m, by + btnH + u(22));
            Invalidate(true);
        }

        // Rows drawn like Settings groups
        class NoteList : Control
        {
            public List<WhatsNew.Note> Notes;
            float s = 1;
            readonly List<RectangleF> groups = new List<RectangleF>();
            readonly List<KeyValuePair<float, string[]>> rows = new List<KeyValuePair<float, string[]>>();
            readonly List<KeyValuePair<float, string>> captions = new List<KeyValuePair<float, string>>();

            public NoteList()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                TabStop = false;
                AccessibleRole = AccessibleRole.List;
            }

            const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            float TextX { get { return 56 * s; } }
            int TextW { get { return (int)(Width - TextX - 18 * s); } }

            public void Measure(float scale)
            {
                s = scale;
                groups.Clear(); rows.Clear(); captions.Clear();
                var spoken = new System.Text.StringBuilder();
                float y = 0;
                using (var title = new Font(Ink.MenuFamily, 13.5f * s, GraphicsUnit.Pixel))
                using (var detail = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                    for (int k = 0; k < Notes.Count; k++)
                    {
                        // Older versions: a caption, like Settings
                        if (k > 0)
                        {
                            y += 22 * s;
                            captions.Add(new KeyValuePair<float, string>(y, Lang.F("Tyg {0}", Notes[k].Version)));
                            y += 24 * s;
                        }
                        float top = y;
                        foreach (var it in Notes[k].Items)
                        {
                            string t = Lang.T(it[0]), d = Lang.T(it[1]);
                            float th = TextRenderer.MeasureText(t, title, new Size(TextW, int.MaxValue), Wrap).Height;
                            float dh = TextRenderer.MeasureText(d, detail, new Size(TextW, int.MaxValue), Wrap).Height;
                            rows.Add(new KeyValuePair<float, string[]>(y, new[] { t, d, it.Length > 2 ? it[2] : "", (th).ToString(System.Globalization.CultureInfo.InvariantCulture) }));
                            y += 13 * s + th + 3 * s + dh + 14 * s;
                            spoken.Append(t).Append(". ").Append(d).Append(' ');
                        }
                        groups.Add(new RectangleF(0, top, Width - 1, y - top));
                    }
                Height = (int)Math.Ceiling(y) + 2;
                AccessibleName = spoken.ToString();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(KitInk.Window);
                KitInk.Smooth(g);
                foreach (var r in groups)
                    using (var path = Ink.Round(r, 12 * s))
                    using (var b = new SolidBrush(KitInk.Group)) g.FillPath(b, path);
                using (var cap = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                    foreach (var c in captions) TextRenderer.DrawText(g, c.Value, cap, new Point((int)(14 * s), (int)c.Key), KitInk.Sub, TextFormatFlags.NoPrefix);
                using (var title = new Font(Ink.MenuFamily, 13.5f * s, GraphicsUnit.Pixel))
                using (var detail = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                using (var icons = new Font(Ink.IconFamily, 15f * s, GraphicsUnit.Pixel))
                using (var line = new Pen(KitInk.Line, 1f))
                    for (int i = 0; i < rows.Count; i++)
                    {
                        float y = rows[i].Key;
                        var row = rows[i].Value;
                        float th = float.Parse(row[3], System.Globalization.CultureInfo.InvariantCulture);
                        // Divider unless a group starts here
                        bool first = groups.Exists(gr => Math.Abs(gr.Y - y) < 0.5f);
                        if (!first) g.DrawLine(line, TextX, y, Width - 16 * s, y);
                        if (row[2].Length > 0)
                        {
                            var tile = new RectangleF(14 * s, y + 13 * s, 30 * s, 30 * s);
                            using (var path = Ink.Round(tile, 8 * s))
                            using (var b = new SolidBrush(KitInk.Hover)) g.FillPath(b, path);
                            KitInk.Draw(g, row[2], icons, KitInk.Text, tile, ContentAlignment.MiddleCenter);
                        }
                        TextRenderer.DrawText(g, row[0], title, new Rectangle((int)TextX, (int)(y + 13 * s), TextW, (int)th + 2), KitInk.Text, Wrap);
                        TextRenderer.DrawText(g, row[1], detail, new Rectangle((int)TextX, (int)(y + 16 * s + th), TextW, Height), KitInk.Sub, Wrap);
                    }
            }
        }
    }
}
