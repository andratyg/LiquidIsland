using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tyg
{
    // Settings window; every change applies live
    partial class Island
    {
        PrefsWindow prefs;

        void OpenPrefs()
        {
            if (prefs != null && !prefs.IsDisposed) { prefs.Activate(); return; }
            prefs = new PrefsWindow(this);
            prefs.Show();
        }

        void OpenPrefs(string section)
        {
            OpenPrefs();
            prefs.Go(section);
        }

        void SetClock24(bool h24)
        {
            settings.Set("clock.24", h24);
            settings.Save();
            Fmt.H24 = h24;
            clockRoller.Set(Fmt.Clock(DateTime.Now));
            // Cached prayer strings follow at once
            if (prayToday != null)
            {
                for (int i = 0; i < 6; i++) prayHm[i] = Fmt.Hm(prayToday[i]);
                prayTomorrowHm = Fmt.Hm(prayTomorrow);
            }
            Kick();
        }

        // theme: gelap, terang, otomatis
        void SetThemeMode(string mode)
        {
            settings.Set("theme", mode);
            settings.Save();
            ApplyThemeMode();
        }

        bool ThemeLight()
        {
            string mode = settings.Get("theme", "gelap");
            return mode == "terang" || (mode == "otomatis" && !winDark);
        }

        void ApplyThemeMode()
        {
            bool light = ThemeLight();
            if (light == Ink.Light) return;
            Ink.Apply(light);
            // The wallpaper accent is lifted against the new background
            WallAccent(false);
            ResetFrost();
            if (prefs != null && !prefs.IsDisposed) prefs.Relayout();
            if (chatWin != null && !chatWin.IsDisposed) chatWin.Relayout();
            if (dockWin != null) dockWin.Changed();
            AltTabChanged();
            Kick();
        }

        void SetAccentHex(string hex)
        {
            settings.Set("accent", hex);
            settings.Save();
            if (hex == AccentAlbum) AlbumAccent(true);
            else if (hex == AccentWallpaper) WallAccent(true);
            else FadeAccent(hex);
        }

        void SetFlag(string key, bool on)
        {
            settings.Set(key, on);
            settings.Save();
            if (key == "dock") { ResetFrost(); if (topBar != null) topBar.Changed(); }
            else if (key == "notif") notifWatcher.Enabled = NotifOn;
            else if (key == "lyrics.online") { lyrics = null; SyncLyrics(); }
            else if (key == "lyrics.win") { SyncLyricWin(); Kick(); }
            else if (key == "shots") ApplyClips();
            else if (key == "clipboard")
            {
                ApplyClips();
                if (on && Array.IndexOf(tabs, PageShelf) < 0) SetLayout("panel.tabs", TabIds(tabs) + ",shelf");
            }
            else if (key == "downloads") ApplyDownloads();
            else if (key == "screentime.on") { SyncScreenTime(); Kick(); }
            else if (key == "keys.volume") ApplyVolumeKeys();
            else if (key == "osd.hide") ApplyNativeOsd();
            else if (key == "tidy") ApplyTidy();
            else if (key == "capture.show") ApplyGlass();
            else if (key == "shelf" || key == "convert") InitShelfDrop();
            else if (key == "bar.winbtns" || key == "bar.menus") RefreshTopBar();
            else if (key.StartsWith("dockbar.", StringComparison.Ordinal) || key.StartsWith("bar.", StringComparison.Ordinal))
            {
                ApplyDock();
                RefreshTopBar();
            }
            Kick();
        }

        void SetChoice(string key, string value)
        {
            settings.Set(key, value);
            settings.Save();
            if (key == "material") { ApplyGlass(); ResetFrost(); if (dockWin != null) dockWin.Changed(); AltTabChanged(); }
            else if (key == "motion.reduce" || key == "motion.feel") { Anim.Read(settings); Retune(); AltTabChanged(); }
            else if (key == "look.clear" || key == "look.round") { ReadLook(); ResetFrost(); if (dockWin != null) dockWin.Changed(); }
            else if (key == "notif.tint") { AppTint.Mode = value; Kick(); }
            else if (key == "tabs.style") tabSnap = true;
            else if (key == "share.mode") ApplyShare();
            else if (key.StartsWith("island.eyes", StringComparison.Ordinal) && topBar != null) topBar.Changed();
            else if (key == "battery.percent") { ApplyDock(); RefreshTopBar(); }
            else if (key == "power.saver") Saver.Mode = value;
            Kick();
        }

        // Corner and glass levels into the statics the paint and frost threads read
        void ReadLook()
        {
            string clear = settings.Get("look.clear", "bawaan");
            ClearLevel = clear == "pekat" ? 0 : clear == "bening" ? 2 : 1;
            RoundK = RoundOf(settings.Get("look.round", "bawaan"));
        }

        // Ready-made looks: name, material, corners, glass, Dock tiles, motion.
        // Theme and colours stay the user's.
        internal static readonly string[][] LookStyles =
        {
            new[] { "Bawaan Tyg", "liquid", "bawaan", "bawaan", "1", "bawaan" },
            new[] { "Mirip macOS", "liquid", "bulat", "bawaan", "0", "bawaan" },
            new[] { "Kaca bening", "liquid", "bulat", "bening", "0", "lincah" },
            new[] { "Minimal", "frost", "tegas", "pekat", "0", "tenang" },
            new[] { "Klasik hitam", "solid", "bawaan", "bawaan", "1", "bawaan" },
        };

        // Style the current settings match, or -1 for a mix of parts
        int LookStyleAt()
        {
            string mat = MaterialName, round = settings.Get("look.round", "bawaan"), clear = settings.Get("look.clear", "bawaan");
            string tiles = settings.GetBool("dockbar.tiles", true) ? "1" : "0", feel = settings.Get("motion.feel", "bawaan");
            for (int i = 0; i < LookStyles.Length; i++)
            {
                var s = LookStyles[i];
                if (s[1] == mat && s[2] == round && s[3] == clear && s[4] == tiles && s[5] == feel) return i;
            }
            return -1;
        }

        // One save, one refresh for the whole bundle
        void SetLookStyle(int i)
        {
            if (i < 0 || i >= LookStyles.Length) return;
            var s = LookStyles[i];
            settings.Set("material", s[1]);
            settings.Set("look.round", s[2]);
            settings.Set("look.clear", s[3]);
            settings.Set("dockbar.tiles", s[4] == "1");
            settings.Set("motion.feel", s[5]);
            settings.Save();
            Anim.Read(settings);
            ReadLook();
            Retune();
            ApplyGlass();
            ResetFrost();
            ApplyDock();
            AltTabChanged();
            Kick();
        }

        void SetLanguage(bool english)
        {
            settings.Set("lang", english ? "en" : "id");
            settings.Save();
            Lang.English = english;
            BuildTray();
            if (chatWin != null && !chatWin.IsDisposed) chatWin.Relayout();
            Kick();
        }

        void SetLayout(string key, object value)
        {
            settings.Set(key, value);
            settings.Save();
            LoadLayout();
            ResetFrost();
            Kick();
        }

        // Open the panel while layout is being tuned
        void PreviewLayout(bool on)
        {
            if (on && !expanded) Expand(DefaultPage(false));
            else if (!on && expanded && !pointerOver) { expanded = false; Kick(); }
        }

        void PreviewPage(int pg)
        {
            if (!expanded) Expand(pg);
            else SetPage(pg, false);
        }

        // Corner inset or side height from settings
        void SetPlaceValue(string key, int v)
        {
            settings.Set(key, v);
            settings.Save();
            LoadPlace();
            if (GlassOn) NeedFrost(sh.Target);
            Kick();
        }

        // Random port; Claude's hook URL follows
        void MoveToRandomPort()
        {
            bool claude = HooksInstalled();
            int port = AgentHub.FreePort();
            if (hub != null) hub.Stop();
            settings.Set("agent.port", port);
            settings.Save();
            StartHub();
            if (claude)
            {
                string err = HookSetup.Install(port, settings.Get("agent.token", ""));
                if (err != null) ShowFail(Ink.IcoTerminal, Lang.T("Belum terhubung"), err, true);
            }
            CheckLinks();
            ShowInfo(Ink.IcoTerminal, Lang.F("Port {0}", port), Lang.T("sesi agen baru memakainya"), true);
        }

        static readonly string[][] Accents =
        {
            new[] { "Monokrom", "" }, new[] { "Sian Tyg", "#38BDF8" }, new[] { "Biru", "#4C8DFF" }, new[] { "Hijau", "#3DD68C" }, new[] { "Kuning", "#FFD24A" },
            new[] { "Oranye", "#FF9F43" }, new[] { "Merah muda", "#FF6B9A" }, new[] { "Ungu", "#A78BFA" }, new[] { "Navy", "#7F8DC6" },
            new[] { "Dari sampul album", AccentAlbum }, new[] { "Dari wallpaper", AccentWallpaper },
        };

        // Built-in theme looks (name, bg, text, accent)
        static readonly string[][] ColorPresets =
        {
            new[] { "Obsidian Sian", "#0A0F18", "#F8FAFC", "#38BDF8" },
            new[] { "Tengah Malam", "#090E1A", "#E2E8F0", "#60A5FA" },
            new[] { "Hutan Gelap", "#0B1510", "#ECFDF5", "#3DD68C" },
            new[] { "Arang Hangat", "#181615", "#F5F2EB", "#FF9F43" },
            new[] { "Kertas Sian", "#F1F5F9", "#0F172A", "#0284C7" },
        };

        partial class PrefsWindow : KitWindow
        {
            readonly Island island;
            readonly Settings settings;
            readonly Timer preview = new Timer { Interval = 2500 };
            // Opens on the first page, like System Settings
            string section = "general", beforeSearch = "general";
            readonly TextBox search = new KitText();
            readonly SmoothPanel content = new SmoothPanel();
            KitVeil veil;
            bool builtLight;
            readonly Timer later = new Timer { Interval = 150 };
            const int Instant = 0, Slide = 1, Soft = 2;
            readonly SideList side = new SideList();
            bool building;

            // Sidebar: categories only; pages are listed inside
            static readonly string[][] Categories =
            {
                new[] { "Umum", "" }, new[] { "Tampilan", "" }, new[] { "Dynamic Island", "" },
                new[] { "Dock dan taskbar", "" }, new[] { "Fitur", "" }, new[] { "Bantuan", "" },
            };

            // Under each category title on its page list
            static readonly string[] CategoryNotes =
            {
                "Bahasa, jam, layanan AI, HP, dan integrasi", "Tema, warna, dan paket tema", "Letak, perilaku, isi, dan panel island",
                "Bar aplikasi dan widget, atau pengganti taskbar", "Musik, pesan, sistem, rak, agen, dikte, dan pengingat", "Aksesibilitas, pintasan, dan tentang Tyg",
            };

            // Help: a sidebar label over its own pages
            const int HelpCat = 5;

            // Sidebar lists every page; a category's page list has no row of its own
            static string SideId(string id)
            {
                return id.StartsWith("cat:", StringComparison.Ordinal) ? "c" + id.Substring(4) : "p" + id;
            }

            // Icon tile colours in the sidebar and page head, like System Settings
            static readonly Dictionary<string, int> PageTints = new Dictionary<string, int>
            {
                { "general", 0x8E8E93 }, { "siap", 0xAF52DE }, { "ai", 0x5856D6 }, { "phone", 0x34C759 }, { "integrasi", 0x30B0C7 },
                { "look", 0x007AFF }, { "packs", 0xFF2D55 },
                { "island", 0xFF9500 }, { "behave", 0x32ADE6 }, { "idle", 0x636366 }, { "eyes", 0x00C7BE }, { "home", 0xFF3B30 }, { "tabs", 0xA2845E },
                { "dock", 0x007AFF }, { "taskbar", 0x48484A },
                { "music", 0xFF2D55 }, { "messages", 0x34C759 }, { "system", 0x8E8E93 }, { "files", 0x30B0C7 }, { "agents", 0xFF9500 }, { "dikte", 0xFF3B30 }, { "remind", 0xAF52DE },
                { "access", 0x007AFF }, { "keys", 0x636366 }, { "about", 0x8E8E93 },
            };

            internal static Color PageTint(string id)
            {
                int rgb;
                return PageTints.TryGetValue(id ?? "", out rgb) ? Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF) : Color.Empty;
            }

            static int PageCount(int cat)
            {
                int n = 0;
                foreach (var s in Sections) if (int.Parse(s[3]) == cat) n++;
                return n;
            }

            // "cat:2" is a category's page list
            static int CatOf(string id) { return id.StartsWith("cat:", StringComparison.Ordinal) ? int.Parse(id.Substring(4)) : CategoryOf(id); }

            static int CategoryOf(string id)
            {
                foreach (var s in Sections) if (s[0] == id) return int.Parse(s[3]);
                return 0;
            }

            static string FirstIn(int cat)
            {
                foreach (var s in Sections) if (int.Parse(s[3]) == cat) return s[0];
                return "general";
            }

            static readonly string[][] Sections =
            {
                new[] { "general", "Dasar", "", "0" }, new[] { "siap", "Siapkan suara dan AI", "", "0" }, new[] { "ai", "AI","", "0" }, new[] { "phone", "HP", "", "0" }, new[] { "integrasi", "Integrasi", "", "0" },
                new[] { "look", "Tema dan warna", "", "1" }, new[] { "packs", "Paket tema", "", "1" },
                new[] { "island", "Letak dan bentuk", "", "2" }, new[] { "behave", "Perilaku", "", "2" }, new[] { "idle", "Saat diam", "", "2" }, new[] { "eyes", "Mata", "", "2" }, new[] { "home", "Ringkasan", "", "2" }, new[] { "tabs", "Tab panel", "", "2" },
                new[] { "dock", "Dock", "", "3" }, new[] { "taskbar", "Taskbar", "", "3" },
                new[] { "music", "Musik", "", "4" }, new[] { "messages", "Pesan", "", "4" }, new[] { "system", "Sistem", "", "4" }, new[] { "files", "Rak dan berkas", "", "4" },
                new[] { "agents", "Agen", "", "4" }, new[] { "dikte", "Dikte", "", "4" }, new[] { "remind", "Pengingat", "", "4" },
                new[] { "access", "Aksesibilitas", "", "5" }, new[] { "keys", "Pintasan", "", "5" }, new[] { "about", "Tentang", "", "5" },
            };

            // One line under each page title
            static readonly Dictionary<string, string> SectionNotes = new Dictionary<string, string>
            {
                { "general", "Bahasa, jam, pembaruan, dan data Tyg" }, { "siap", "Cek dan lengkapi yang dibutuhkan dikte, perintah suara, dan Suruh Tyg" },
                { "ai", "Layanan AI untuk dikte, ringkasan, dan Suruh Tyg" },
                { "phone", "Notifikasi, kode OTP, dan berkas dari HP" }, { "integrasi", "Tugas dan jadwal dari Kulia, Notion, Todoist, dan iCal" },
                { "look", "Tema, material kaca, dan warna aksen" }, { "packs", "Gambar, sapaan, dan suara dari paket tema" },
                { "island", "Di mana island tinggal dan bagaimana ia menempel" }, { "behave", "Kapan island menyingkir dan bagaimana panel terbuka" },
                { "idle", "Isi island saat tidak ada aktivitas" }, { "eyes", "Tampilan, ekspresi, dan perilaku mata Tyg" }, { "home", "Kartu yang tampil di Ringkasan dan urutannya" },
                { "tabs", "Tab di panel island dan urutannya" }, { "dock", "Aplikasi, widget, dan jam di tepi bawah layar" },
                { "taskbar", "Pengganti taskbar, bar atas, Alt+Tab, dan gestur" },
                { "music", "Lirik dan visualizer" }, { "messages", "Notifikasi pesan dan siapa yang menampilkannya" },
                { "system", "HUD keyboard, perangkat, dan aktivitas sistem" }, { "files", "Rak, ubah format, clipboard, dan screenshot" },
                { "agents", "Claude Code, Codex, dan agent lain" }, { "dikte", "Bicara, lalu teksnya ditempel" },
                { "remind", "Sholat, cuaca, minum, mata, dan peregangan" }, { "access", "Pembaca layar, gerak, dan Senyap" },
                { "keys", "Pintasan keyboard Tyg" }, { "about", "Versi, pembaruan, dan pembuat Tyg" },
            };

            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
            [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

            public PrefsWindow(Island island)
            {
                this.island = island;
                settings = island.settings;
                Text = Lang.T("Pengaturan Tyg");
                StartPosition = FormStartPosition.Manual;
                Icon = island.tray != null ? island.tray.Icon : null;
                preview.Tick += delegate { preview.Stop(); island.PreviewLayout(false); };
                FormClosed += delegate { preview.Stop(); island.PreviewLayout(false); };
                content.AutoScroll = true;
                search.BorderStyle = BorderStyle.None;
                search.TextChanged += delegate
                {
                    if (building) return;
                    bool typing = search.Text.Trim().Length > 0;
                    // Clearing the field returns to where it started
                    if (typing && section != "search") beforeSearch = section;
                    section = typing ? "search" : section == "search" ? beforeSearch : section;
                    Fill();
                };
                search.GotFocus += delegate { Invalidate(new Rectangle(0, 0, (int)(220 * Ui), (int)(60 * Ui))); };
                search.LostFocus += delegate { Invalidate(new Rectangle(0, 0, (int)(220 * Ui), (int)(60 * Ui))); };
                side.Picked += id =>
                {
                    // Help rows are pages; categories open their list
                    if (id[0] == 'p') section = id.Substring(1);
                    else
                    {
                        int cat = int.Parse(id.Substring(1));
                        section = PageCount(cat) == 1 ? FirstIn(cat) : "cat:" + cat;
                    }
                    building = true;
                    search.Text = "";
                    building = false;
                    Fill(Slide);
                };
                later.Tick += delegate { later.Stop(); if (!IsDisposed && IsHandleCreated) Fill(Soft); };
                FormClosed += delegate { later.Stop(); later.Dispose(); };
                Controls.Add(search);
                Controls.Add(side);
                Controls.Add(content);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                BeginInvoke(new Action(delegate { island.OfferWhatsNew(this); }));
            }

            // Back from Windows settings: recheck
            protected override void OnActivated(EventArgs e)
            {
                base.OnActivated(e);
                if (section == "siap" && IsHandleCreated && SiapSig() != siapSig) Rebuild();
            }

            public void Go(string id)
            {
                section = id;
                building = true;
                search.Text = "";
                building = false;
                if (IsHandleCreated) { Fill(Slide); side.RevealSelected(); }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                var area = Screen.FromHandle(Handle).WorkingArea;
                // Tall enough that the whole sidebar shows
                int chromeW = Width - ClientSize.Width, chromeH = Height - ClientSize.Height;
                float wantH = 700;
                Size = new Size((int)Math.Min(980 * Ui + chromeW, area.Width - 40), (int)Math.Min(wantH * Ui + chromeH, area.Height - 40));
                MinimumSize = new Size((int)(640 * Ui), (int)(420 * Ui));
                Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
                Relayout();
            }

            protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) { Place(); Fill(); } }

            public override void Relayout()
            {
                BackColor = KitInk.Window;
                Native.DarkFrame(Handle, !Ink.Light);
                // Scrollbar follows the theme
                try { SetWindowTheme(content.Handle, Ink.Light ? "Explorer" : "DarkMode_Explorer", null); } catch (Exception) { }
                Text = Lang.T("Pengaturan Tyg");
                // Every page one click away, grouped under its category
                side.Items = new List<string[]>();
                var heads = new string[Categories.Length];
                for (int i = 0; i < Categories.Length; i++)
                {
                    heads[i] = Lang.T(Categories[i][0]);
                    foreach (var s in Sections) if (int.Parse(s[3]) == i) side.Items.Add(new[] { "p" + s[0], Lang.T(s[1]), s[2], i.ToString(), s[0] });
                }
                side.Headers = heads;
                side.Selected = SideId(section);
                bool restyled = builtLight != Ink.Light;
                search.Font = UiFont(13f);
                search.BackColor = KitInk.Line;
                search.ForeColor = KitInk.Text;
                // Hint stays while focused
                SendMessage(search.Handle, 0x1501, (IntPtr)1, Lang.T("Cari pengaturan"));
                Place();
                // A toggle's own motion plays out before the page is rebuilt
                later.Stop();
                if (restyled || content.Controls.Count == 0 || !Visible || Anim.Reduced) Fill(Soft);
                else later.Start();
                Invalidate(true);
            }

            void Place()
            {
                float s = Ui;
                int sideW = (int)(220 * s);
                // Text centred on the well, by its real height
                int h = search.PreferredHeight;
                search.SetBounds((int)(40 * s), (int)Math.Round(SearchWell().Y + SearchWell().Height / 2 - h / 2f + 1 * s), sideW - (int)(62 * s), h);
                side.SetBounds(0, (int)(58 * s), sideW, ClientSize.Height - (int)(58 * s));
                content.SetBounds(sideW, 0, Math.Max(10, ClientSize.Width - sideW), ClientSize.Height);
                content.BackColor = KitInk.Window;
                side.Invalidate();
            }

            RectangleF SearchWell() { return new RectangleF(12 * Ui, 16 * Ui, 220 * Ui - 24 * Ui, 32 * Ui); }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(KitInk.Window);
                int sideW = (int)(220 * Ui);
                using (var b = new SolidBrush(KitInk.Side)) e.Graphics.FillRectangle(b, 0, 0, sideW, ClientSize.Height);
                // Search field: a rounded well
                var r = SearchWell();
                KitInk.Smooth(e.Graphics);
                using (var path = Ink.Round(r, 10 * Ui))
                {
                    using (var b = new SolidBrush(KitInk.Line)) e.Graphics.FillPath(b, path);
                    if (search.Focused) using (var pen = new Pen(KitInk.Faint, 1.2f)) e.Graphics.DrawPath(pen, path);
                }
                // Magnifier leads the field
                using (var icons = new Font(Ink.IconFamily, 13f * Ui, GraphicsUnit.Pixel))
                    KitInk.Draw(e.Graphics, "\uE721", icons, KitInk.Sub, new RectangleF(r.X + 5 * Ui, r.Y, 24 * Ui, r.Height), ContentAlignment.MiddleCenter);
            }

            // Page builder: title, then groups of rows

            float y;
            int rowW;

            void Fill(int mode = Instant)
            {
                if (!IsHandleCreated) return;
                var keep = content.AutoScrollPosition;
                KitVeil cover = null;
                if (mode != Instant && content.Controls.Count > 0) cover = KitVeil.Begin(content, veil);
                else if (veil != null) veil.Finish();
                veil = cover;
                builtLight = Ink.Light;
                building = true;
                content.SuspendLayout();
                var old = new List<Control>();
                foreach (Control c in content.Controls) old.Add(c);
                content.Controls.Clear();
                foreach (var c in old) c.Dispose();
                content.AutoScrollPosition = Point.Empty;
                // Outer width: the old page's scrollbar must not narrow rows
                rowW = content.Width - (int)(56 * Ui) - SystemInformation.VerticalScrollBarWidth;
                y = 22 * Ui;
                if (section == "search")
                {
                    string q = search.Text.Trim();
                    Heading(Lang.F("Hasil untuk \"{0}\"", q));
                    int found = 0;
                    foreach (var s in Sections)
                    {
                        var rows = new List<KitRow>();
                        Build(s[0], rows, false);
                        var hits = rows.FindAll(r => r.Title.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || r.Detail.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
                        foreach (var r in rows) if (!hits.Contains(r)) r.Dispose();
                        if (hits.Count == 0) continue;
                        found += hits.Count;
                        Caption(Lang.T(s[1]));
                        Group(hits);
                    }
                    if (found == 0) Caption(Lang.T("Tidak ada yang cocok"));
                }
                else
                {
                    // Help has no page list
                    if (section == "cat:" + HelpCat) section = FirstIn(HelpCat);
                    int cat = CatOf(section);
                    side.Selected = SideId(section);
                    side.Invalidate();
                    if (section.StartsWith("cat:", StringComparison.Ordinal)) { Head(cat, null); PageList(cat); }
                    else
                    {
                        Head(cat, section);
                        Build(section, new List<KitRow>(), true);
                    }
                }
                // Room under the last group
                var spacer = new Panel { Location = new Point(0, (int)y), Size = new Size(1, (int)(16 * Ui)), BackColor = KitInk.Window };
                content.Controls.Add(spacer);
                content.ResumeLayout();
                if (mode == Soft) content.AutoScrollPosition = new Point(-keep.X, -keep.Y);
                building = false;
                if (cover != null) cover.Play(mode == Slide ? 0.3f : 0.18f, mode == Slide ? 12 * Ui : 0);
            }

            // Blank a Label draws before its first letter
            static int LabelPad(Label l)
            {
                var size = l.PreferredSize;
                if (size.Width <= 0 || size.Height <= 0) return 0;
                using (var bmp = new Bitmap(size.Width, size.Height))
                {
                    l.Size = size;
                    l.DrawToBitmap(bmp, new Rectangle(Point.Empty, size));
                    var back = l.BackColor;
                    for (int x = 0; x < size.Width; x++)
                        for (int y = 0; y < size.Height; y++)
                        {
                            var c = bmp.GetPixel(x, y);
                            if (Math.Abs(c.R - back.R) + Math.Abs(c.G - back.G) + Math.Abs(c.B - back.B) > 90) return x;
                        }
                }
                return 0;
            }

            void Heading(string text)
            {
                var l = new Label { Text = text, Font = UiFont(24f), ForeColor = KitInk.Text, BackColor = KitInk.Window, AutoSize = true };
                // Ink on the group's edge
                l.Location = new Point((int)(28 * Ui) - LabelPad(l), (int)y);
                content.Controls.Add(l);
                y += 52 * Ui;
            }

            // Head: the category, or "Category > Page" with a way back
            void Head(int cat, string page)
            {
                string note = null;
                string[] sec = null;
                foreach (var s in Sections) if (s[0] == page) sec = s;
                if (page != null) SectionNotes.TryGetValue(page, out note);
                bool crumb = sec != null && PageCount(cat) > 1 && cat != HelpCat;
                var head = new PageHeader
                {
                    Tint = sec != null ? PageTint(sec[0]) : Color.Empty,
                    Glyph = sec != null ? sec[2][0] : Categories[cat][1][0],
                    Title = sec != null ? Lang.T(sec[1]) : Lang.T(Categories[cat][0]),
                    Crumb = crumb ? Lang.T(Categories[cat][0]) : null,
                    Note = note != null ? Lang.T(note) : Lang.T(CategoryNotes[cat]),
                };
                head.AccessibleName = crumb ? head.Crumb + ", " + head.Title : head.Title;
                head.AccessibleDescription = head.Note;
                head.Back += delegate { GoUp(); };
                head.SetBounds((int)(28 * Ui), (int)y, rowW, (int)(60 * Ui));
                content.Controls.Add(head);
                tabFocus["head"] = head;
                y += 78 * Ui;
            }

            // A category's pages: one row each, chevron right
            void PageList(int cat)
            {
                var rows = new List<KitRow>();
                foreach (var s in Sections)
                {
                    if (int.Parse(s[3]) != cat) continue;
                    string id = s[0], note;
                    SectionNotes.TryGetValue(id, out note);
                    var row = new NavRow { Title = Lang.T(s[1]), Detail = note != null ? Lang.T(note) : "", Glyph = s[2][0], Height = (int)(64 * Ui) };
                    row.AccessibleName = row.Title;
                    row.AccessibleDescription = row.Detail;
                    row.AccessibleRole = AccessibleRole.Link;
                    row.Open += delegate { Open(id); };
                    rows.Add(row);
                }
                Group(rows);
            }

            // Into a page; keyboard lands on its head
            void Open(string id)
            {
                bool keys = !KitInk.ByMouse;
                section = id;
                Fill(Slide);
                Control head;
                if (keys && tabFocus.TryGetValue("head", out head)) head.Focus();
            }

            // From a page back to its category's list
            void GoUp()
            {
                if (section.StartsWith("cat:", StringComparison.Ordinal) || section == "search") return;
                int cat = CatOf(section);
                if (PageCount(cat) < 2 || cat == HelpCat) return;
                string from = PageName(section);
                section = "cat:" + cat;
                Fill(Slide);
                // Back on the row it came from
                foreach (Control c in content.Controls)
                    foreach (Control r in c.Controls)
                    {
                        var nav = r as NavRow;
                        if (nav != null && nav.AccessibleName == from) { nav.Focus(); return; }
                    }
            }

            static string PageName(string id)
            {
                foreach (var s in Sections) if (s[0] == id) return Lang.T(s[1]);
                return "";
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keys)
            {
                if (keys == (Keys.Alt | Keys.Left)) { GoUp(); return true; }
                return base.ProcessCmdKey(ref msg, keys);
            }

            // Page head; a breadcrumb's first part leads back
            class PageHeader : KitControl
            {
                public char Glyph;
                // Coloured tile with a white mark; empty keeps the accent mark
                public Color Tint = Color.Empty;
                public string Title = "", Note = "", Crumb;
                public event Action Back;
                RectangleF parentAt;
                bool overParent;
                readonly Glide over = new Glide(0.07f);
                readonly Func<float, bool> step;

                public PageHeader() { TabStop = false; step = Step; }

                bool Step(float dt)
                {
                    if (IsDisposed) return false;
                    bool more = over.Step(dt);
                    Invalidate();
                    return more;
                }

                void Fade()
                {
                    over.Target = overParent ? 1 : 0;
                    if (Anim.Reduced) { over.Snap(over.Target); Invalidate(); }
                    else KitMotion.Run(step);
                }

                // Focusable only when there is a way back
                protected override void OnCreateControl() { base.OnCreateControl(); TabStop = Crumb != null; }

                protected override void OnMouseMove(MouseEventArgs e)
                {
                    base.OnMouseMove(e);
                    bool inside = Crumb != null && parentAt.Contains(e.Location);
                    if (inside == overParent) return;
                    overParent = inside;
                    Cursor = inside ? Cursors.Hand : Cursors.Default;
                    Fade();
                }

                protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); overParent = false; Fade(); }
                protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left && overParent) Fire(); }
                protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }

                protected override void OnKeyDown(KeyEventArgs e)
                {
                    base.OnKeyDown(e);
                    if (Crumb == null || (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Space)) return;
                    e.Handled = true;
                    Fire();
                }

                void Fire() { var h = Back; if (h != null) h(); }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    KitInk.Smooth(g);
                    g.Clear(KitInk.Under(this));
                    float s = Ui;
                    // The page's mark: its own colour, or the accent on a category list
                    var tile = new RectangleF(0, 4 * s, 52 * s, 52 * s);
                    bool tinted = Tint != Color.Empty;
                    Fill(g, tile, 13 * s, tinted ? Tint : KitInk.Group);
                    using (var icons = new Font(Ink.IconFamily, 24f * s, GraphicsUnit.Pixel)) KitInk.Draw(g, Ink.Str(Glyph), icons, tinted ? Color.White : KitInk.Accent, tile, ContentAlignment.MiddleCenter);
                    using (var tf = new Font(Ink.MenuFamily, 24f * s, GraphicsUnit.Pixel))
                    {
                        float x = 68 * s;
                        var line = new RectangleF(x, 2 * s, Width - x, 32 * s);
                        if (Crumb != null)
                        {
                            // Category in grey, then the page in full ink
                            int pw = TextRenderer.MeasureText(g, Crumb, tf, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                            parentAt = new RectangleF(x - 6 * s, line.Y, pw + 10 * s, line.Height);
                            if (over.Value > 0.01f) Fill(g, parentAt, 8 * s, Ink.A(KitInk.Hover, over.Value));
                            KitInk.Draw(g, Crumb, tf, Ink.Mix(KitInk.Sub, KitInk.Text, over.Value), new RectangleF(x - 2 * s, line.Y, pw + 4 * s, line.Height), ContentAlignment.MiddleLeft);
                            x += pw + 6 * s;
                            using (var icons = new Font(Ink.IconFamily, 14f * s, GraphicsUnit.Pixel)) KitInk.Draw(g, "\uE76C", icons, KitInk.Sub, new RectangleF(x, line.Y, 20 * s, line.Height), ContentAlignment.MiddleCenter);
                            x += 26 * s;
                            Ring(g, parentAt, 8 * s);
                        }
                        KitInk.Draw(g, Title, tf, KitInk.Text, new RectangleF(x - 2 * s, line.Y, Width - x, line.Height), ContentAlignment.MiddleLeft);
                    }
                    using (var nf = new Font(Ink.MenuFamily, 13f * s, GraphicsUnit.Pixel)) KitInk.Draw(g, Note, nf, KitInk.Sub, new RectangleF(68 * s, 34 * s, Width - 68 * s, 22 * s), ContentAlignment.MiddleLeft);
                }
            }

            // Tyg 2.0 big, build digits tiny
            KitRow VersionRow(Control field)
            {
                var r = Row("Tyg " + AppVersion, Lang.T("Dynamic island untuk Windows · GPL-3.0"), field);
                string[] ver = AppVersion.Split('.');
                if (ver.Length > 2) { r.Title = "Tyg " + ver[0] + "." + ver[1]; r.Suffix = "." + string.Join(".", ver, 2, ver.Length - 2); }
                return r;
            }

            void Caption(string text)
            {
                var l = new Label { Text = text, Font = UiFont(12f), ForeColor = KitInk.Sub, BackColor = KitInk.Window, AutoSize = true };
                // Ink lines up with the row icons
                l.Location = new Point((int)(42 * Ui) - LabelPad(l), (int)y);
                content.Controls.Add(l);
                y += 24 * Ui;
            }

            // Rows into one rounded group
            void Group(List<KitRow> rows)
            {
                if (rows.Count == 0) return;
                var g = new KitGroup { Left = (int)(28 * Ui), Top = (int)y, Width = rowW };
                int top = 0;
                foreach (var r in rows)
                {
                    r.Width = rowW;
                    r.Top = top;
                    r.Left = 0;
                    PlaceField(r);
                    g.Controls.Add(r);
                    top += r.Height;
                }
                g.Height = top;
                content.Controls.Add(g);
                y += top + 22 * Ui;
            }

            void PlaceField(KitRow r)
            {
                if (r.Field == null) return;
                r.Field.Left = r.Width - r.Field.Width - (int)(16 * Ui);
                r.Field.Top = (r.Height - r.Field.Height) / 2;
                if (!r.Controls.Contains(r.Field)) r.Controls.Add(r.Field);
            }

            // Row icons by source title
            static readonly string[][] RowGlyphs =
            {
                new[] { "Bahasa", "\uE774" }, new[] { "Mulai bersama Windows", "\uE7E8" }, new[] { "Cek versi baru", "\uE72C" },
                new[] { "Folder data", "\uE8B7" }, new[] { "Folder paket", "\uE8B7" }, new[] { "Tema", "\uE706" }, new[] { "Material", "\uE81E" },
                new[] { "Aksen", "\uE790" }, new[] { "Paket", "\uE7B8" }, new[] { "Suara sapaan paket tema", "\uE767" },
                new[] { "Mode", "\uE8A0" }, new[] { "Notifikasi saat mini", "\uEA8F" }, new[] { "Mata", "\uE890" }, new[] { "Ikuti kursor", "\uE7C9" }, new[] { "Saat diam", "\uE890" }, new[] { "Buka panel", "\uE8A7" }, new[] { "Jeda buka", "\uE916" },
                new[] { "Gaya mata", "\uE771" }, new[] { "Warna mata", "\uE790" }, new[] { "Warna sendiri", "\uE790" }, new[] { "Ukuran mata", "\uE740" }, new[] { "Jarak mata", "\uE759" },
                new[] { "Kekuatan ekspresi", "\uE76E" }, new[] { "Lama ekspresi", "\uE916" }, new[] { "Kedipan", "\uE890" }, new[] { "Lirikan acak", "\uE7B3" }, new[] { "Ekspresi sendiri", "\uE899" }, new[] { "Main dengan mata", "\uE768" },
                new[] { "Ngantuk dan tidur", "\uE708" }, new[] { "Tidur setelah", "\uE916" }, new[] { "Ikut irama musik", "\uE8D6" }, new[] { "Reaksi ke kejadian", "\uEA8F" },
                new[] { "Menempel di tepi atas", "\uE840" }, new[] { "Menempel di tepi layar", "\uE840" }, new[] { "Jarak dari atas", "\uE759" }, new[] { "Sisakan ruang di tepi atas", "\uE73F" },
                new[] { "Dock", "\uE90E" }, new[] { "Sisakan ruang untuk dock", "\uE73F" }, new[] { "Perbesar ikon", "\uE71E" }, new[] { "Ganti taskbar Windows", "\uE90E" },
                new[] { "Letak", "\uE759" }, new[] { "Geser", "\uE759" }, new[] { "Jarak dari pojok", "\uE759" }, new[] { "Tinggi", "\uE759" }, new[] { "Urutan kartu", "\uE8CB" }, new[] { "Garis cahaya", "\uE781" }, new[] { "Posisi", "\uE759" }, new[] { "Lebar panel", "\uE740" }, new[] { "Layar", "\uE7F4" },
                new[] { "Gaya tab", "\uECA5" }, new[] { "Dibuka di", "\uE8A7" }, new[] { "Pindah tab", "\uE8A9" },
                new[] { "Lirik di island", "\uE8D6" }, new[] { "Cari lirik online", "\uE721" }, new[] { "Visualizer", "\uE9E9" }, new[] { "Lagu favorit", "\uE734" },
                new[] { "Notifikasi pesan", "\uE8BD" }, new[] { "Tampilkan isi pesan", "\uE8BD" }, new[] { "Caps Lock", "\uE765" }, new[] { "Ingatkan cabut charger", "\uE83E" }, new[] { "Hemat daya", "\uE83E" }, new[] { "Cuaca dan hujan", "\uE753" }, new[] { "Mode rapat", "\uE720" },
                new[] { "Num Lock, Scroll Lock", "\uE765" }, new[] { "Bahasa input", "\uE765" }, new[] { "Kelas yang berlangsung", "\uE7BE" },
                new[] { "Progres unduhan", "\uE896" }, new[] { "Riwayat clipboard", "\uE77F" }, new[] { "Flashdisk", "\uE88E" },
                new[] { "Preview screenshot", "\uE91B" }, new[] { "Rak berkas", "\uE7B8" }, new[] { "Istirahat fokus", "\uE916" }, new[] { "Tahan notifikasi saat fokus", "\uE7E7" },
                new[] { "Claude Code", "\uE756" }, new[] { "Kuota agent", "\uEC4A" }, new[] { "Menahan izin", "\uE72E" },
                new[] { "Kulia", "\uE7BE" }, new[] { "Tugas dan jadwal", "\uE787" }, new[] { "Kolom tanggal", "\uE787" }, new[] { "Kolom selesai", "\uE73E" },
                new[] { "Belum ada database", "\uE8F1" }, new[] { "Pengingat sholat", "\uE708" }, new[] { "Sholat", "\uE708" }, new[] { "Suara adzan", "\uE767" }, new[] { "Suara sebelum waktu", "\uE767" }, new[] { "Suara minum", "\uE767" }, new[] { "Suara istirahat mata", "\uE767" }, new[] { "Suara peregangan", "\uE767" }, new[] { "Tambah ibadah", "\uE710" }, new[] { "Nama", "\uE8AC" }, new[] { "Jam", "\uE823" }, new[] { "Hari", "\uE787" }, new[] { "Kota", "\uE707" }, new[] { "Ingatkan sebelum", "\uEA8F" },
                new[] { "Minum air", "\uEB42" }, new[] { "Selang minum", "\uE916" }, new[] { "Target harian", "\uE73E" },
                new[] { "Istirahat mata 20-20-20", "\uE890" }, new[] { "Peregangan", "\uE805" }, new[] { "Selang peregangan", "\uE916" },
                new[] { "Tampil di rekaman layar", "\uE7F4" }, new[] { "Umumkan ke pembaca layar", "\uE7F5" }, new[] { "Kurangi gerak", "\uE7AD" }, new[] { "Gerak", "\uE7AD" },
                new[] { "Senyap", "\uE708" }, new[] { "Pembaruan", "\uE72C" }, new[] { "Layanan luar", "\uE774" }, new[] { "Portofolio", "\uE774" },
                new[] { "Ringkasan", "\uE80F" }, new[] { "Musik", "\uE8D6" }, new[] { "Agen", "\uE756" }, new[] { "Kuliah", "\uE7BE" },
                new[] { "Pesan", "\uE8BD" }, new[] { "Rak", "\uE7B8" }, new[] { "Kontrol", "\uE9E9" }, new[] { "Pengingat", "\uEA8F" },
                new[] { "HP", "\uE8EA" }, new[] { "Ubah", "\uE8AB" }, new[] { "Ubah format", "\uE8AB" },
                new[] { "Hubungkan HP", "\uE8EA" }, new[] { "Notifikasi HP", "\uE8BD" }, new[] { "Kode OTP", "\uE8D7" },
                new[] { "Notion", "\uE8F1" }, new[] { "Todoist", "\uE73E" }, new[] { "Kalender iCal", "\uE787" },
                new[] { "Sembunyikan island", "\uED1A" }, new[] { "Navigasi keyboard", "\uE765" }, new[] { "Mini", "\uE898" }, new[] { "Mikrofon", "\uE720" },
                new[] { "Catatan kilat", "\uE70B" }, new[] { "Cermin kamera", "\uE714" }, new[] { "Jeda dan lanjut", "\uE769" }, new[] { "Ulang dari awal", "\uE72C" },
                new[] { "Mundur 5 detik", "\uE76B" }, new[] { "Maju 5 detik", "\uE76C" }, new[] { "Lebih cepat", "\uE710" }, new[] { "Lebih lambat", "\uE738" },
                new[] { "Buka jendela teleprompter", "\uE8A7" }, new[] { "Hentikan", "\uE71A" }, new[] { "Pintasan bawaan", "\uE765" }, new[] { "Tambah aplikasi", "\uE710" }, new[] { "Format jam", "\uE823" }, new[] { "Pakai warna sendiri", "\uE790" }, new[] { "Simpan jadi paket", "\uE74E" }, new[] { "Pindai dari HP", "\uED14" }, new[] { "Aplikasi chat tambahan", "\uE8BD" }, new[] { "Pengirim prioritas", "\uE77B" }, new[] { "Senyap ikut Windows", "\uE708" }, new[] { "Suara", "\uE767" }, new[] { "Simpan isi rak", "\uE74E" }, new[] { "Kosongkan rak otomatis", "\uE916" }, new[] { "Ambil warna", "\uE790" }, new[] { "Coret layar", "\uE70F" }, new[] { "Ekspor pengaturan", "\uEDE1" }, new[] { "Dikte", "\uE720" },new[] { "Tombol dikte", "\uE765" }, new[] { "Bahasa ucapan", "\uE774" }, new[] { "Mesin dikte", "\uE720" }, new[] { "Key Groq", "\uE8D7" }, new[] { "Buat key Groq", "\uE774" }, new[] { "Model offline", "\uE896" }, new[] { "Siap dipakai", "\uE73E" }, new[] { "Mengunduh", "\uE896" }, new[] { "Unduh model", "\uE896" }, new[] { "Kamus dan snippet", "\uE70B" }, new[] { "Buang kata pengisi", "\uE74D" }, new[] { "Perintah baris baru", "\uE751" }, new[] { "Gaya per aplikasi", "\uE71D" }, new[] { "Kecilkan musik", "\uE8D6" }, new[] { "Tempel dikte terakhir", "\uE77F" }, new[] { "Rekam rapat", "\uE7C8" }, new[] { "Ringkasan dan to-do", "\uE8A5" }, new[] { "Folder transkrip", "\uE8B7" }, new[] { "Apa yang baru", "\uE789" }, new[] { "Tur Tyg", "\uE7C1" }, new[] { "GitHub", "\uE943" }, new[] { "Bicara", "\uE720" }, new[] { "Suruh Tyg", "\uE765" }, new[] { "Impor pengaturan", "\uE8B5" }, new[] { "Setel ulang pengaturan", "\uE72C" },
                new[] { "Banner pesan", "\uE8BD" }, new[] { "Banner Windows masih nyala", "\uE7BA" }, new[] { "Tyg penerima utama", "\uEA8F" }, new[] { "Mode berbagi layar", "\uE7F4" }, new[] { "Isi kiri", "\uE8A0" }, new[] { "Isi kanan", "\uE8A0" },
                new[] { "Rapikan Downloads", "\uE8B7" }, new[] { "Susunan folder", "\uE8B7" }, new[] { "Tawarkan saat", "\uEA8F" }, new[] { "Rapikan sekarang", "\uE8B7" }, new[] { "Urungkan rapikan terakhir", "\uE7A7" },
                new[] { "Layanan teks", "\uE8F2" }, new[] { "Mesin suara", "\uE720" }, new[] { "Yang dikirim", "\uE72E" }, new[] { "Perbaiki teks terpilih", "\uE8AC" }, new[] { "Terjemahkan teks terpilih", "\uE8C1" },
            };

            static char GlyphFor(string title)
            {
                foreach (var g in RowGlyphs)
                    if (Lang.T(g[0]) == title || g[0] == title) return g[1][0];
                if (title.StartsWith("Tyg")) return KitRow.MarkGlyph;
                return '\uE713';
            }

            KitRow Row(string title, string detail, Control field)
            {
                var r = new KitRow { Title = title, Detail = detail ?? "", Field = field, Height = (int)((string.IsNullOrEmpty(detail) ? 52 : 62) * Ui), Glyph = GlyphFor(title) };
                if (field != null)
                {
                    field.AccessibleName = title;
                    if (!string.IsNullOrEmpty(detail)) field.AccessibleDescription = detail;
                }
                return r;
            }

            // Controls with settings plumbing

            KitSwitch Switch(string key, bool fallback, Action<bool> after)
            {
                var s = new KitSwitch { Checked = settings.GetBool(key, fallback), Size = new Size((int)(46 * Ui), (int)(26 * Ui)) };
                s.CheckedChanged += delegate { if (building) return; if (after != null) after(s.Checked); else island.SetFlag(key, s.Checked); };
                return s;
            }

            KitSegmented Seg(string[] items, int selected, Action<int> changed)
            {
                float w = 0;
                using (var f = UiFont(12.5f)) foreach (var it in items) w = Math.Max(w, TextRenderer.MeasureText(it, f).Width);
                var c = new KitSegmented { Items = items, Size = new Size((int)((w + 30 * Ui) * items.Length), (int)(30 * Ui)) };
                c.Selected = selected;
                c.Changed += i => { if (!building) changed(i); };
                return c;
            }

            KitSlider Slider(int min, int max, int step, int value, Func<int, string> fmt, Action<int> changed)
            {
                var c = new KitSlider { Minimum = min, Maximum = max, Step = step, Value = Math.Max(min, Math.Min(max, value)), Format = fmt, ShowValue = true, Size = new Size((int)(270 * Ui), (int)(30 * Ui)) };
                c.Changed += v => { if (!building) { changed(v); content.Invalidate(true); } };
                return c;
            }

            KitPopup Popup(string[] items, int selected, Action<int> changed)
            {
                var c = new KitPopup { Items = items, Font = UiFont(12.5f) };
                c.Selected = selected;
                float w = 0;
                using (var f = UiFont(12.5f)) foreach (var it in items) w = Math.Max(w, TextRenderer.MeasureText(it + "  ▾", f).Width);
                c.Size = new Size((int)Math.Min(260 * Ui, w + 30 * Ui), (int)(30 * Ui));
                c.Changed += i => { if (!building) changed(i); };
                return c;
            }

            // YouTube link opened by "lagu biasa" or "lagu favoritku"
            KitRow FavRow()
            {
                string detail = Lang.T("Ucapkan \"lagu biasa\" atau \"lagu favoritku\", Tyg memutar tautan YouTube ini");
                var f = new KitField(Ui, false, "https://youtube.com/…", 500);
                f.Size = new Size((int)(300 * Ui), (int)(30 * Ui));
                f.Box.Text = settings.Get("fav.music", "");
                var row = Row(Lang.T("Lagu favorit"), detail, f);
                var back = new System.Windows.Forms.Timer { Interval = 2500 };
                back.Tick += delegate { back.Stop(); row.Detail = detail; row.Invalidate(); };
                f.Disposed += delegate { back.Dispose(); };
                Action save = delegate
                {
                    string text = f.Box.Text.Trim();
                    if (text == settings.Get("fav.music", "")) return;
                    bool ok = text.Length == 0 || Island.FavUrl(text) != null;
                    if (ok) { settings.Set("fav.music", text); settings.Save(); }
                    row.Detail = ok ? Lang.T("Tersimpan") : Lang.T("Tautan harus dari YouTube");
                    row.Invalidate();
                    back.Stop();
                    back.Start();
                };
                f.Submit = save;
                f.Box.LostFocus += delegate { save(); };
                return row;
            }

            // Comma list saved on Enter or leaving the box
            // Row says Tersimpan for a moment after a save
            KitRow ListRow(string title, string detail, string key, string cue)
            {
                var f = new KitField(Ui, false, cue, 300);
                f.Box.Text = settings.Get(key, "");
                var row = Row(title, detail, f);
                var back = new System.Windows.Forms.Timer { Interval = 2500 };
                back.Tick += delegate { back.Stop(); row.Detail = detail; row.Invalidate(); };
                f.Disposed += delegate { back.Dispose(); };
                Action save = delegate
                {
                    string clean = string.Join(", ", CommaList(f.Box.Text));
                    if (clean == settings.Get(key, "")) return;
                    settings.Set(key, clean);
                    settings.Save();
                    island.ApplyNotifLists();
                    row.Detail = Lang.T("Tersimpan");
                    row.Invalidate();
                    back.Stop();
                    back.Start();
                };
                f.Submit = save;
                f.Box.LostFocus += delegate { save(); };
                return row;
            }

            // Swatch row; a pick repaints island and window
            // Starting points that read well together
            static string[][] SwatchPresets(string key)
            {
                if (key == "bg") return new[] { new[] { "Hitam", "#000000" }, new[] { "Obsidian Sian", "#0A0F18" }, new[] { "Arang Gelap", "#111827" }, new[] { "Arang", "#1C1C1E" }, new[] { "Navy", "#0E1734" }, new[] { "Hijau tua", "#0F2A22" }, new[] { "Putih", "#FFFFFF" }, new[] { "Krem", "#F5EFE6" } };
                if (key == "text") return new[] { new[] { "Putih", "#FFFFFF" }, new[] { "Putih Sian", "#F8FAFC" }, new[] { "Putih lembut", "#EEF4FF" }, new[] { "Hitam", "#111111" }, new[] { "Cokelat tua", "#3B2F2F" } };
                var list = new System.Collections.Generic.List<string[]>();
                foreach (var a in Accents) if (a[1].StartsWith("#")) list.Add(a);
                return list.ToArray();
            }

            KitRow ColorRow(string key, string title, string detail)
            {
                var sw = new KitSwatch { Font = UiFont(12.5f), Value = island.CustomColor(key), Presets = SwatchPresets(key) };
                sw.Size = new Size(TextRenderer.MeasureText("      #DDDDDD", sw.Font).Width + (int)(32 * Ui), (int)(30 * Ui));
                sw.Picked += c => { island.SetCustomColor(key, c); BeginInvoke(new Action(Relayout)); };
                var row = Row(title, detail, sw);
                row.Glyph = '\uE790';
                return row;
            }

            string ContrastNote()
            {
                double c = Contrast(island.CustomColor("text"), island.CustomColor("bg"));
                string v = c.ToString("0.0", Lang.English ? System.Globalization.CultureInfo.InvariantCulture : new System.Globalization.CultureInfo("id-ID"));
                return c >= 4.5 ? Lang.F("Kontras dengan latar {0}:1", v) : Lang.F("Kontras {0}:1, teks sulit dibaca", v);
            }

            // Shortcut row: detail shows default or the clash
            KitRow HotkeyRow(HotkeyDef d)
            {
                var field = new KitHotkey { Font = UiFont(12.5f) };
                var row = Row(Lang.T(d.Name), HotkeyDetail(d), field);
                field.Size = new Size(TextRenderer.MeasureText("Ctrl+Alt+Shift+PageDown", field.Font).Width + (int)(32 * Ui), (int)(30 * Ui));
                field.Combo = island.HotkeyText(d.Id);
                field.Begin = delegate { island.HoldHotkeys(true); };
                field.End = delegate { island.HoldHotkeys(false); };
                field.Commit = combo =>
                {
                    string error = island.SetHotkey(d.Id, combo);
                    field.Combo = island.HotkeyText(d.Id);
                    row.Detail = error ?? HotkeyDetail(d);
                    field.AccessibleDescription = row.Detail;
                    row.Invalidate();
                    return error == null;
                };
                return row;
            }

            string HotkeyDetail(HotkeyDef d)
            {
                if (island.HotkeyTaken(d.Id)) return Lang.T("Dipakai aplikasi lain");
                return d.Fallback.Length == 0 ? Lang.T("Tanpa pintasan bawaan") : Lang.F("Bawaan: {0}", d.Fallback);
            }

            KitButton Button(string text, bool primary, Action click)
            {
                var b = new KitButton { Text = text, Primary = primary, Font = UiFont(12.5f) };
                b.Size = new Size(TextRenderer.MeasureText(text, b.Font).Width + (int)(32 * Ui), (int)(30 * Ui));
                b.Click += delegate { click(); };
                return b;
            }

            void Preview()
            {
                island.PreviewLayout(true);
                preview.Stop();
                preview.Start();
            }

            // Open on one tab while tuning it
            void Preview(int page)
            {
                island.PreviewPage(page);
                preview.Stop();
                preview.Start();
            }

            // Sections; search only fills the list
            void Build(string id, List<KitRow> rows, bool show)
            {
                var group = new List<KitRow>();
                Action flush = delegate { if (show) Group(group); group = new List<KitRow>(); };
                Action<string> cap = c => { if (show) { flush(); Caption(c); } };
                Action<KitRow> add = r => { rows.Add(r); group.Add(r); };
                switch (id)
                {
                    case "general":
                        add(VersionRow(null));
                        cap(Lang.T("Bahasa dan jam"));
                        add(Row(Lang.T("Bahasa"), null, Seg(new[] { "Indonesia", "English" }, Lang.English ? 1 : 0, i => { island.SetLanguage(i == 1); Relayout(); })));
                        add(Row(Lang.T("Format jam"), null, Seg(new[] { "14.30", "2.30 pm" }, Fmt.H24 ? 0 : 1, i => island.SetClock24(i == 0))));
                        cap(Lang.T("Sistem"));
                        KitRow startupRow = null;
                        startupRow = Row(Lang.T("Mulai bersama Windows"), StartupDetail(), StartupSwitch(delegate
                        {
                            if (startupRow == null) return;
                            startupRow.Detail = StartupDetail();
                            startupRow.Invalidate();
                        }));
                        add(startupRow);
                        add(Row(Lang.T("Cek versi baru"), Lang.T("Sekali sehari ke GitHub; unduhan hanya saat diminta"), Switch("update.check", true, on => { settings.Set("update.check", on); settings.Save(); })));
                        cap(Lang.T("Data"));
                        add(Row(Lang.T("Folder data"), Settings.Dir, Button(Lang.T("Buka"), false, delegate { try { Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); } catch (Exception) { } })));
                        KitRow io = null;
                        io = Row(Lang.T("Ekspor pengaturan"), Lang.T("Tanpa token, port, dan pasangan HP"), Button(Lang.T("Simpan…"), false, delegate
                        {
                            using (var d = new SaveFileDialog { FileName = "tyg-pengaturan.ini", Filter = "INI|*.ini", RestoreDirectory = true })
                            {
                                if (d.ShowDialog(this) != DialogResult.OK) return;
                                try { io.Detail = Lang.F("{0} pengaturan disimpan", island.ExportSettings(d.FileName)); }
                                catch (Exception ex) { io.Detail = Lang.T("Gagal menyimpan"); Log.Write("export: " + ex.Message); }
                                io.Invalidate();
                            }
                        }));
                        add(io);
                        KitRow inRow = null;
                        inRow = Row(Lang.T("Impor pengaturan"), Lang.T("Tyg dibuka ulang sesudahnya"), Button(Lang.T("Buka…"), false, delegate
                        {
                            using (var d = new OpenFileDialog { Filter = "INI|*.ini|*.*|*.*", RestoreDirectory = true })
                            {
                                if (d.ShowDialog(this) != DialogResult.OK) return;
                                int n = 0;
                                try { n = island.ImportSettings(d.FileName); }
                                catch (Exception ex) { Log.Write("import: " + ex.Message); }
                                if (n == 0) { inRow.Detail = Lang.T("Tidak ada pengaturan Tyg di berkas itu"); inRow.Invalidate(); return; }
                                island.RestartTyg();
                            }
                        }));
                        add(inRow);
                        // Second click within 4 s confirms
                        KitButton resetBtn = null;
                        KitRow resetRow = null;
                        string resetNote = Lang.T("Integrasi, agen, dan HP tetap tersambung");
                        var armed = new System.Windows.Forms.Timer { Interval = 4000 };
                        armed.Tick += delegate { armed.Stop(); resetBtn.Text = Lang.T("Setel ulang"); resetRow.Detail = resetNote; resetBtn.Invalidate(); resetRow.Invalidate(); };
                        resetBtn = Button(Lang.T("Setel ulang"), false, delegate
                        {
                            if (!armed.Enabled)
                            {
                                armed.Start();
                                resetBtn.Text = Lang.T("Klik lagi");
                                resetRow.Detail = Lang.T("Klik sekali lagi dalam 4 detik untuk menyetel ulang");
                                resetBtn.Invalidate();
                                resetRow.Invalidate();
                                return;
                            }
                            armed.Stop();
                            island.ResetSettings();
                            island.RestartTyg();
                        });
                        resetBtn.Disposed += delegate { armed.Dispose(); };
                        resetRow = Row(Lang.T("Setel ulang pengaturan"), resetNote, resetBtn);
                        resetRow.Glyph = '\uE7A7';
                        add(resetRow);
                        break;
                    case "look":
                        var styleNames = new List<string>();
                        foreach (var st in LookStyles) styleNames.Add(Lang.T(st[0]));
                        int styleAt = island.LookStyleAt();
                        // A mix of parts shows as its own entry; picking it changes nothing
                        if (styleAt < 0) { styleNames.Add(Lang.T("Racikan sendiri")); styleAt = styleNames.Count - 1; }
                        add(Row(Lang.T("Gaya"), Lang.T("Material, sudut, kaca, Dock, dan gerak sekaligus; tema dan warna tetap"),
                            Popup(styleNames.ToArray(), styleAt, i =>
                            {
                                if (i >= LookStyles.Length) return;
                                island.SetLookStyle(i);
                                BeginInvoke(new Action(Relayout));
                            })));
                        string themeMode = settings.Get("theme", "gelap");
                        add(Row(Lang.T("Tema"), themeMode == "otomatis" ? Lang.T("Mengikuti mode aplikasi Windows") : null,
                            Seg(new[] { Lang.T("Gelap"), Lang.T("Terang"), Lang.T("Otomatis") }, themeMode == "terang" ? 1 : themeMode == "otomatis" ? 2 : 0, i =>
                            {
                                island.SetThemeMode(i == 1 ? "terang" : i == 2 ? "otomatis" : "gelap");
                                BeginInvoke(new Action(Relayout));
                            })));
                        string mat = island.MaterialName;
                        add(Row(Lang.T("Material"), Lang.T("Hitam paling hemat daya"),
                            Seg(new[] { "Liquid", "Frost", Lang.T("Hitam") }, mat == "frost" ? 1 : mat == "solid" ? 2 : 0, i => { island.SetChoice("material", i == 1 ? "frost" : i == 2 ? "solid" : "liquid"); BeginInvoke(new Action(Relayout)); })));
                        string round = settings.Get("look.round", "bawaan");
                        add(Row(Lang.T("Sudut"), Lang.T("Panel, kartu, dan Dock; pil tetap bulat"),
                            Seg(new[] { Lang.T("Tegas"), Lang.T("Bawaan"), Lang.T("Bulat") }, round == "tegas" ? 0 : round == "bulat" ? 2 : 1, i =>
                            {
                                island.SetChoice("look.round", i == 0 ? "tegas" : i == 2 ? "bulat" : "bawaan");
                                BeginInvoke(new Action(Relayout));
                            })));
                        string clear = settings.Get("look.clear", "bawaan");
                        var clearSeg = Seg(new[] { Lang.T("Pekat"), Lang.T("Bawaan"), Lang.T("Bening") }, clear == "pekat" ? 0 : clear == "bening" ? 2 : 1, i =>
                        {
                            island.SetChoice("look.clear", i == 0 ? "pekat" : i == 2 ? "bening" : "bawaan");
                            BeginInvoke(new Action(Relayout));
                        });
                        clearSeg.Enabled = mat != "solid";
                        add(Row(Lang.T("Kaca"), mat == "solid" ? Lang.T("Material Hitam tidak tembus pandang") : Lang.T("Seberapa banyak desktop terlihat; teks tetap terbaca"), clearSeg));
                        var names = new List<string>();
                        int at = 0;
                        string accent = settings.Get("accent", "");
                        for (int i = 0; i < Accents.Length; i++) { names.Add(Lang.T(Accents[i][0])); if (Accents[i][1] == accent) at = i; }
                        bool custom = island.CustomOn;
                        var accentPick = Popup(names.ToArray(), at, i => island.SetAccentHex(Accents[i][1]));
                        accentPick.Enabled = !custom;
                        add(Row(Lang.T("Aksen"), custom ? Lang.T("Warna sendiri sedang dipakai") : settings.Get("theme.pack", "").Length > 0 ? Lang.T("Paket tema bisa menimpanya") : null, accentPick));
                        cap(Lang.T("Warna sendiri"));
                        var presetNames = new List<string> { Lang.T("Pilih preset…") };
                        int presetAt = 0;
                        if (custom)
                        {
                            string bgHex = HexOf(island.CustomColor("bg")), txtHex = HexOf(island.CustomColor("text")), accHex = HexOf(island.CustomColor("accent"));
                            for (int i = 0; i < ColorPresets.Length; i++)
                                if (bgHex == ColorPresets[i][1] && txtHex == ColorPresets[i][2] && accHex == ColorPresets[i][3]) presetAt = i + 1;
                        }
                        foreach (var pr in ColorPresets) presetNames.Add(Lang.T(pr[0]));
                        add(Row(Lang.T("Preset warna"), Lang.T("Setelan warna siap pakai untuk latar, teks, dan aksen"),
                            Popup(presetNames.ToArray(), presetAt, i =>
                            {
                                if (i <= 0) return;
                                var pr = ColorPresets[i - 1];
                                var bg = ColorTranslator.FromHtml(pr[1]);
                                island.SetThemeMode(bg.GetBrightness() > 0.5f ? "terang" : "gelap");
                                island.SetCustomColors(bg, ColorTranslator.FromHtml(pr[2]), ColorTranslator.FromHtml(pr[3]));
                                BeginInvoke(new Action(Relayout));
                            })));
                        add(Row(Lang.T("Pakai warna sendiri"), Lang.T("Menimpa warna paket tema, gambarnya tetap"), Switch("look.custom", false, on =>
                        {
                            island.SetCustom(on);
                            BeginInvoke(new Action(Relayout));
                        })));
                        if (custom)
                        {
                            add(ColorRow("bg", Lang.T("Latar"), Lang.T("Klik untuk memilih atau ambil dari layar")));
                            add(ColorRow("text", Lang.T("Teks"), ContrastNote()));
                            add(ColorRow("accent", Lang.T("Aksen"), Lang.T("Klik untuk memilih atau ambil dari layar")));
                            KitRow saved = null;
                            saved = Row(Lang.T("Simpan jadi paket"), Lang.T("Ke folder themes, lalu bisa ditambah gambar"), Button(Lang.T("Simpan"), false, delegate
                            {
                                try { saved.Detail = Lang.F("Tersimpan sebagai {0}", island.SaveCustomPack()); }
                                catch (Exception ex) { saved.Detail = Lang.T("Gagal menyimpan"); Log.Write("save pack: " + ex.Message); }
                                saved.Invalidate();
                            }));
                            add(saved);
                        }
                        break;
                    case "packs":
                        var packs = new List<string> { Lang.T("Tanpa") };
                        packs.AddRange(ThemePacks());
                        int packAt = Math.Max(0, packs.IndexOf(settings.Get("theme.pack", "")));
                        add(Row(Lang.T("Paket"), Lang.T("Folder di themes, berisi theme.ini dan gambar"), Popup(packs.ToArray(), packAt, i =>
                        {
                            settings.Set("theme.pack", i == 0 ? "" : packs[i]);
                            settings.Save();
                            island.ApplyPack();
                            Relayout();
                        })));
                        add(Row(Lang.T("Suara sapaan paket tema"), null, Switch("theme.voice", true, null)));
                        add(Row(Lang.T("Folder paket"), null, Button(Lang.T("Buka"), false, delegate
                        {
                            string dir = System.IO.Path.Combine(Settings.Dir, "themes");
                            try { System.IO.Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); } catch (Exception) { }
                        })));
                        break;
                    case "island":
                        add(PlaceRow());
                        int place = island.placeMode;
                        if (place == PlaceTop)
                            add(Row(Lang.T("Geser"), null, Slider(-40, 40, 5, settings.GetInt("position", 0), v => v == 0 ? Lang.T("tengah") : (v < 0 ? Lang.T("kiri") : Lang.T("kanan")) + " " + Math.Abs(v) + "%",
                                v => { island.SetLayout("position", v); Preview(); })));
                        else if (place == PlaceTopLeft || place == PlaceTopRight)
                            add(Row(Lang.T("Jarak dari pojok"), null, Slider(0, 240, 4, (int)island.placeInset, v => v + " px", v => island.SetPlaceValue("place.inset", v))));
                        else
                            add(Row(Lang.T("Tinggi"), Lang.T("Dari tepi atas layar"), Slider(0, 100, 2, (int)Math.Round(island.placeY * 100), v => v + "%", v => island.SetPlaceValue("place.y", v))));
                        cap(Lang.T("Bentuk"));
                        add(Row(Lang.T("Menempel di tepi layar"), island.TopBarOn ? Lang.T("Mati: pil mengambang di tengah bar atas, seperti MacBook") : Lang.T("Bentuk notch yang menyatu dengan tepi"), Switch("dock", true, v => { island.SetFlag("dock", v); Relayout(); })));
                        if (!island.Docked && place != PlaceLeft && place != PlaceRight)
                        {
                            int gapNow = (int)Math.Round(island.RestGap);
                            add(Row(Lang.T("Jarak dari atas"), Lang.T("Jarak pil mengambang dari tepi atas layar"),
                                Slider(GapMin, GapMax, 1, gapNow, v => v + " px", v => island.SetIslandGap(v))));
                        }
                        add(Row(Lang.T("Garis cahaya"), Lang.T("Progres timer, unduhan, dan cas di tepi island; kilau saat pesan masuk"), Switch("edge.light", true, null)));
                        cap(Lang.T("Ukuran dan layar"));
                        add(Row(Lang.T("Lebar panel"), null, Slider(440, 640, 8, (int)island.PanelW, v => v + " px", v => { island.SetLayout("panel.width", v); Preview(); })));
                        var screens = Screen.AllScreens;
                        var labels = new string[screens.Length];
                        string chosen = settings.Get("monitor", "");
                        int screenAt = 0;
                        for (int i = 0; i < screens.Length; i++)
                        {
                            labels[i] = Lang.F("Layar {0}", i + 1) + (screens[i].Primary ? " · " + Lang.T("utama") : "");
                            if (chosen.Length > 0 ? screens[i].DeviceName == chosen : screens[i].Primary) screenAt = i;
                        }
                        var mon = Popup(labels, screenAt, i => island.UseMonitor(screens[i].Primary ? "" : screens[i].DeviceName));
                        mon.Enabled = screens.Length > 1;
                        add(Row(Lang.T("Layar"), null, mon));
                        var reserve = Switch("reserve.top", false, on => { settings.Set("reserve.top", on); settings.Save(); island.ApplyReserve(); });
                        bool sideNow = place == PlaceLeft || place == PlaceRight;
                        reserve.Enabled = !sideNow;
                        add(Row(Lang.T("Sisakan ruang di tepi atas"), sideNow ? Lang.T("Hanya untuk letak di atas") : Lang.T("Jendela yang dimaksimalkan mulai di bawah island"), reserve));
                        break;
                    case "behave":
                        string mode = settings.Get("mini", "auto");
                        add(Row(Lang.T("Mode"), Lang.T("Otomatis: mini saat tertutup atau diam"),
                            Seg(new[] { Lang.T("Normal"), Lang.T("Mini"), Lang.T("Otomatis") }, mode == "normal" ? 0 : mode == "mini" ? 1 : 2, i => island.SetMiniMode(i == 0 ? "normal" : i == 1 ? "mini" : "auto"))));
                        add(Row(Lang.T("Notifikasi saat mini"), null, Switch("mini.notif", true, null)));
                        cap(Lang.T("Panel"));
                        bool byClick = settings.Get("panel.open", "hover") == "click";
                        var delay = Slider(150, 800, 50, settings.GetInt("panel.delay", 330), v => v + " ms", v => { settings.Set("panel.delay", v); settings.Save(); });
                        delay.Enabled = !byClick;
                        add(Row(Lang.T("Buka panel"), null, Seg(new[] { Lang.T("Arahkan kursor"), Lang.T("Klik") }, byClick ? 1 : 0, i =>
                        {
                            island.SetChoice("panel.open", i == 1 ? "click" : "hover");
                            delay.Enabled = i == 0;
                        })));
                        add(Row(Lang.T("Jeda buka"), Lang.T("Sebelum panel terbuka"), delay));
                        cap(Lang.T("Pojok layar"));
                        var cornerNames = Array.ConvertAll(Island.CornerActNames, n => Lang.T(n));
                        var cornerLabels = new[] { Lang.T("Kiri atas"), Lang.T("Kanan atas"), Lang.T("Kiri bawah"), Lang.T("Kanan bawah") };
                        for (int ci = 0; ci < Island.CornerKeys.Length; ci++)
                        {
                            string ck = Island.CornerKeys[ci];
                            int cat = Math.Max(0, Array.IndexOf(Island.CornerActs, Island.CornerAct(settings.Get(ck, "none"))));
                            add(Row(cornerLabels[ci], ci == 0 ? Lang.T("Diam sebentar di pojok layar untuk menjalankan aksinya. Pojok atas mengalah pada Bar atas.") : null,
                                Popup(cornerNames, cat, i => island.SetCorner(ck, Island.CornerActs[i]))));
                        }
                        cap(Lang.T("Zona jendela"));
                        var zoneNames = Array.ConvertAll(Island.ZoneLayoutNames, n => Lang.T(n));
                        var zoneLayout = Popup(zoneNames, Math.Max(0, Array.IndexOf(Island.ZoneLayouts, Island.ZoneLayout(settings.Get("zones.layout", "halves")))),
                            i => island.SetZones(settings.GetBool("zones.on", false), Island.ZoneLayouts[i]));
                        zoneLayout.Enabled = settings.GetBool("zones.on", false);
                        add(Row(Lang.T("Zona jendela"), Lang.T("Seret jendela sambil menahan Shift, lalu lepas di salah satu zona. Snap Windows tetap jalan seperti biasa."),
                            Switch("zones.on", false, on => { island.SetZones(on, settings.Get("zones.layout", "halves")); zoneLayout.Enabled = on; })));
                        add(Row(Lang.T("Susunan zona"), null, zoneLayout));
                        cap(Lang.T("Pengecualian aplikasi"));
                        var rules = island.ExceptRules();
                        foreach (var rule in rules)
                        {
                            var r = rule;
                            var modes = new[] { Lang.T("Sembunyikan island"), Lang.T("Tanpa notifikasi"), Lang.T("Hapus dari daftar") };
                            var appRow = Row(r.Name, r.Exe, Popup(modes, r.Mode == ExceptQuiet ? 1 : 0, i =>
                            {
                                if (i == 2) rules.Remove(r);
                                else r.Mode = i == 1 ? ExceptQuiet : ExceptHide;
                                island.SaveExceptRules(rules);
                                if (i == 2) BeginInvoke(new Action(Relayout));
                            }));
                            appRow.Glyph = '\uE71D';
                            add(appRow);
                        }
                        KitButton pick = null;
                        pick = Button(Lang.T("Pilih aplikasi"), false, delegate
                        {
                            var m = new ContextMenuStrip();
                            foreach (var app in island.OpenApps())
                            {
                                var a = app;
                                bool listed = rules.Exists(x => x.Exe == a.Exe);
                                m.Items.Add(new ToolStripMenuItem(a.Name, null, delegate
                                {
                                    rules.Add(a);
                                    island.SaveExceptRules(rules);
                                    BeginInvoke(new Action(Relayout));
                                }) { Enabled = !listed, ToolTipText = a.Exe });
                            }
                            if (m.Items.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.T("Tidak ada jendela aplikasi yang terbuka")) { Enabled = false });
                            MenuLook.Apply(m);
                            m.Closed += delegate { BeginInvoke(new Action(m.Dispose)); };
                            m.Show(pick, new Point(0, pick.Height));
                        });
                        add(Row(Lang.T("Tambah aplikasi"), Lang.T("Island menyingkir atau diam saat aplikasinya di depan"), pick));
                        break;
                    case "eyes":
                        EyeRows(cap, add);
                        break;
                    case "idle":
                        var face = Seg(new[] { Lang.T("Mata"), Lang.T("Jam") }, settings.Get("idle.face", "eyes") == "clock" ? 1 : 0, i =>
                        {
                            island.SetChoice("idle.face", i == 1 ? "clock" : "eyes");
                            BeginInvoke(new Action(Relayout));
                        });
                        face.Enabled = settings.GetBool("island.eyes", true);
                        add(Row(Lang.T("Saat diam"), face.Enabled ? Lang.T("Isi island ketika tidak ada aktivitas; atur matanya di halaman Mata") : Lang.T("Nyalakan Mata dulu di halaman Mata"), face));
                        add(Row(Lang.T("Sapa saat kembali"), Lang.T("Setelah terkunci 1 jam atau lebih: mata bangun, lalu cuaca dan kelas berikutnya"), Switch("island.greet", true, on => island.SetFlag("island.greet", on))));
                        add(Row(Lang.T("Animasi cas"), Lang.T("Kilau saat charger dicolok, dicabut, atau baterai penuh"), Switch("island.chargefx", true, on => island.SetFlag("island.chargefx", on))));
                        add(Row(Lang.T("Suara UI"), Lang.T("Bunyi pendek saat panel dibuka, pesan masuk, timer selesai, charger, dan Alt-Tab; diam saat Senyap, fokus, rapat, dan berbagi layar"), Switch("sound.ui", false, on => { island.SetFlag("sound.ui", on); if (on) island.PreviewUiSound(); })));
                        add(Row(Lang.T("Volume suara UI"), null, Slider(5, 100, 5, settings.GetInt("sound.ui.volume", 40), v => v + "%", v => { settings.Set("sound.ui.volume", v); settings.Save(); island.PreviewUiSound(); })));
                        cap(Lang.T("Isi samping"));
                        var slotNames = Array.ConvertAll(SlotNames, n => Lang.T(n));
                        foreach (var side in new[] { new[] { "idle.left", "Isi kiri" }, new[] { "idle.right", "Isi kanan" } })
                        {
                            string sk = side[0];
                            add(Row(Lang.T(side[1]), Lang.T("Di samping mata atau jam saat island diam"), Popup(slotNames, Math.Max(0, Array.IndexOf(SlotIds, settings.Get(sk, ""))), i => island.SetChoice(sk, SlotIds[i]))));
                        }
                        break;
                    case "tabs":
                        string style = settings.Get("tabs.style", "auto");
                        add(Row(Lang.T("Gaya tab"), Lang.T("Otomatis: titik bila tab banyak"),
                            Seg(new[] { Lang.T("Otomatis"), Lang.T("Ikon"), Lang.T("Titik") }, style == "icons" ? 1 : style == "dots" ? 2 : 0, i => island.SetChoice("tabs.style", i == 1 ? "icons" : i == 2 ? "dots" : "auto"))));
                        bool tabHoverOn = settings.Get("tabs.trigger", "click") == "hover";
                        add(Row(Lang.T("Pindah tab"), Lang.T("Gulir roda mouse selalu bisa"),
                            Seg(new[] { Lang.T("Klik"), Lang.T("Arahkan kursor") }, tabHoverOn ? 1 : 0, i => island.SetChoice("tabs.trigger", i == 1 ? "hover" : "click"))));
                        var openNames = new List<string> { Lang.T("Tab pertama") };
                        foreach (var n in PageNames) openNames.Add(Lang.T(n));
                        int openAt = Array.IndexOf(PageIds, settings.Get("panel.first", "")) + 1;
                        add(Row(Lang.T("Dibuka di"), null, Popup(openNames.ToArray(), Math.Max(0, openAt), i => island.SetLayout("panel.first", i > 0 ? PageIds[i - 1] : ""))));
                        cap(Lang.T("Tab yang tampil"));
                        // Shown in panel order, hidden after
                        var order = new List<int>(island.tabs);
                        for (int pg = 0; pg < PageNames.Length; pg++) if (!order.Contains(pg)) order.Add(pg);
                        tabFocus.Clear();
                        foreach (int pg in order) add(TabRow(pg));
                        break;
                    case "dock":
                        DockRows(cap, add);
                        break;
                    case "taskbar":
                        TaskbarRows(cap, add);
                        break;
                    case "home":
                        add(Row(Lang.T("Urutan kartu"), Lang.T("Otomatis: yang sedang berjalan naik ke atas"),
                            Seg(new[] { Lang.T("Otomatis"), Lang.T("Sesuai daftar") }, island.HomeAuto ? 0 : 1, i => { island.SetChoice("home.sort", i == 1 ? "list" : "auto"); Preview(PageHome); })));
                        cap(Lang.T("Kartu yang tampil"));
                        // Shown in order, hidden after
                        var cards = new List<HomeCard>(island.homeCards);
                        foreach (HomeCard c in Enum.GetValues(typeof(HomeCard))) if (!cards.Contains(c)) cards.Add(c);
                        tabFocus.Clear();
                        foreach (var c in cards) add(CardRow(c));
                        break;
                    case "music":
                        add(Row(Lang.T("Lirik di island"), null, Switch("lyrics", true, null)));
                        add(Row(Lang.T("Jendela lirik"), Lang.T("Lirik di jendela sendiri yang bisa digeser dan diubah ukurannya"), Switch("lyrics.win", false, null)));
                        string lk = island.LyricLook;
                        add(Row(Lang.T("Latar jendela lirik"), null, Seg(new[] { Lang.T("Sampul album"), Lang.T("Kaca"), Lang.T("Tembus") }, lk == "kaca" ? 1 : lk == "tembus" ? 2 : 0, i => island.SetLyricLook(i == 1 ? "kaca" : i == 2 ? "tembus" : "album"))));
                        add(Row(Lang.T("Cari lirik online"), Lang.T("Judul, artis, dan durasi ke LRCLIB, cadangannya NetEase"), Switch("lyrics.online", true, null)));
                        add(Row(Lang.T("Visualizer"), null, Switch("visualizer", true, null)));
                        add(FavRow());
                        break;
                    case "messages":
                        add(Row(Lang.T("Notifikasi pesan"), null, Switch("notif", true, on => { island.SetFlag("notif", on); Relayout(); })));
                        var body = Switch("notif.content", true, null);
                        body.Enabled = settings.GetBool("notif", true);
                        add(Row(Lang.T("Tampilkan isi pesan"), body.Enabled ? null : Lang.T("Ikut notifikasi pesan"), body));
                        string tint = settings.Get("notif.tint", "penuh");
                        add(Row(Lang.T("Warna aplikasi"), Lang.T("Lingkaran pengirim memakai warna aplikasinya, misalnya hijau untuk WhatsApp"),
                            Seg(new[] { Lang.T("Penuh"), Lang.T("Lembut"), Lang.T("Mati") }, tint == "lembut" ? 1 : tint == "mati" ? 2 : 0, i => island.SetChoice("notif.tint", i == 1 ? "lembut" : i == 2 ? "mati" : "penuh"))));
                        bool tygBanner = settings.Get("notif.banner", "auto") == "tyg";
                        add(Row(Lang.T("Banner pesan"), tygBanner ? Lang.T("Tyg selalu muncul; matikan banner Windows supaya tidak dobel") : Lang.T("Tyg muncul hanya untuk aplikasi yang banner Windows-nya mati"),
                            Seg(new[] { Lang.T("Otomatis"), "Tyg" }, tygBanner ? 1 : 0, i => { settings.Set("notif.banner", i == 1 ? "tyg" : "auto"); settings.Save(); Relayout(); })));
                        // Tyg first: one click turns Windows banners off, one click brings them back
                        int muted = settings.Get("notif.muted", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Length;
                        if (muted == 0)
                            add(Row(Lang.T("Tyg penerima utama"), Lang.T("Matikan banner Windows untuk chat, panggilan, dan screenshot"),
                                Button(Lang.T("Jadikan utama"), true, delegate
                                {
                                    int n = island.MakeTygPrimary();
                                    island.ShowOk('', n > 0 ? Lang.F("Banner Windows dimatikan untuk {0} aplikasi", n) : Lang.T("Banner Windows sudah mati"), Lang.T("Semua notifikasi lewat Tyg"), true);
                                    Relayout();
                                })));
                        else
                            add(Row(Lang.T("Tyg penerima utama"), Lang.F("Banner Windows dimatikan untuk {0} aplikasi", muted),
                                Button(Lang.T("Kembalikan banner Windows"), false, delegate { island.RestoreWindowsBanners(); Relayout(); })));
                        var doubled = island.DoubledApps();
                        if (tygBanner && doubled.Count > 0)
                            add(Row(Lang.T("Banner Windows masih nyala"), string.Join(", ", doubled.ToArray()), Button(Lang.T("Buka pengaturan Windows"), false, delegate { try { Process.Start("ms-settings:notifications"); } catch (Exception ex) { Log.Write("ms-settings: " + ex.Message); } })));
                        add(ListRow(Lang.T("Aplikasi chat tambahan"), Lang.T("Nama aplikasi dipisah koma, Enter menyimpan"), "notif.apps", "Element, Zalo"));
                        string share = settings.Get("share.mode", "auto");
                        add(Row(Lang.T("Mode berbagi layar"), Lang.T("Zoom, Meet, Teams: isi pesan disamarkan saat berbagi layar"),
                            Seg(new[] { Lang.T("Otomatis"), Lang.T("Nyala"), Lang.T("Mati") }, share == "on" ? 1 : share == "off" ? 2 : 0, i => island.SetChoice("share.mode", i == 1 ? "on" : i == 2 ? "off" : "auto"))));
                        add(ListRow(Lang.T("Pengirim prioritas"), Lang.T("Tetap muncul saat Senyap, Enter menyimpan"), "notif.vip", Lang.T("Ibu, dosen")));
                        break;
                    case "system":
                        cap(Lang.T("Keyboard"));
                        add(Row("Caps Lock", Lang.T("HUD saat ditekan, penanda selama nyala"), Switch("keys.caps", true, null)));
                        add(Row("Num Lock, Scroll Lock", Lang.T("HUD saat ditekan"), Switch("keys.num", false, null)));
                        add(Row(Lang.T("Bahasa input"), Lang.T("HUD saat layout keyboard berganti"), Switch("keys.lang", true, null)));
                        add(Row(Lang.T("Tombol volume"), Lang.T("HUD Tyg menggantikan pop-up volume Windows"), Switch("keys.volume", true, null)));
                        add(Row(Lang.T("Pop-up kecerahan Windows"), Lang.T("Disembunyikan, HUD Tyg yang tampil"), Switch("osd.hide", true, null)));
                        cap(Lang.T("Perangkat"));
                        if (island.hasBattery)
                        {
                            string[] pctModes = { "off", "battery", "always" };
                            var pctRow = Row(Lang.T("Persentase baterai"), Lang.T("Angka di samping ikon baterai di Dock dan bar atas"),
                                Popup(new[] { Lang.T("Mati"), Lang.T("Saat tidak mengecas"), Lang.T("Selalu") }, Math.Max(0, Array.IndexOf(pctModes, settings.Get("battery.percent", "off"))), i => island.SetChoice("battery.percent", pctModes[i])));
                            pctRow.Glyph = '';
                            add(pctRow);
                        }
                        int[] unplugAt = { 0, 80, 85, 90 };
                        add(Row(Lang.T("Ingatkan cabut charger"), Lang.T("Menjaga umur baterai"), Popup(new[] { Lang.T("Mati"), "80%", "85%", "90%" }, Math.Max(0, Array.IndexOf(unplugAt, settings.GetInt("battery.unplug", 0))), i => { settings.Set("battery.unplug", unplugAt[i]); settings.Save(); })));
                        add(Row(Lang.T("Flashdisk"), Lang.T("Saat dicolok, dengan tombol Buka dan Keluarkan"), Switch("drives", true, null)));
                        cap(Lang.T("Suhu laptop"));
                        string saver = Saver.Clean(settings.Get("power.saver", "auto"));
                        add(Row(Lang.T("Hemat daya"), Lang.T("Kaca, mata, dan visualizer digambar lebih jarang supaya laptop lebih dingin. Otomatis: saat pakai baterai atau Penghemat energi nyala"),
                            Seg(new[] { Lang.T("Otomatis"), Lang.T("Selalu"), Lang.T("Mati") }, saver == "on" ? 1 : saver == "off" ? 2 : 0, i => island.SetChoice("power.saver", i == 1 ? "on" : i == 2 ? "off" : "auto"))));
                        bool tempWarn = settings.GetBool("temp.warn", true);
                        add(Row(Lang.T("Peringatan panas berlebih"), island.TempTip(), Switch("temp.warn", true, v => { island.SetFlag("temp.warn", v); Relayout(); })));
                        if (CpuSensor.Installed)
                        {
                            add(Row(Lang.T("Sensor CPU akurat"), island.SensorTip(), Switch("temp.driver", false, v => { island.SetFlag("temp.driver", v); Relayout(); })));
                            add(Row(Lang.T("Hapus sensor CPU"), Lang.T("Menghapus tugas Admin dan salinan Tyg di Program Files. Driver PawnIO tetap terpasang"),
                                Button(Lang.T("Hapus"), false, delegate { island.SetupSensor(false, delegate { if (!IsDisposed) Relayout(); }); })));
                        }
                        else add(Row(Lang.T("Sensor CPU akurat"), island.SensorTip(), Button(Lang.T("Pasang"), false, delegate { island.SetupSensor(true, delegate { if (!IsDisposed) Relayout(); }); })));
                        add(Row(Lang.T("Satuan suhu"), null, Seg(new[] { "°C", "°F" }, settings.Get("temp.unit", "c") == "f" ? 1 : 0, i => { Thermal.Fahrenheit = i == 1; island.SetChoice("temp.unit", i == 1 ? "f" : "c"); Relayout(); })));
                        var tempLimit = Slider(70, 95, 1, settings.GetInt("temp.limit", 85), v => Thermal.Format(v), v => { settings.Set("temp.limit", v); settings.Save(); });
                        tempLimit.Enabled = tempWarn;
                        add(Row(Lang.T("Batas peringatan"), Lang.T("Muncul setelah dua bacaan berturut-turut di atas batas"), tempLimit));
                        var tempCool = Popup(Array.ConvertAll(TempCooldowns, m => Lang.F("{0} menit", m)), Math.Max(0, Array.IndexOf(TempCooldowns, settings.GetInt("temp.cooldown", 5))), i => { settings.Set("temp.cooldown", TempCooldowns[i]); settings.Save(); });
                        tempCool.Enabled = tempWarn;
                        add(Row(Lang.T("Ingatkan lagi tiap"), Lang.T("Selama masih panas; dianggap reda setelah turun 3°C di bawah batas"), tempCool));
                        var tempSound = Switch("temp.sound", false, null);
                        tempSound.Enabled = tempWarn;
                        add(Row(Lang.T("Suara peringatan"), null, tempSound));
                        add(Row(Lang.T("Coba peringatan"), Lang.T("Tampilan dan suara yang sama dengan peringatan asli"), Button(Lang.T("Uji peringatan"), false, delegate { island.TestTempWarn(); })));
                        cap(Lang.T("Lainnya"));
                        add(Row(Lang.T("Kelas yang berlangsung"), null, Switch("class.island", true, null)));
                        add(Row(Lang.T("Progres unduhan"), null, Switch("downloads", true, null)));
                        add(Row(Lang.T("Mode rapat"), Lang.T("Mikrofon dipakai lebih dari 20 detik: durasi tampil, notifikasi biasa ditahan"), Switch("meeting", true, null)));
                        cap(Lang.T("Waktu layar"));
                        add(Row(Lang.T("Catat waktu layar"), Lang.T("Waktu per aplikasi dari jendela di depan, tanpa judul jendela. Disimpan di laptop ini 30 hari."),
                            Switch("screentime.on", false, on => { island.SetFlag("screentime.on", on); BeginInvoke(new Action(Relayout)); })));
                        if (settings.GetBool("screentime.on", false))
                            add(Row(Lang.T("Laporan 7 hari"), null, Button(Lang.T("Buka laporan"), false, delegate { island.OpenScreenTime(); })));
                        KitButton clearScreen = null;
                        clearScreen = Button(Lang.T("Hapus riwayat"), false, delegate
                        {
                            if (clearScreen.Text != Lang.T("Yakin hapus?")) { clearScreen.Text = Lang.T("Yakin hapus?"); return; }
                            island.ClearScreenTime();
                            clearScreen.Text = Lang.T("Terhapus");
                            clearScreen.Enabled = false;
                        });
                        add(Row(Lang.T("Hapus riwayat waktu layar"), Lang.T("Klik dua kali untuk menghapus semua hari yang tersimpan"), clearScreen));
                        break;
                    case "files":
                        cap(Lang.T("Rak"));
                        add(Row(Lang.T("Rak berkas"), Lang.T("Jalur berkas saja, hanya di memori"), Switch("shelf", true, null)));
                        add(Row(Lang.T("Simpan isi rak"), Lang.T("Jalur berkas tetap ada setelah Tyg dibuka lagi"), Switch("shelf.keep", false, on => { settings.Set("shelf.keep", on); settings.Save(); island.SaveShelf(); })));
                        int[] expireAt = { 0, 24, 72 };
                        add(Row(Lang.T("Kosongkan rak otomatis"), null, Popup(new[] { Lang.T("Tidak"), Lang.T("Setelah 1 hari"), Lang.T("Setelah 3 hari") },
                            Math.Max(0, Array.IndexOf(expireAt, settings.GetInt("shelf.expire", 0))), i => { settings.Set("shelf.expire", expireAt[i]); settings.Save(); })));
                        cap(Lang.T("Berkas dan gambar"));
                        add(Row(Lang.T("Ubah format"), Lang.T("Kotak di samping Rak saat berkas diseret ke island"), Switch("convert", true, null)));
                        add(Row(Lang.T("Riwayat clipboard"), Lang.T("Hanya di memori"), Switch("clipboard", false, null)));
                        add(Row(Lang.T("Preview screenshot"), Lang.T("Gambar yang disalin tampil di island"), Switch("shots", true, null)));
                        cap(Lang.T("Rekam layar"));
                        bool recBusy = island.ScreenRecOn || island.ScreenRecCounting;
                        var recBtn = Button(recBusy ? Lang.T("Hentikan") : Lang.T("Mulai rekam"), !recBusy, delegate { island.ToggleScreenRec(); BeginInvoke(new Action(Relayout)); });
                        recBtn.Enabled = !island.screenRecSaving;
                        add(Row(Lang.T("Rekam layar"), Lang.F("MP4 ke folder Video › Tyg, lalu masuk Rak. Pintasan {0}", island.HotkeyText(ScreenRecHotkey)), recBtn));
                        add(Row(Lang.T("Yang direkam"), Lang.T("Jendela paling depan: area jendela itu saat mulai"), Seg(new[] { Lang.T("Seluruh layar"), Lang.T("Jendela") }, settings.Get("screenrec.area", "screen") == "window" ? 1 : 0, i => { settings.Set("screenrec.area", i == 1 ? "window" : "screen"); settings.Save(); })));
                        add(Row(Lang.T("Suara sistem"), Lang.T("Musik, video, dan suara aplikasi"), Switch("screenrec.sound", true, null)));
                        add(Row(Lang.T("Mikrofon"), Lang.T("Suaramu ikut direkam"), Switch("screenrec.mic", false, null)));
                        add(Row(Lang.T("Frame per detik"), Lang.T("60 lebih mulus, berkas lebih besar"), Seg(new[] { "30", "60" }, settings.GetInt("screenrec.fps", 30) == 60 ? 1 : 0, i => { settings.Set("screenrec.fps", i == 1 ? 60 : 30); settings.Save(); })));
                        add(Row(Lang.T("Tampilkan kursor"), null, Switch("screenrec.cursor", true, null)));
                        add(Row(Lang.T("Hitung mundur 3 detik"), Lang.T("Klik island untuk membatalkan"), Switch("screenrec.countdown", true, null)));
                        add(Row(Lang.T("Folder video"), null, Button(Lang.T("Buka"), false, delegate { island.OpenScreenRecFolder(); })));
                        cap(Lang.T("Downloads"));
                        add(Row(Lang.T("Rapikan Downloads"), Lang.T("Berkas lepas dipindah ke folder per jenis; bisa diurungkan 1 jam"), Switch("tidy", false, on => { island.SetFlag("tidy", on); Relayout(); })));
                        add(Row(Lang.T("Susunan folder"), Lang.T("Folder lama tidak diubah"), Seg(new[] { Lang.T("Per jenis"), Lang.T("Tahun, lalu jenis") }, settings.Get("tidy.layout", "type") == "year" ? 1 : 0, i => { settings.Set("tidy.layout", i == 1 ? "year" : "type"); settings.Save(); })));
                        int[] nudgeAt = { 0, 5, 15, 30 };
                        add(Row(Lang.T("Tawarkan saat"), Lang.T("Jumlah berkas lepas sebelum Tyg bertanya"), Popup(new[] { Lang.T("Tidak pernah"), Lang.F("{0} berkas", 5), Lang.F("{0} berkas", 15), Lang.F("{0} berkas", 30) },
                            Math.Max(0, Array.IndexOf(nudgeAt, settings.GetInt("tidy.nudge", 15))), i => { settings.Set("tidy.nudge", nudgeAt[i]); settings.Save(); })));
                        add(Row(Lang.T("Rapikan sekarang"), Lang.T("Berkas yang masih diunduh atau dipakai dilewati"), Button(Lang.T("Rapikan"), false, delegate { island.RunTidy(); })));
                        int undoLeft = island.TidyUndoLeft();
                        if (undoLeft > 0) add(Row(Lang.T("Urungkan rapikan terakhir"), Lang.F("Masih bisa {0} menit lagi", undoLeft), Button(Lang.T("Urungkan"), false, delegate { island.UndoTidy(); Relayout(); })));
                        break;
                    case "agents":
                        island.HooksInstalled();
                        add(Row("Claude Code", island.hookProfiles == 0 ? Lang.T("tidak ditemukan") : island.hooksOn ? Lang.F("terhubung · {0} profil", island.hookProfiles) : Lang.T("belum terhubung"),
                            AgentButton(island.hookProfiles > 0, island.hooksOn, delegate { island.ToggleHooks(); Relayout(); })));
                        foreach (var agentId in AgentSetup.Ids)
                        {
                            string aid = agentId;
                            bool present = AgentSetup.Present(aid), on = false;
                            try { on = present && AgentSetup.Installed(aid); } catch (Exception) { }
                            var agentRow = Row(AgentSetup.Label(aid), !present ? Lang.T("tidak ditemukan") : on ? Lang.T("terhubung") : Lang.T("belum terhubung"),
                                AgentButton(present, on, delegate { island.ToggleAgent(aid); Relayout(); }));
                            agentRow.Glyph = '\uE756';
                            add(agentRow);
                        }
                        // One switch: every agent's quota
                        var quota = new KitSwitch { Checked = island.QuotaOn, Size = new Size((int)(46 * Ui), (int)(26 * Ui)) };
                        quota.CheckedChanged += delegate { if (building) return; island.SetQuota(quota.Checked); Relayout(); };
                        add(Row(Lang.T("Kuota agent"), island.QuotaNote(), quota));
                        cap(Lang.T("Pemberitahuan"));
                        add(Row(Lang.T("Suara"), Lang.T("Saat agen minta izin atau selesai, dan saat --run selesai"), Switch("sound.agent", false, null)));
                        cap(Lang.T("Server hook"));
                        int port = island.hub != null ? island.hub.Port : settings.GetInt("agent.port", 47821);
                        add(Row(Lang.F("Port {0}", port), port == 47821 ? Lang.T("Port bawaan lama; port acak lebih sulit ditebak") : Lang.T("Hanya bisa dijangkau dari laptop ini"),
                            Button(Lang.T("Ganti port acak"), false, delegate { island.MoveToRandomPort(); Relayout(); })));
                        add(Row(Lang.T("Menahan izin"), Lang.T("Lewat batas ini, izin dijawab di terminal"), Slider(30, 300, 10, settings.GetInt("agent.wait", 110), v => v + Lang.T(" dtk"), v => { settings.Set("agent.wait", v); settings.Save(); })));
                        break;
                    case "dikte":
                        DictateRows(add, cap);
                        break;
                    case "ai":
                        AiRows(add, cap);
                        break;
                    case "siap":
                        SiapRows(add, cap);
                        break;
                    case "phone":
                        var phoneSw = Switch("phone", false, on =>
                        {
                            // Saved so it starts with Tyg
                            settings.Set("phone", on);
                            settings.Save();
                            if (on) island.StartPhone(); else island.StopPhone();
                            BeginInvoke(new Action(Relayout));
                        });
                        if (island.phone != null) phoneSw.Checked = true;
                        add(Row(Lang.T("Hubungkan HP"), Lang.T("Tyg di Android, lewat Wi-Fi yang sama"), phoneSw));
                        if (island.phone != null)
                        {
                            if (island.phone.Error != null) add(Row(island.phone.Error, null, null));
                            string pc = PhoneLink.Address() + ":" + island.phone.Port;
                            string pair = island.phone.Code;
                            add(Row(pair != null ? pair : island.phone.IsPaired ? Lang.F("Tersambung ke {0}", island.phone.Device) : Lang.T("Belum ada HP"),
                                pair != null ? Lang.F("Alamat {0} · berlaku 5 menit", pc) : Lang.F("Alamat {0}", pc),
                                Button(island.phone.IsPaired ? Lang.T("Ganti HP") : Lang.T("Buat kode"), false, delegate { island.phone.Forget(); island.phone.NewCode(); Relayout(); })));
                            if (pair != null)
                            {
                                var link = island.phone;
                                var qr = new KitQr(PhoneLink.PairLink(link.Port, pair)) { Size = new Size((int)(168 * Ui), (int)(168 * Ui)), AccessibleName = Lang.T("Kode QR pasangan") };
                                // Paired, expired, or replaced: rebuild
                                qr.StillValid = () => link.Code == pair;
                                qr.Expired += () => BeginInvoke(new Action(Relayout));
                                var qrRow = Row(Lang.T("Pindai dari HP"), Lang.T("Di HP: Integrasi › Laptop › Pindai QR"), qr);
                                qrRow.Height = (int)(188 * Ui);
                                add(qrRow);
                            }
                        }
                        cap(Lang.T("Dari HP"));
                        // Meaningless until a phone is linked
                        bool linked = island.phone != null;
                        var fromNotifs = Switch("phone.notifs", true, null);
                        var fromOtp = Switch("phone.otp", true, null);
                        fromNotifs.Enabled = fromOtp.Enabled = linked;
                        add(Row(Lang.T("Notifikasi HP"), linked ? Lang.T("Pesan dari HP ikut masuk ke Pesan") : Lang.T("Nyalakan Hubungkan HP dulu"), fromNotifs));
                        add(Row(Lang.T("Kode OTP"), linked ? Lang.T("Di island; hilang dari clipboard 1 menit kemudian") : Lang.T("Nyalakan Hubungkan HP dulu"), fromOtp));
                        break;
                    case "kulia":
                    case "integrasi":
                        Integrations(add, cap, show);
                        break;
                    case "remind":
                        var cities = new List<string>();
                        int cityAt = 0;
                        string city = settings.Get("pray.city", "");
                        foreach (var c in Cities.List) { if ((string)c[0] == city) cityAt = cities.Count; cities.Add((string)c[0]); }
                        cap(Lang.T("Ibadah"));
                        add(Row(Lang.T("Sholat"), Lang.T("Dihitung di laptop ini, metode Kemenag"), Switch("pray", false, on =>
                        {
                            if (on && city.Length == 0) settings.Set("pray.city", cities[cityAt]);
                            settings.Set("pray", on);
                            settings.Save();
                            island.prayToday = null;
                            island.Kick();
                            BeginInvoke(new Action(Relayout));
                        })));
                        add(Row(Lang.T("Kota"), null, Popup(cities.ToArray(), cityAt, i => { settings.Set("pray.city", cities[i]); settings.Save(); island.prayToday = null; island.Kick(); })));
                        var weatherSw = Switch("weather", false, null);
                        weatherSw.Enabled = island.PrayCity() != null;
                        add(Row(Lang.T("Cuaca dan hujan"), weatherSw.Enabled ? Lang.T("Suhu di Ringkasan dan peringatan hujan, dari Open-Meteo") : Lang.T("Pilih kota dulu"), weatherSw));
                        var weatherFxSw = Switch("island.weatherfx", true, on => island.SetFlag("island.weatherfx", on));
                        weatherFxSw.Enabled = weatherSw.Enabled;
                        add(Row(Lang.T("Cuaca hidup di island"), Lang.T("Hujan, awan, salju, atau cahaya matahari bergerak pelan di island saat diam"), weatherFxSw));
                        add(Row(Lang.T("Ingatkan sebelum"), null, Slider(0, 30, 5, settings.GetInt("pray.before", 10), v => v == 0 ? Lang.T("tidak") : v + Lang.T(" menit"), v => { settings.Set("pray.before", v); settings.Save(); })));
                        // Adzan rows only once Sholat is on
                        if (settings.GetBool("pray", false))
                        {
                            add(Row(Lang.T("Suara adzan"), null, SoundSetting("sound.pray", Lang.T("Bawaan"))));
                            add(Row(Lang.T("Suara sebelum waktu"), null, SoundSetting("sound.pray.before", Lang.T("Bawaan"))));
                        }
                        IbadahRows(add, cap);
                        cap(Lang.T("Kesehatan"));
                        add(Row(Lang.T("Minum air"), null, Switch("drink", false, null)));
                        add(Row(Lang.T("Selang minum"), null, Slider(30, 120, 15, settings.GetInt("drink.every", 60), v => v + Lang.T(" menit"), v => { settings.Set("drink.every", v); settings.Save(); })));
                        add(Row(Lang.T("Target harian"), null, Slider(4, 12, 1, island.DrinkGoal, v => v + Lang.T(" gelas"), v => { settings.Set("drink.goal", v); settings.Save(); })));
                        add(Row(Lang.T("Suara minum"), null, SoundSetting("sound.drink", Lang.T("Bawaan"))));
                        add(Row(Lang.T("Istirahat mata 20-20-20"), Lang.T("Tiap 20 menit di layar, pandang jauh 20 detik"), Switch("eyes", false, null)));
                        add(Row(Lang.T("Suara istirahat mata"), null, SoundSetting("sound.eyes", Lang.T("Bawaan"))));
                        add(Row(Lang.T("Peregangan"), null, Switch("stretch", false, null)));
                        add(Row(Lang.T("Selang peregangan"), null, Slider(30, 120, 15, settings.GetInt("stretch.every", 60), v => v + Lang.T(" menit"), v => { settings.Set("stretch.every", v); settings.Save(); })));
                        add(Row(Lang.T("Suara peregangan"), null, SoundSetting("sound.stretch", Lang.T("Bawaan"))));
                        cap(Lang.T("Timer"));
                        add(Row(Lang.T("Tahan notifikasi saat fokus"), Lang.T("Dirangkum saat fokus selesai; pengirim prioritas tetap muncul"), Switch("focus.hold", true, null)));
                        add(Row(Lang.T("Istirahat fokus"), null, Slider(1, 30, 1, settings.GetInt("focus.break", 5), v => v + Lang.T(" menit"), v => { settings.Set("focus.break", v); settings.Save(); })));
                        add(Row(Lang.T("Siklus fokus otomatis"), Lang.T("Sesudah istirahat, fokus berikutnya mulai sendiri"), Switch("focus.cycle", false, null)));
                        add(Row(Lang.T("Istirahat panjang"), Lang.T("Tiap 4 sesi saat siklus nyala"), Slider(10, 30, 5, settings.GetInt("focus.long", 15), v => v + Lang.T(" menit"), v => { settings.Set("focus.long", v); settings.Save(); })));
                        add(Row(Lang.T("Penjaga fokus"), Lang.T("Diingatkan saat membuka aplikasi atau situs pengganggu"), Switch("focus.guard", false, null)));
                        add(ListRow(Lang.T("Aplikasi pengganggu"), Lang.T("Nama aplikasi atau situs, Enter menyimpan"), "focus.apps", Lang.T("youtube, instagram, discord")));
                        break;
                    case "access":
                        add(Row(Lang.T("Tampil di rekaman layar"), Lang.T("Ikut screenshot dan screen share, tanpa efek kaca"), Switch("capture.show", false, null)));
                        add(Row(Lang.T("Umumkan ke pembaca layar"), null, Switch("a11y.announce", true, null)));
                        string motion = settings.Get("motion.reduce", "auto");
                        add(Row(Lang.T("Kurangi gerak"), Lang.T("Tanpa pantulan dan efek terbang"),
                            Seg(new[] { Lang.T("Otomatis"), Lang.T("Nyala"), Lang.T("Mati") }, motion == "1" ? 1 : motion == "0" ? 2 : 0, i => island.SetChoice("motion.reduce", i == 1 ? "1" : i == 2 ? "0" : "auto"))));
                        string feel = settings.Get("motion.feel", "bawaan");
                        add(Row(Lang.T("Gerak"), Lang.T("Kecepatan dan pantulan island"),
                            Seg(new[] { Lang.T("Tenang"), Lang.T("Bawaan"), Lang.T("Lincah") }, feel == "tenang" ? 0 : feel == "lincah" ? 2 : 1, i => island.SetChoice("motion.feel", i == 0 ? "tenang" : i == 2 ? "lincah" : "bawaan"))));
                        add(Row(Lang.T("Senyap"), Lang.T("Hanya izin, tenggat, sholat, dan timer yang muncul"), Switch("dnd", false, null)));
                        add(Row(Lang.T("Senyap ikut Windows"), Lang.T("Ikut menyala saat Jangan ganggu Windows aktif"), Switch("dnd.follow", false, null)));
                        break;
                    case "keys":
                        // How to change, said once up top
                        cap(Lang.T("Klik pintasan, lalu tekan kombinasi baru. Backspace mengosongkan, Esc batal."));
                        bool prompterCap = false;
                        foreach (var d in Hotkeys)
                        {
                            if (d.Prompter && !prompterCap) { cap(Lang.T("Teleprompter, hanya selama berjalan")); prompterCap = true; }
                            add(HotkeyRow(d));
                        }
                        flush();
                        add(Row(Lang.T("Pintasan bawaan"), null, Button(Lang.T("Kembalikan"), false, delegate { island.ResetHotkeys(); Relayout(); })));
                        break;
                    case "about":
                        add(VersionRow(Button("GitHub", false, delegate { OpenUrl("https://github.com/andratyg/LiquidIsland"); })));
                        KitRow buildRow;
                        if (BuildMark.Official)
                            buildRow = Row(Lang.T("Build resmi"), Lang.F("Dibangun GitHub Actions di {0} · commit {1}", BuildMark.Repo, BuildMark.Commit), null);
                        else
                            buildRow = Row(Lang.T("Build tidak resmi"), Lang.F("Bukan rilis dari {0}; versi resmi hanya ada di halaman Rilis", BuildMark.Repo),
                                Button(Lang.T("Rilis resmi"), false, delegate { OpenUrl("https://github.com/andratyg/LiquidIsland/releases"); }));
                        buildRow.Glyph = BuildMark.Official ? '\uE73E' : '\uE7BA';
                        add(buildRow);
                        add(UpdateRow());
                        var notes = WhatsNew.For(AppVersion);
                        if (notes != null) add(Row(Lang.T("Apa yang baru"), Lang.F("Ringkasan Tyg {0}", AppVersion), Button(Lang.T("Lihat"), false, delegate { island.ShowWhatsNew(this, new List<WhatsNew.Note> { notes }); })));
                        add(Row(Lang.T("Tur Tyg"), Lang.T("Kenalan lagi dengan fitur utama Tyg"), Button(Lang.T("Mulai tur"), false, delegate { Close(); island.StartTour(); })));
                        add(Row(Lang.T("Layanan luar"), Lang.T("Lirik, Kulia, GitHub, cuaca, integrasi, dan layanan AI; semua bisa dimatikan"), null));
                        string reportMode = Reports.Mode(settings);
                        add(Row(Lang.T("Laporan masalah"), Lang.T("Error dan macet dikirim ke Andra tanpa isi pribadi"),
                            Seg(new[] { Lang.T("Tanya"), Lang.T("Otomatis"), Lang.T("Mati") }, reportMode == "otomatis" ? 1 : reportMode == "mati" ? 2 : 0,
                                i => island.SetReportMode(i == 1 ? "otomatis" : i == 2 ? "mati" : "tanya"))));
                        cap(Lang.T("Pembuat"));
                        var maker = Row("Nara Andra Tyaga", Lang.T("Andra (@andratyg) · membuat dan merawat Tyg"), null);
                        maker.Glyph = '';
                        add(maker);
                        add(Row("GitHub", "@andratyg · " + Lang.T("kode Tyg dan proyek lainnya"), Button(Lang.T("Buka profil"), false, delegate { OpenUrl("https://github.com/andratyg"); })));
                        add(Row(Lang.T("Portofolio"), "naraandratyaga.my.id", Button(Lang.T("Buka"), false, delegate { OpenUrl("https://www.naraandratyaga.my.id/"); })));
                        cap(Lang.T("Dukung Tyg"));
                        var support = Row("QRIS", Lang.T("Traktir Andra lewat GoPay, OVO, DANA, ShopeePay, atau m-banking"), Button(Lang.T("Tampilkan QRIS"), true, delegate { using (var w = new QrisWindow()) w.ShowDialog(this); }));
                        support.Glyph = '';
                        add(support);
                        break;
                }
                flush();
            }

            // Check now; found build installs here
            KitRow UpdateRow()
            {
                KitRow row = null;
                KitButton b = null;
                Action show = delegate
                {
                    if (row.IsDisposed) return;
                    bool found = island.newVersion != null;
                    b.Text = found ? (island.newAsset != null ? Lang.T("Perbarui") : "GitHub") : Lang.T("Cek pembaruan");
                    b.Primary = found;
                    b.Enabled = !island.checking && !island.updating;
                    b.Width = TextRenderer.MeasureText(b.Text, b.Font).Width + (int)(32 * Ui);
                    row.Detail = island.UpdateText();
                    b.AccessibleDescription = row.Detail;
                    if (row.Parent != null) PlaceField(row);
                    b.Invalidate();
                    row.Invalidate();
                };
                b = Button(Lang.T("Cek pembaruan"), false, delegate
                {
                    if (island.newVersion != null) island.InstallUpdate();
                    else island.CheckUpdate(true);
                });
                row = Row(Lang.T("Pembaruan"), island.UpdateText(), b);
                show();
                island.UpdateChanged += show;
                row.Disposed += delegate { island.UpdateChanged -= show; };
                return row;
            }

            // Tab row: grip | icon, name, switch
            readonly Dictionary<string, Control> tabFocus = new Dictionary<string, Control>();

            KitRow TabRow(int page)
            {
                int at = Array.IndexOf(island.tabs, page);
                string name = Lang.T(PageNames[page]);
                var sw = new KitSwitch { Checked = at >= 0, Size = new Size((int)(46 * Ui), (int)(26 * Ui)) };
                sw.CheckedChanged += delegate
                {
                    if (building) return;
                    var list = new List<int>(island.tabs);
                    if (sw.Checked && !list.Contains(page)) list.Add(page);
                    else if (!sw.Checked && list.Count > 1) list.Remove(page);
                    island.SetLayout("panel.tabs", island.TabIds(list));
                    Preview();
                    RefillTabs(page + "sw", true, true);
                };
                tabFocus[page + "sw"] = sw;
                var r = Row(name, null, sw);
                r.Lead = 38;
                if (at < 0) return r;
                r.Divider = true;
                var grip = new TabGrip { Size = new Size((int)(30 * Ui), (int)(30 * Ui)), AccessibleName = Lang.F("Urutan {0}", name), AccessibleDescription = Lang.T("Seret, atau tekan panah atas dan bawah") };
                grip.Location = new Point((int)(5 * Ui), (r.Height - grip.Height) / 2);
                grip.Dropped = to => MoveTabTo(page, to);
                grip.Nudge = step => MoveTabTo(page, at + step);
                r.Controls.Add(grip);
                tabFocus[page + "grip"] = grip;
                return r;
            }

            // Screen sketch; the slider below follows the pick
            KitRow PlaceRow()
            {
                var picker = new PlacePicker { Selected = island.placeMode, Size = new Size((int)(212 * Ui), (int)(104 * Ui)) };
                var row = Row(Lang.T("Letak"), Lang.T(PlaceNames[island.placeMode]), picker);
                row.Height = (int)(128 * Ui);
                row.Glyph = '';
                picker.AccessibleName = Lang.T("Letak");
                picker.Changed += i =>
                {
                    if (building) return;
                    island.SetPlace(i);
                    row.Detail = Lang.T(PlaceNames[i]);
                    row.Invalidate();
                    RefillTabs("place", false, true);
                };
                tabFocus["place"] = picker;
                return row;
            }

            // Card row: grip | icon, name, note, switch
            KitRow CardRow(HomeCard card)
            {
                int at = Array.IndexOf(island.homeCards, card);
                string name = Lang.T(HomeNames[(int)card]), key = "h" + (int)card;
                var sw = new KitSwitch { Checked = at >= 0, Size = new Size((int)(46 * Ui), (int)(26 * Ui)) };
                sw.CheckedChanged += delegate
                {
                    if (building) return;
                    var list = new List<HomeCard>(island.homeCards);
                    if (sw.Checked && !list.Contains(card)) list.Add(card);
                    else if (!sw.Checked) list.Remove(card);
                    island.SetHomeCards(list);
                    Preview(PageHome);
                    RefillTabs(key + "sw", true, true);
                };
                tabFocus[key + "sw"] = sw;
                var r = Row(name, Lang.T(HomeNotes[(int)card]), sw);
                r.Glyph = HomeGlyphs[(int)card];
                r.Lead = 38;
                if (at < 0) return r;
                r.Divider = true;
                var grip = new TabGrip { Size = new Size((int)(30 * Ui), (int)(30 * Ui)), AccessibleName = Lang.F("Urutan {0}", name), AccessibleDescription = Lang.T("Seret, atau tekan panah atas dan bawah") };
                grip.Location = new Point((int)(5 * Ui), (r.Height - grip.Height) / 2);
                grip.Dropped = to => MoveCardTo(card, to);
                grip.Nudge = step => MoveCardTo(card, at + step);
                r.Controls.Add(grip);
                tabFocus[key + "grip"] = grip;
                return r;
            }

            void MoveCardTo(HomeCard card, int to)
            {
                var list = new List<HomeCard>(island.homeCards);
                int i = list.IndexOf(card);
                if (i < 0 || to < 0 || to >= list.Count || to == i) return;
                list.RemoveAt(i);
                list.Insert(to, card);
                island.SetHomeCards(list);
                Preview(PageHome);
                RefillTabs("h" + (int)card + "grip");
            }

            void MoveTabTo(int page, int to)
            {
                var list = new List<int>(island.tabs);
                int i = list.IndexOf(page);
                if (i < 0 || to < 0 || to >= list.Count || to == i) return;
                list.RemoveAt(i);
                list.Insert(to, page);
                island.SetLayout("panel.tabs", island.TabIds(list));
                Preview();
                RefillTabs(page + "grip");
            }

            // Rebuild rows; scroll and focus stay, moved rows glide
            void RefillTabs(string focusKey) { RefillTabs(focusKey, true, false); }

            Timer refill;

            void RefillTabs(string focusKey, bool glide, bool afterKnob)
            {
                bool refocus = ContainsFocus;
                Action run = delegate
                {
                    if (IsDisposed) return;
                    var at = content.AutoScrollPosition;
                    var tops = new Dictionary<string, int>();
                    foreach (Control c in content.Controls)
                    {
                        var g = c as KitGroup;
                        if (g == null) continue;
                        foreach (Control r in g.Controls) { var kr = r as KitRow; if (kr != null) tops[kr.Title + "|" + kr.Detail] = g.Top + kr.Top; }
                    }
                    Fill(glide ? Instant : Soft);
                    if (glide) content.AutoScrollPosition = new Point(-at.X, -at.Y);
                    var moved = new List<KitRow>();
                    var was = new List<int>();
                    if (glide)
                        foreach (Control c in content.Controls)
                        {
                            var g = c as KitGroup;
                            if (g == null) continue;
                            foreach (Control r in g.Controls)
                            {
                                var kr = r as KitRow;
                                int old;
                                if (kr != null && tops.TryGetValue(kr.Title + "|" + kr.Detail, out old) && old - g.Top != kr.Top) { moved.Add(kr); was.Add(old - g.Top); }
                            }
                        }
                    KitSlide.Rows(moved, was);
                    Control f;
                    if (refocus && tabFocus.TryGetValue(focusKey, out f) && f.Visible) f.Focus();
                };
                if (refill != null) { refill.Stop(); refill.Dispose(); refill = null; }
                if (!afterKnob || Anim.Reduced) { BeginInvoke(run); return; }
                // The switch finishes its slide first
                refill = new Timer { Interval = 150 };
                refill.Tick += delegate { refill.Stop(); refill.Dispose(); refill = null; run(); };
                refill.Start();
            }

            // Six-dot handle: drag, or arrow keys
            class TabGrip : KitControl
            {
                public Action<int> Dropped, Nudge;
                KitRow row;
                List<KitRow> peers;
                int grabY, startTop, baseTop, slot, target;
                bool dragging;

                readonly List<KitRow> glideRows = new List<KitRow>();
                readonly List<int> glideTo = new List<int>();
                readonly Func<float, bool> glide;
                Action settled;

                public TabGrip() { Cursor = Cursors.SizeNS; glide = Settle; }

                // Peers ease toward their slot instead of jumping
                void Aim(KitRow r, int top)
                {
                    if (Anim.Reduced) { r.Top = top; return; }
                    int i = glideRows.IndexOf(r);
                    if (i < 0) { glideRows.Add(r); glideTo.Add(top); } else glideTo[i] = top;
                    KitMotion.Run(glide);
                }

                bool Settle(float dt)
                {
                    float k = 1 - (float)Math.Exp(-dt / (0.045f * Anim.Pace));
                    for (int i = glideRows.Count - 1; i >= 0; i--)
                    {
                        var r = glideRows[i];
                        int d = glideTo[i] - (r.IsDisposed ? glideTo[i] : r.Top);
                        if (d == 0) { glideRows.RemoveAt(i); glideTo.RemoveAt(i); continue; }
                        int mv = (int)Math.Round(d * k);
                        if (mv == 0) mv = Math.Sign(d);
                        r.Top += mv;
                        if (r.Parent != null) r.Parent.Invalidate();
                    }
                    if (glideRows.Count > 0) return true;
                    var done = settled;
                    settled = null;
                    if (done != null) done();
                    return false;
                }

                protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

                protected override void OnKeyDown(KeyEventArgs e)
                {
                    base.OnKeyDown(e);
                    if ((e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) || Nudge == null) return;
                    e.Handled = true;
                    Nudge(e.KeyCode == Keys.Up ? -1 : 1);
                }

                static bool Shown(KitRow r)
                {
                    foreach (Control c in r.Controls) if (c is TabGrip) return true;
                    return false;
                }

                // Group space: scrolling keeps the row under the pointer
                int GroupY(MouseEventArgs e) { return row.Parent.PointToClient(PointToScreen(e.Location)).Y; }

                protected override void OnMouseDown(MouseEventArgs e)
                {
                    base.OnMouseDown(e);
                    if (e.Button != MouseButtons.Left || Parent == null) return;
                    row = Parent as KitRow;
                    if (row == null || row.Parent == null) return;
                    peers = new List<KitRow>();
                    foreach (Control c in row.Parent.Controls)
                    {
                        var r = c as KitRow;
                        if (r != null && Shown(r)) peers.Add(r);
                    }
                    peers.Sort((a, b) => a.Top.CompareTo(b.Top));
                    slot = target = peers.IndexOf(row);
                    baseTop = peers[0].Top;
                    startTop = row.Top;
                    grabY = GroupY(e);
                    dragging = true;
                    Capture = true;
                    row.BringToFront();
                    Lift(true);
                }

                protected override void OnMouseMove(MouseEventArgs e)
                {
                    base.OnMouseMove(e);
                    if (!dragging) return;
                    int h = row.Height, max = baseTop + (peers.Count - 1) * h;
                    int top = Math.Max(baseTop, Math.Min(max, startTop + GroupY(e) - grabY));
                    row.Top = top;
                    target = Math.Max(0, Math.Min(peers.Count - 1, (top - baseTop + h / 2) / h));
                    // Others close ranks around the gap
                    int k = 0;
                    foreach (var p in peers)
                    {
                        if (p == row) continue;
                        if (k == target) k++;
                        Aim(p, baseTop + k * h);
                        k++;
                    }
                    row.Parent.Invalidate();
                }

                protected override void OnMouseUp(MouseEventArgs e)
                {
                    base.OnMouseUp(e);
                    Drop();
                }

                protected override void OnMouseCaptureChanged(EventArgs e)
                {
                    base.OnMouseCaptureChanged(e);
                    if (!Capture) Drop();
                }

                void Drop()
                {
                    if (!dragging) return;
                    dragging = false;
                    Capture = false;
                    Lift(false);
                    int to = target;
                    bool moved = to != slot && Dropped != null;
                    if (Anim.Reduced) { row.Top = baseTop + to * row.Height; if (moved) Dropped(to); return; }
                    // The row settles into its slot, then the page rebuilds
                    settled = moved ? new Action(delegate { Dropped(to); }) : null;
                    Aim(row, baseTop + to * row.Height);
                }

                // Held row takes the hover tint
                void Lift(bool on)
                {
                    row.BackColor = on ? KitInk.Hover : Color.Transparent;
                    row.Invalidate(true);
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    KitInk.Smooth(g);
                    g.Clear(KitInk.Under(this));
                    float s = Ui, cx = Width / 2f, cy = Height / 2f, d = 3f * s;
                    if (Hovered && !dragging) Fill(g, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height / 2f, KitInk.Line);
                    using (var b = new SolidBrush(dragging || Hovered || Focused ? KitInk.Text : KitInk.Sub))
                        for (int x = -1; x <= 1; x += 2)
                            for (int y = -1; y <= 1; y++)
                                g.FillEllipse(b, cx + x * 3f * s - d / 2, cy + y * 5f * s - d / 2, d, d);
                    Ring(g, new RectangleF(1, 1, Width - 2, Height - 2), Height / 2f);
                }
            }

            static string StartupDetail()
            {
                try
                {
                    if (AutoStart.BlockedByWindows()) return Lang.T("Ditahan Startup Windows; nyalakan lagi untuk mengaktifkan");
                }
                catch (Exception) { }
                return Lang.T("Buka Tyg otomatis saat masuk ke Windows");
            }

            Control StartupSwitch(Action onToggle)
            {
                var s = new KitSwitch { Size = new Size((int)(46 * Ui), (int)(26 * Ui)) };
                try { s.Checked = AutoStart.Enabled; } catch (Exception) { }
                s.CheckedChanged += delegate
                {
                    if (building) return;
                    try { AutoStart.Enabled = s.Checked; } catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
                    if (onToggle != null) onToggle();
                };
                return s;
            }

            Control AgentButton(bool present, bool on, Action act)
            {
                var b = Button(on ? Lang.T("Lepas") : Lang.T("Hubungkan"), !on && present, act);
                b.Enabled = present;
                return b;
            }

            protected override void Dispose(bool disposing) { if (disposing) preview.Dispose(); base.Dispose(disposing); }
        }

        // Settings sidebar: icon, name; arrows move
        class SideList : KitControl
        {
            public List<string[]> Items = new List<string[]>();
            // One heading per group, above its first row
            public string[] Headers = new string[0];
            string selected = "";
            public string Selected { get { return selected; } set { if (selected == value) return; selected = value; Invalidate(); } }
            public event Action<string> Picked;
            int hover = -1;

            // The pill glides between rows; the hover pill follows the pointer
            readonly Spring pillY = new Spring(0, 1, 1, 0.01f), hoverY = new Spring(0, 1, 1, 0.01f);
            readonly Glide hoverA = new Glide(0.07f);
            readonly Func<float, bool> step;
            bool pillSet;
            float goal;

            public SideList() { step = Step; }

            void Go()
            {
                if (Anim.Reduced) { pillY.Snap(pillY.Target); hoverY.Snap(hoverY.Target); hoverA.Snap(hoverA.Target); scroll = goal; Invalidate(); }
                else KitMotion.Run(step);
            }

            bool Step(float dt)
            {
                if (IsDisposed) return false;
                pillY.Step(dt);
                hoverY.Step(dt);
                bool a = hoverA.Step(dt);
                scroll += (goal - scroll) * (1 - (float)Math.Exp(-dt / (0.07f * Anim.Pace)));
                bool b = Math.Abs(goal - scroll) > 0.5f;
                if (!b) scroll = goal;
                Invalidate();
                return a || b || !pillY.Settled || !hoverY.Settled;
            }

            float RowH { get { return 30 * Ui; } }

            static int GroupOf(string[] item) { return item.Length > 3 ? int.Parse(item[3]) : 0; }

            // Groups sit apart under their heading
            RectangleF Cell(int i)
            {
                float s = Ui;
                int group = GroupOf(Items[i]);
                return new RectangleF(10 * s, 6 * s + i * RowH + (group * GroupGap + HeadsThrough(group) * HeaderDip) * s - scroll, Width - 20 * s, RowH - 2 * s);
            }

            const float GroupGap = 6, HeaderDip = 24;

            string HeaderOf(int group) { return group < Headers.Length ? Headers[group] ?? "" : ""; }

            // Headings above this group, its own included
            int HeadsThrough(int group)
            {
                int n = 0;
                for (int g = 0; g <= group; g++) if (HeaderOf(g).Length > 0) n++;
                return n;
            }

            // Short screens: the list scrolls
            float scroll;

            float MaxScroll()
            {
                if (Items.Count == 0) return 0;
                return Math.Max(0, Cell(Items.Count - 1).Bottom + scroll + 14 * Ui - Height);
            }

            void ScrollTo(float v)
            {
                v = Math.Max(0, Math.Min(MaxScroll(), v));
                if (v == goal && v == scroll) return;
                goal = v;
                if (Anim.Reduced || !IsHandleCreated) { scroll = v; Invalidate(); }
                else Go();
            }

            // Arrow keys keep the pick in view
            void Reveal(int i)
            {
                if (i < 0 || i >= Items.Count) return;
                var c = Cell(i);
                float top = c.Top + scroll - goal, bottom = c.Bottom + scroll - goal;
                if (top < 0) ScrollTo(goal + top - 6 * Ui);
                else if (bottom > Height) ScrollTo(goal + bottom - Height + 6 * Ui);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                ScrollTo(goal - e.Delta / 120f * RowH * 1.5f);
            }

            protected override void OnResize(EventArgs e) { base.OnResize(e); ScrollTo(goal); RevealSelected(); }

            public void RevealSelected() { Reveal(IndexOf(Selected)); }

            int IndexOf(string id) { for (int i = 0; i < Items.Count; i++) if (Items[i][0] == id) return i; return -1; }

            void Pick(int i)
            {
                if (i < 0 || i >= Items.Count) return;
                Selected = Items[i][0];
                Reveal(i);
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.Selection, i);
                var h = Picked;
                if (h != null) h(Selected);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = -1;
                for (int i = 0; i < Items.Count; i++) if (Cell(i).Contains(e.Location)) h = i;
                if (h != hover) { hover = h; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                for (int i = 0; i < Items.Count; i++) if (Cell(i).Contains(e.Location)) { Pick(i); return; }
            }

            protected override bool IsInputKey(Keys key) { return key == Keys.Up || key == Keys.Down || base.IsInputKey(key); }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                int at = IndexOf(Selected);
                if (e.KeyCode == Keys.Up) Pick(Math.Max(0, at - 1));
                else if (e.KeyCode == Keys.Down) Pick(Math.Min(Items.Count - 1, at + 1));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                KitInk.Smooth(g);
                g.Clear(KitInk.Side);
                float s = Ui;
                int at = IndexOf(Selected);
                if (at >= 0)
                {
                    float want = Cell(at).Y + scroll;
                    if (!pillSet || Anim.Reduced) { pillY.Snap(want); pillSet = true; }
                    else if (pillY.Target != want) { Springs.Tune(pillY, 0.3f, 0.9f); pillY.Target = want; Go(); }
                }
                bool wantHover = hover >= 0 && hover != at;
                if (wantHover)
                {
                    float hy = Cell(hover).Y + scroll;
                    if (hoverA.Value < 0.03f || Anim.Reduced) hoverY.Snap(hy);
                    else if (hoverY.Target != hy) { Springs.Tune(hoverY, 0.2f, 1f); hoverY.Target = hy; Go(); }
                }
                float ha = wantHover ? 1 : 0;
                if (hoverA.Target != ha) { hoverA.Target = ha; Go(); }
                if (hoverA.Value > 0.01f) Fill(g, new RectangleF(10 * s, hoverY.Value - scroll, Width - 20 * s, RowH - 2 * s), 9 * s, Ink.A(Ink.Mix(KitInk.Side, KitInk.Hover, 0.5f), hoverA.Value));
                // Selection in the accent, like System Settings
                if (at >= 0) Fill(g, new RectangleF(10 * s, pillY.Value - scroll, Width - 20 * s, RowH - 2 * s), 8 * s, KitInk.Accent);
                using (var f = new Font(Ink.MenuFamily, 13.5f * s, GraphicsUnit.Pixel))
                using (var head = new Font(Ink.MenuFamily, 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var icons = new Font(Ink.IconFamily, 12f * s, GraphicsUnit.Pixel))
                    for (int i = 0; i < Items.Count; i++)
                    {
                        var c = Cell(i);
                        if (c.Bottom < 0 || c.Top > Height) continue;
                        int group = GroupOf(Items[i]);
                        // First row of a group: its heading above
                        if ((i == 0 || GroupOf(Items[i - 1]) != group) && HeaderOf(group).Length > 0)
                            KitInk.Draw(g, HeaderOf(group), head, KitInk.Sub, new RectangleF(c.X + 10 * s, c.Y - HeaderDip * s + 4 * s, c.Width - 10 * s, HeaderDip * s - 6 * s), ContentAlignment.MiddleLeft);
                        // Text turns to the accent's ink as the pill passes under it
                        float near = at >= 0 ? Ease.Clamp01(1 - Math.Abs(pillY.Value - (c.Y + scroll)) / RowH) : 0;
                        var ink = Ink.Mix(KitInk.Text, KitInk.OnAccent, near);
                        // Coloured tile, white mark
                        var tint = Items[i].Length > 4 ? PrefsWindow.PageTint(Items[i][4]) : Color.Empty;
                        var tile = new RectangleF(c.X + 8 * s, c.Y + (c.Height - 20 * s) / 2, 20 * s, 20 * s);
                        if (tint != Color.Empty)
                        {
                            Fill(g, tile, 5 * s, tint);
                            KitInk.Draw(g, Items[i][2], icons, Color.White, tile, ContentAlignment.MiddleCenter);
                        }
                        else KitInk.Draw(g, Items[i][2], icons, ink, tile, ContentAlignment.MiddleCenter);
                        KitInk.Draw(g, Items[i][1], f, ink, new RectangleF(c.X + 36 * s, c.Y, c.Width - 42 * s, c.Height), ContentAlignment.MiddleLeft);
                    }
                if (at >= 0) Ring(g, Cell(at), 9 * s);
            }

            protected override AccessibleObject CreateAccessibilityInstance() { return new Access(this); }

            class Access : ControlAccessibleObject
            {
                readonly SideList owner;
                public Access(SideList owner) : base(owner) { this.owner = owner; }
                public override AccessibleRole Role { get { return AccessibleRole.PageTabList; } }
                public override int GetChildCount() { return owner.Items.Count; }
                public override AccessibleObject GetChild(int i) { return new Item(owner, i); }
            }

            class Item : AccessibleObject
            {
                readonly SideList owner;
                readonly int index;
                public Item(SideList owner, int index) { this.owner = owner; this.index = index; }
                public override string Name { get { return owner.Items[index][1]; } }
                // Readers hear the group's heading too
                public override string Description { get { return owner.HeaderOf(GroupOf(owner.Items[index])); } }
                public override AccessibleRole Role { get { return AccessibleRole.PageTab; } }
                public override AccessibleObject Parent { get { return owner.AccessibilityObject; } }
                public override AccessibleStates State { get { return AccessibleStates.Selectable | (owner.Items[index][0] == owner.Selected ? AccessibleStates.Selected : 0); } }
                public override Rectangle Bounds { get { return owner.RectangleToScreen(Rectangle.Round(owner.Cell(index))); } }
                public override void DoDefaultAction() { owner.Pick(index); }
            }
        }
    }
}
