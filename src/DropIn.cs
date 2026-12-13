using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;

namespace Tyg
{
    // Drops that are not plain files: browser images arrive as virtual files
    // (FileGroupDescriptorW + FileContents) or a bare bitmap; saved to %APPDATA%\Tyg\drops
    static class DropIn
    {
        const string Descriptor = "FileGroupDescriptorW", Contents = "FileContents";
        const long MaxBytes = 200L * 1024 * 1024;
        static string Folder { get { return Path.Combine(Settings.Dir, "drops"); } }

        public static bool Has(System.Windows.Forms.IDataObject d)
        {
            if (d == null) return false;
            try
            {
                return d.GetDataPresent(DataFormats.FileDrop)
                    || (d.GetDataPresent(Descriptor) && d.GetDataPresent(Contents))
                    || d.GetDataPresent(DataFormats.Bitmap);
            }
            catch (Exception) { return false; }
        }

        public static string[] Files(System.Windows.Forms.IDataObject d)
        {
            try
            {
                var real = d.GetData(DataFormats.FileDrop) as string[];
                if (real != null && real.Length > 0) return real;
            }
            catch (Exception ex) { Log.Write("drop files: " + ex.Message); }
            var list = new List<string>();
            try { if (d.GetDataPresent(Descriptor)) list.AddRange(Virtual(d)); }
            catch (Exception ex) { Log.Write("drop virtual: " + ex.Message); }
            if (list.Count == 0)
            {
                try
                {
                    var bmp = d.GetData(DataFormats.Bitmap) as Image;
                    if (bmp != null)
                    {
                        string path = Unique("gambar.png");
                        bmp.Save(path, ImageFormat.Png);
                        list.Add(path);
                    }
                }
                catch (Exception ex) { Log.Write("drop bitmap: " + ex.Message); }
            }
            Tidy();
            return list.ToArray();
        }

        // FILEGROUPDESCRIPTORW: uint count, then FILEDESCRIPTORW (592 bytes) each; name at 72, 260 wchars
        static IEnumerable<string> Virtual(System.Windows.Forms.IDataObject d)
        {
            var names = new List<string>();
            var ms = d.GetData(Descriptor) as MemoryStream;
            if (ms == null) yield break;
            var raw = ms.ToArray();
            if (raw.Length < 4) yield break;
            int count = BitConverter.ToInt32(raw, 0);
            for (int i = 0; i < count && 4 + (i + 1) * 592 <= raw.Length; i++)
            {
                string name = Encoding.Unicode.GetString(raw, 4 + i * 592 + 72, 520);
                int nul = name.IndexOf('\0');
                names.Add(nul >= 0 ? name.Substring(0, nul) : name);
            }
            var com = d as System.Runtime.InteropServices.ComTypes.IDataObject;
            if (com == null) yield break;
            short cf = (short)DataFormats.GetFormat(Contents).Id;
            for (int i = 0; i < names.Count; i++)
            {
                string path = null;
                try { path = Pull(com, cf, i, names[i]); }
                catch (Exception ex) { Log.Write("drop contents: " + ex.Message); }
                if (path != null) yield return path;
            }
        }

        static string Pull(System.Runtime.InteropServices.ComTypes.IDataObject com, short cf, int index, string name)
        {
            var fmt = new FORMATETC { cfFormat = cf, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL };
            STGMEDIUM med;
            com.GetData(ref fmt, out med);
            try
            {
                string path = Unique(name);
                bool ok = false;
                try
                {
                using (var file = File.Create(path))
                {
                    long total = 0;
                    if (med.tymed == TYMED.TYMED_ISTREAM)
                    {
                        var stream = (IStream)Marshal.GetObjectForIUnknown(med.unionmember);
                        var buf = new byte[81920];
                        IntPtr readPtr = Marshal.AllocHGlobal(4);
                        try
                        {
                            while (true)
                            {
                                stream.Read(buf, buf.Length, readPtr);
                                int n = Marshal.ReadInt32(readPtr);
                                if (n <= 0) break;
                                total += n;
                                if (total > MaxBytes) throw new IOException("too large");
                                file.Write(buf, 0, n);
                            }
                        }
                        finally { Marshal.FreeHGlobal(readPtr); Marshal.ReleaseComObject(stream); }
                    }
                    else if (med.tymed == TYMED.TYMED_HGLOBAL)
                    {
                        IntPtr p = GlobalLock(med.unionmember);
                        try
                        {
                            long size = (long)GlobalSize(med.unionmember);
                            if (size > MaxBytes) throw new IOException("too large");
                            var bytes = new byte[size];
                            Marshal.Copy(p, bytes, 0, (int)size);
                            file.Write(bytes, 0, bytes.Length);
                        }
                        finally { GlobalUnlock(med.unionmember); }
                    }
                    else return null;
                }
                ok = true;
                MarkFromInternet(path);
                return path;
                }
                finally { if (!ok) try { File.Delete(path); } catch (Exception) { } }
            }
            finally { ReleaseStgMedium(ref med); }
        }

        // Safe name inside the drops folder, never overwrite
        static string Unique(string name)
        {
            Directory.CreateDirectory(Folder);
            name = Path.GetFileName(name ?? "");
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (string.IsNullOrWhiteSpace(name)) name = "berkas";
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            string path = Path.Combine(Folder, name);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(Folder, stem + " (" + n + ")" + ext);
            return path;
        }

        // Drops older than a week go
        static void Tidy()
        {
            try
            {
                if (!Directory.Exists(Folder)) return;
                foreach (var f in Directory.GetFiles(Folder))
                    if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)) File.Delete(f);
            }
            catch (Exception) { }
        }

        // Mark of the web, so SmartScreen and Office's macro block still check what came from a browser or mail
        internal static void MarkFromInternet(string path)
        {
            try
            {
                using (var h = CreateFile(path + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return;
                    using (var fs = new FileStream(h, FileAccess.Write))
                    {
                        var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
                        fs.Write(b, 0, b.Length);
                    }
                }
            }
            catch (Exception ex) { Log.Write("mark of the web: " + ex.Message); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM m);
    }
}
