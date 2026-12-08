using System;
using System.Collections.Generic;

namespace Tyg
{
    partial class Island
    {
        void SetDockChoice(string key, string value)
        {
            settings.Set(key, value);
            settings.Save();
            ApplyDock();
        }

        partial class PrefsWindow
        {
            // Dock page: on and off, look, behaviour, widgets, apps
            void DockRows(Action<string> cap, Action<KitRow> add)
            {
                bool on = settings.GetBool("dockbar.on", false), replacing = settings.GetBool("dockbar.replace", false);
                var dock = Row(Lang.T("Dock"), Lang.T("Aplikasi, widget, dan jam di tepi bawah layar"), Switch("dockbar.on", false, v => { island.SetFlag("dockbar.on", v); Relayout(); }));
                dock.Glyph = (char)0xE8A9;
                add(dock);

                cap(Lang.T("Tampilan"));
                string style = settings.Get("dockbar.style", "float");
                var styleSeg = Seg(new[] { Lang.T("Mengambang"), Lang.T("Selebar layar") }, style == "full" ? 1 : 0, i => island.SetDockChoice("dockbar.style", i == 1 ? "full" : "float"));
                styleSeg.Enabled = on;
                add(Row(Lang.T("Bentuk"), null, styleSeg));
                string size = settings.Get("dockbar.size", "m");
                var sizeSeg = Seg(new[] { Lang.T("Kecil"), Lang.T("Sedang"), Lang.T("Besar") }, size == "s" ? 0 : size == "l" ? 2 : 1, i => island.SetDockChoice("dockbar.size", i == 0 ? "s" : i == 2 ? "l" : "m"));
                sizeSeg.Enabled = on;
                add(Row(Lang.T("Ukuran ikon"), null, sizeSeg));
                var tileSwitch = Switch("dockbar.tiles", true, null);
                tileSwitch.Enabled = on;
                add(Row(Lang.T("Kotak di balik ikon"), Lang.T("Mode terang selalu tanpa kotak, kecuali saat disorot"), tileSwitch));
                int mag = settings.GetBool("dockbar.magnify", true) ? settings.GetInt("dockbar.mag", 150) : 100;
                var magSlider = Slider(100, 200, 10, mag, v => v <= 100 ? Lang.T("Mati") : v + "%", v =>
                {
                    settings.Set("dockbar.magnify", v > 100);
                    island.SetDockChoice("dockbar.mag", v.ToString());
                });
                magSlider.Enabled = on;
                var magRow = Row(Lang.T("Perbesar saat disorot"), Lang.T("Ikon membesar seperti gelombang mengikuti kursor"), magSlider);
                magRow.Glyph = (char)0xE8A3;
                add(magRow);

                cap(Lang.T("Perilaku"));
                string hide = settings.Get("dockbar.hide", "never");
                var hideSeg = Seg(new[] { Lang.T("Selalu tampil"), Lang.T("Otomatis"), Lang.T("Saat tertutup") }, hide == "auto" ? 1 : hide == "smart" ? 2 : 0, i =>
                {
                    island.SetDockChoice("dockbar.hide", i == 1 ? "auto" : i == 2 ? "smart" : "never");
                    Relayout();
                });
                hideSeg.Enabled = on;
                add(Row(Lang.T("Sembunyikan dock"), Lang.T("Muncul lagi saat kursor menyentuh tepi bawah"), hideSeg));
                var onDesk = Switch("dockbar.desktop", true, null);
                onDesk.Enabled = on && hide == "auto";
                add(Row(Lang.T("Tetap tampil di desktop kosong"), Lang.T("Saat sembunyi otomatis dan tidak ada jendela di depan"), onDesk));
                var capture = Switch("dockbar.capture", false, null);
                capture.Enabled = on;
                var captureRow = Row(Lang.T("Tampil di rekaman layar"), Lang.T("Ikut screenshot dan screen share, tanpa efek kaca"), capture);
                captureRow.Glyph = (char)0xE722;
                add(captureRow);
                var reserve = Switch("dockbar.reserve", true, null);
                reserve.Enabled = on && !replacing && hide == "never";
                add(Row(Lang.T("Sisakan ruang untuk dock"), replacing ? Lang.T("Selalu, selama menggantikan taskbar") : Lang.T("Jendela yang dimaksimalkan berhenti di atas dock"), reserve));
                var previews = Switch("dockbar.previews", true, null);
                previews.Enabled = on;
                var previewRow = Row(Lang.T("Pratinjau jendela"), Lang.T("Isi jendela langsung, saat kursor di atas aplikasi yang terbuka"), previews);
                previewRow.Glyph = (char)0xE7C4;
                add(previewRow);
                var clickMin = Switch("dockbar.clickmin", true, null);
                clickMin.Enabled = on;
                var clickMinRow = Row(Lang.T("Klik lagi untuk meminimalkan"), Lang.T("Ikon aplikasi yang sedang di depan, seperti taskbar Windows"), clickMin);
                clickMinRow.Glyph = (char)0xE921;
                add(clickMinRow);
                var fly = Switch("dockbar.fly", true, null);
                fly.Enabled = on;
                var flyRow = Row(Lang.T("Animasi minimize"), Lang.T("Jendela mengecil masuk ke ikonnya di Dock, dan tumbuh lagi saat dibuka"), fly);
                flyRow.Glyph = (char)0xE7C4;
                add(flyRow);
                var badges = Switch("dockbar.badges", true, null);
                badges.Enabled = on;
                var badgeRow = Row(Lang.T("Angka notifikasi"), Lang.T("Jumlah notifikasi Windows di ikon aplikasinya"), badges);
                badgeRow.Glyph = (char)0xEA8F;
                add(badgeRow);
                var shelfOn = Switch("dockbar.shelf", true, null);
                shelfOn.Enabled = on;
                var shelfRow = Row(Lang.T("Rak di Dock"), Lang.T("Jatuhkan berkas ke Rak, klik untuk membuka isinya"), shelfOn);
                shelfRow.Glyph = (char)0xE7B8;
                add(shelfRow);
                var dlOn = Switch("dockbar.downloads", island.TopBarOn, v => { island.SetFlag("dockbar.downloads", v); });
                dlOn.Enabled = on;
                var dlRow = Row(Lang.T("Unduhan di Dock"), Lang.T("Klik untuk sepuluh berkas terbaru; cincin tampil selama mengunduh"), dlOn);
                dlRow.Glyph = (char)0xE896;
                add(dlRow);
                var binOn = Switch("dockbar.trash", island.TopBarOn, v => { island.SetFlag("dockbar.trash", v); });
                binOn.Enabled = on;
                var binRow = Row(Lang.T("Recycle Bin di Dock"), Lang.T("Jatuhkan berkas untuk membuangnya; klik kanan untuk mengosongkan"), binOn);
                binRow.Glyph = (char)0xE74D;
                add(binRow);

                cap(Lang.T("Widget"));
                bool dockWidgets = on && (!island.TopBarOn || settings.GetBool("dockbar.topwidgets", false));
                if (island.TopBarOn)
                {
                    var topW = Switch("dockbar.topwidgets", false, v => { island.SetFlag("dockbar.topwidgets", v); Relayout(); });
                    topW.Enabled = on;
                    var topWRow = Row(Lang.T("Tampilkan widget di Dock saat Bar atas"), Lang.T("Menampilkan widget Dock bawah meski memakai Bar atas"), topW);
                    topWRow.Glyph = (char)0xE8A9;
                    add(topWRow);
                }
                string[] notes = { "Jam dan tanggal; klik membuka Ringkasan", "Sampul, judul, dan tombol putar", "Pemakaian tertinggi dan agen yang bekerja", "Saat timer berjalan", "Butuh kota di Pengaturan › Sistem", "Hanya di laptop", "CPU dan pemakaian RAM (GB), dibaca tiap 2 detik", "Beban GPU 3D (Windows WDDM)", "CPU atau papan via ACPI; dibaca tiap 3 detik", "FPS aktif via RivaTuner (RTSS), atau refresh rate layar", "Satu bar per drive; ruang kosong saat disorot", "Unduh dan unggah, grafik semenit terakhir", "Waktu sholat berikutnya; butuh kota di Pengingat", "Catatan kilat terakhir; klik untuk catat" };
                char[] glyphs = { (char)0xE823, (char)0xE8D6, (char)0xEC4A, (char)0xE916, (char)0xE753, (char)0xE83F, (char)0xE9D9, '\uE950', '\uE9D9', '\uE7F4', (char)0xEDA2, (char)0xE701, '\uE708', '\uE70B' };
                for (int i = 0; i < DockWidgetIds.Length; i++)
                {
                    // Clock and battery sit in the tray corner while replacing
                    if (replacing && (DockWidgetIds[i] == "clock" || DockWidgetIds[i] == "battery")) continue;
                    var ws = Switch("dockbar.w." + DockWidgetIds[i], DockWidgetDefault(DockWidgetIds[i]), null);
                    ws.Enabled = dockWidgets;
                    var wr = Row(Lang.T(DockWidgetNames[i]), Lang.T(notes[i]), ws);
                    wr.Glyph = glyphs[i];
                    add(wr);
                }

                cap(Lang.T("Aplikasi tersemat"));
                var pins = island.DockPins();
                var clear = Button(Lang.T("Lepas semua"), false, delegate { island.SetDockPins(new List<string>()); Relayout(); });
                clear.Enabled = pins.Count > 0;
                var pinRow = Row(Lang.T("Aplikasi tersemat"), pins.Count == 0 ? Lang.T("Klik kanan aplikasi yang terbuka di dock, lalu Sematkan") : Lang.F("{0} aplikasi; seret ikon untuk mengurutkan, seret ke atas untuk melepas", pins.Count), clear);
                pinRow.Glyph = (char)0xE718;
                add(pinRow);
                var again = Button(Lang.T("Ambil"), false, delegate { island.ImportTaskbarPins(true); Relayout(); });
                var againRow = Row(Lang.T("Dari taskbar Windows"), Lang.T("Salin aplikasi yang tersemat di taskbar, dengan urutannya"), again);
                againRow.Glyph = (char)0xE896;
                add(againRow);
            }

            // Taskbar page: what stands in for the Windows taskbar and switcher
            void TaskbarRows(Action<string> cap, Action<KitRow> add)
            {
                bool on = settings.GetBool("dockbar.on", false), replacing = settings.GetBool("dockbar.replace", false);
                var replace = Switch("dockbar.replace", false, v => { island.SetFlag("dockbar.replace", v); Relayout(); });
                replace.Enabled = on;
                var replaceRow = Row(Lang.T("Ganti taskbar Windows"), on ? Lang.T("Start, tray, dan jam pindah ke dock; taskbar kembali saat dimatikan") : Lang.T("Nyalakan Dock dulu di halaman Dock"), replace);
                replaceRow.Glyph = (char)0xE75B;
                add(replaceRow);
                var search = Switch("dockbar.search", true, null);
                search.Enabled = on && replacing;
                add(Row(Lang.T("Tombol cari"), null, search));
                var view = Switch("dockbar.taskview", false, null);
                view.Enabled = on && replacing;
                add(Row(Lang.T("Tombol semua jendela"), Lang.T("Task View, sama dengan Win+Tab"), view));
                var winkey = Switch("dockbar.winkey", true, null);
                winkey.Enabled = on && replacing;
                var winkeyRow = Row(Lang.T("Tombol Windows membuka Tyg Start"), Lang.T("Juga Win+S, Win+A, Win+N, Win+W, Win+X, dan Ctrl+Esc; pintasan Win lain tetap jalan"), winkey);
                winkeyRow.Glyph = (char)0xE765;
                add(winkeyRow);

                cap(Lang.T("Bar atas"));
                // The whole desktop look in one choice
                var desk = Seg(new[] { Lang.T("Biasa"), Lang.T("Bar atas") }, island.TopBarOn ? 1 : 0, i => { island.SetDesk(i == 1); Relayout(); });
                var deskRow = Row(Lang.T("Tampilan desktop"), Lang.T("Bar di tepi atas dengan menu, status, dan jam; island jadi notch di tengahnya"), desk);
                deskRow.Glyph = (char)0xE7F4;
                add(deskRow);
                if (island.TopBarOn)
                {
                    var hideRow = Row(Lang.T("Sembunyikan bar atas otomatis"), Lang.T("Muncul saat kursor menyentuh tepi atas; aplikasi memakai layar penuh"), Switch("bar.hide", false, v => island.SetBarHide(v)));
                    hideRow.Glyph = (char)0xE8A0;
                    add(hideRow);
                    var winBtnsRow = Row(Lang.T("Tombol jendela macOS"), Lang.T("Titik tutup, minimalkan, dan maksimalkan untuk jendela aktif"), Switch("bar.winbtns", true, null));
                    winBtnsRow.Glyph = '\uE921';
                    add(winBtnsRow);
                    var menusRow = Row(Lang.T("Menu aplikasi di bar atas"), Lang.T("Tampilkan Berkas, Edit, Tampilan, Jendela, dan Bantuan"), Switch("bar.menus", true, null));
                    menusRow.Glyph = '\uE700';
                    add(menusRow);
                    var diskRow = Row(Lang.T("Disk di bar atas"), null, Switch("bar.disk", true, null));
                    diskRow.Glyph = (char)0xEDA2;
                    add(diskRow);
                    var netRow = Row(Lang.T("Kecepatan internet di bar atas"), null, Switch("bar.net", true, null));
                    netRow.Glyph = (char)0xE701;
                    add(netRow);
                    var sysBar = Row(Lang.T("Sistem di bar atas"), Lang.T("CPU dan pemakaian RAM (GB), sejajar Kecepatan internet"), Switch("bar.system", false, null));
                    sysBar.Glyph = '\uE9D9';
                    add(sysBar);
                    var gpuBar = Row(Lang.T("GPU di bar atas"), Lang.T("Beban GPU 3D (Windows WDDM)"), Switch("bar.gpu", false, null));
                    gpuBar.Glyph = '\uE950';
                    add(gpuBar);
                    var tempBar = Row(Lang.T("Suhu laptop di bar atas"), Lang.T("Kuning saat mendekati batas, merah saat lewat"), Switch("bar.temp", false, null));
                    tempBar.Glyph = '\uE9D9';
                    add(tempBar);
                    var fpsBar = Row(Lang.T("FPS / Layar di bar atas"), Lang.T("FPS aktif via RivaTuner (RTSS), atau refresh rate layar"), Switch("bar.fps", false, null));
                    fpsBar.Glyph = '\uE7F4';
                    add(fpsBar);
                }

                cap("Alt+Tab");
                bool altTabOn = settings.GetBool("dockbar.alttab", true);
                var altLook = AltTabLook.From(settings);
                var altTabRow = Row(Lang.T("Pengganti Alt+Tab gaya macOS"), Lang.T("Kapsul kaca dengan kartu ikon dan pratinjau langsung per jendela"), Switch("dockbar.alttab", true, v => { island.SetFlag("dockbar.alttab", v); Relayout(); }));
                altTabRow.Glyph = (char)0xE737;
                add(altTabRow);

                var altPreviewBtn = Button(Lang.T("Pratinjau"), false, delegate { island.PreviewAltTab(); });
                altPreviewBtn.Enabled = altTabOn;
                var altPreviewRow = Row(Lang.T("Pratinjau pengalih jendela"), Lang.T("Tampilkan sementara dengan setelan bentuk, ukuran, dan animasi saat ini"), altPreviewBtn);
                altPreviewRow.Glyph = '\uE890';
                add(altPreviewRow);

                string altGroup = settings.Get("dockbar.alttab.group", "win");
                var altGroupSeg = Seg(new[] { Lang.T("Per jendela"), Lang.T("Per aplikasi") }, altGroup == "app" ? 1 : 0, i => island.SetAltTabSetting("dockbar.alttab.group", i == 1 ? "app" : "win", false));
                altGroupSeg.Enabled = altTabOn;
                var altGroupRow = Row(Lang.T("Pengelompokan Alt+Tab"), Lang.T("Tampilkan kartu untuk setiap jendela terbuka, atau satu kartu per aplikasi"), altGroupSeg);
                altGroupRow.Glyph = (char)0xE8A9;
                add(altGroupRow);

                string[] layoutIds = { AltTabLook.Cards, AltTabLook.Icons, AltTabLook.Grid };
                int layoutAt = Math.Max(0, Array.IndexOf(layoutIds, altLook.Layout));
                var altLayoutSeg = Seg(new[] { Lang.T("Kartu"), Lang.T("Ikon"), Lang.T("Grid") }, layoutAt, i => island.SetAltTabSetting("dockbar.alttab.layout", layoutIds[i], false));
                altLayoutSeg.Enabled = altTabOn;
                var altLayoutRow = Row(Lang.T("Bentuk Alt+Tab"), Lang.T("Kartu dengan pratinjau langsung, deretan ikon ringkas, atau grid"), altLayoutSeg);
                altLayoutRow.Glyph = '\uECA5';
                add(altLayoutRow);

                var altSizeSlider = Slider(AltTabLook.MinSize, AltTabLook.MaxSize, 10, altLook.Size, v => v + "%", v => island.SetAltTabSetting("dockbar.alttab.size", v, false));
                altSizeSlider.Enabled = altTabOn;
                var altSizeRow = Row(Lang.T("Ukuran Alt+Tab"), Lang.T("Skala kartu, ikon, dan teks pengalih jendela"), altSizeSlider);
                altSizeRow.Glyph = '\uE740';
                add(altSizeRow);

                var altRadiusSlider = Slider(0, AltTabLook.MaxRadius, 2, altLook.Radius, v => v == 0 ? Lang.T("Kotak") : v + " px", v => island.SetAltTabSetting("dockbar.alttab.radius", v, false));
                altRadiusSlider.Enabled = altTabOn;
                var altRadiusRow = Row(Lang.T("Sudut Alt+Tab"), Lang.T("Kelengkungan tepi kapsul dan kartu"), altRadiusSlider);
                altRadiusRow.Glyph = '\uE81E';
                add(altRadiusRow);

                var altPerRowSlider = Slider(AltTabLook.MinPerRow, AltTabLook.MaxPerRow, 1, altLook.PerRow, v => v.ToString(), v => island.SetAltTabSetting("dockbar.alttab.perrow", v, false));
                altPerRowSlider.Enabled = altTabOn;
                var altPerRowRow = Row(Lang.T("Kartu per baris"), Lang.T("Batas kartu sebaris sebelum digulir atau turun ke baris baru"), altPerRowSlider);
                altPerRowRow.Glyph = '\uE8CB';
                add(altPerRowRow);

                string[] animIds = { AltTabLook.Rise, AltTabLook.Fade, AltTabLook.Zoom, AltTabLook.None };
                int animAt = Math.Max(0, Array.IndexOf(animIds, altLook.Motion));
                var altAnimSeg = Seg(new[] { Lang.T("Timbul"), Lang.T("Pudar"), Lang.T("Zoom"), Lang.T("Tanpa") }, animAt, i => island.SetAltTabSetting("dockbar.alttab.anim", animIds[i], true));
                altAnimSeg.Enabled = altTabOn;
                var altAnimRow = Row(Lang.T("Animasi Alt+Tab"), Lang.T("Gerak muncul dan menghilang saat membuka pengalih jendela"), altAnimSeg);
                altAnimRow.Glyph = '\uE7AD';
                add(altAnimRow);

                string[] posIds = { AltTabLook.Center, AltTabLook.Top, AltTabLook.Bottom };
                int posAt = Math.Max(0, Array.IndexOf(posIds, altLook.Place));
                var altPosSeg = Seg(new[] { Lang.T("Tengah"), Lang.T("Atas"), Lang.T("Bawah") }, posAt, i => island.SetAltTabSetting("dockbar.alttab.pos", posIds[i], false));
                altPosSeg.Enabled = altTabOn;
                var altPosRow = Row(Lang.T("Posisi Alt+Tab"), Lang.T("Letak kapsul di layar"), altPosSeg);
                altPosRow.Glyph = '\uE759';
                add(altPosRow);

                string[] monIds = { AltTabLook.OnWindow, AltTabLook.OnCursor, AltTabLook.OnPrimary };
                int monAt = Math.Max(0, Array.IndexOf(monIds, altLook.Screen));
                var altMonPop = Popup(new[] { Lang.T("Jendela aktif"), Lang.T("Kursor"), Lang.T("Layar utama") }, monAt, i => island.SetAltTabSetting("dockbar.alttab.monitor", monIds[i], false));
                altMonPop.Enabled = altTabOn;
                var altMonRow = Row(Lang.T("Layar tampil"), Lang.T("Monitor tempat Alt+Tab muncul pada multi-layar"), altMonPop);
                altMonRow.Glyph = '\uE7F4';
                add(altMonRow);

                cap(Lang.T("Gestur"));
                string tpMode = settings.Get("dockbar.touchpad", "auto");
                int tpIdx = tpMode == "off" ? 0 : tpMode == "always" ? 2 : 1;
                var tpRow = Row(Lang.T("Gestur 3 jari touchpad"), Lang.T("Geser kiri atau kanan untuk ganti jendela, atas untuk semua jendela, bawah untuk desktop"), Seg(new[] { Lang.T("Mati"), Lang.T("Otomatis"), Lang.T("Selalu") }, tpIdx, i => island.SetDockChoice("dockbar.touchpad", i == 0 ? "off" : i == 2 ? "always" : "auto")));
                tpRow.Glyph = (char)0xEFA5;
                add(tpRow);
                // Windows reads its own swipe setting at sign-in only
                if (WinSwipe.Owned(settings))
                {
                    var winSwipe = Button(Lang.T("Buka"), false, delegate { OpenUrl("ms-settings:devices-touchpad"); });
                    var winSwipeRow = Row(Lang.T("Gestur 3 jari Windows dimatikan"), Lang.T("Berlaku setelah keluar-masuk akun. Untuk langsung, pilih Tidak ada di Geser pada Gestur tiga jari"), winSwipe);
                    winSwipeRow.Glyph = (char)0xEFA5;
                    add(winSwipeRow);
                }
            }
        }
    }
}