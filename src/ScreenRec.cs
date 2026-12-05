using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tyg
{
    // H.264 + AAC into an MP4 through Windows' own Media Foundation sink writer:
    // the GPU encoder when there is one, Microsoft's software encoder otherwise
    sealed class Mp4Writer : IDisposable
    {
        public const int AudioRate = 48000, AudioChannels = 2;

        IMFSinkWriter writer;
        uint videoStream, audioStream = uint.MaxValue;
        readonly int width, height;
        readonly object gate = new object();
        bool started;

        public bool HasAudio { get { return audioStream != uint.MaxValue; } }

        public Mp4Writer(string path, int width, int height, int fps, int bitrate, bool audio)
        {
            this.width = width;
            this.height = height;
            Check(MFStartup(MfVersion, 0), "MFStartup");
            IMFAttributes attrs;
            Check(MFCreateAttributes(out attrs, 2), "attributes");
            attrs.SetUINT32(ReadWriteHardware, 1);
            attrs.SetGUID(TranscodeContainer, ContainerMp4);
            Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out writer), "sink writer");
            Marshal.ReleaseComObject(attrs);

            // Out: H.264 High
            var outV = MediaType(VideoMajor, VideoH264);
            outV.SetUINT32(AvgBitrate, (uint)bitrate);
            outV.SetUINT32(InterlaceMode, 2);
            outV.SetUINT64(FrameSize, Pack(width, height));
            outV.SetUINT64(FrameRate, Pack(fps, 1));
            outV.SetUINT64(PixelAspect, Pack(1, 1));
            outV.SetUINT32(Mpeg2Profile, 100);
            Check(writer.AddStream(outV, out videoStream), "video stream");
            // In: top-down BGRA from the screen
            var inV = MediaType(VideoMajor, VideoRgb32);
            inV.SetUINT32(InterlaceMode, 2);
            inV.SetUINT64(FrameSize, Pack(width, height));
            inV.SetUINT64(FrameRate, Pack(fps, 1));
            inV.SetUINT64(PixelAspect, Pack(1, 1));
            inV.SetUINT32(DefaultStride, (uint)(width * 4));
            Check(writer.SetInputMediaType(videoStream, inV, null), "video input");
            Marshal.ReleaseComObject(outV);
            Marshal.ReleaseComObject(inV);

            if (audio)
            {
                // Out: AAC 192 kbps; in: 16-bit PCM, same rate
                var outA = MediaType(AudioMajor, AudioAac);
                outA.SetUINT32(AudioBits, 16);
                outA.SetUINT32(AudioRateKey, AudioRate);
                outA.SetUINT32(AudioChannelsKey, AudioChannels);
                outA.SetUINT32(AudioAvgBytes, 24000);
                var inA = MediaType(AudioMajor, AudioPcm);
                inA.SetUINT32(AudioBits, 16);
                inA.SetUINT32(AudioRateKey, AudioRate);
                inA.SetUINT32(AudioChannelsKey, AudioChannels);
                inA.SetUINT32(AudioBlockAlign, AudioChannels * 2);
                inA.SetUINT32(AudioAvgBytes, AudioRate * AudioChannels * 2);
                uint s;
                // No AAC encoder (N editions): video only
                if (writer.AddStream(outA, out s) >= 0 && writer.SetInputMediaType(s, inA, null) >= 0) audioStream = s;
                else Log.Write("rekam layar: tanpa suara, encoder AAC tidak ada");
                Marshal.ReleaseComObject(outA);
                Marshal.ReleaseComObject(inA);
            }
            Check(writer.BeginWriting(), "begin");
            started = true;
        }

        // One frame of top-down BGRA rows, stride bytes apart; times in 100 ns
        public void WriteVideo(IntPtr bits, int stride, long time, long duration)
        {
            int row = width * 4, size = row * height;
            IMFMediaBuffer buffer;
            Check(MFCreateMemoryBuffer(size, out buffer), "video buffer");
            try
            {
                IntPtr dst; int max, cur;
                Check(buffer.Lock(out dst, out max, out cur), "lock");
                try
                {
                    if (stride == row) CopyMemory(dst, bits, (UIntPtr)size);
                    else for (int y = 0; y < height; y++) CopyMemory(dst + y * row, bits + y * stride, (UIntPtr)row);
                }
                finally { buffer.Unlock(); }
                buffer.SetCurrentLength(size);
                Write(videoStream, buffer, time, duration);
            }
            finally { Marshal.ReleaseComObject(buffer); }
        }

        // Interleaved 16-bit stereo at AudioRate
        public void WriteAudio(byte[] pcm, int count, long time)
        {
            if (!HasAudio || count <= 0) return;
            IMFMediaBuffer buffer;
            Check(MFCreateMemoryBuffer(count, out buffer), "audio buffer");
            try
            {
                IntPtr dst; int max, cur;
                Check(buffer.Lock(out dst, out max, out cur), "lock");
                try { Marshal.Copy(pcm, 0, dst, count); }
                finally { buffer.Unlock(); }
                buffer.SetCurrentLength(count);
                long duration = count / (AudioChannels * 2) * 10000000L / AudioRate;
                Write(audioStream, buffer, time, duration);
            }
            finally { Marshal.ReleaseComObject(buffer); }
        }

        void Write(uint stream, IMFMediaBuffer buffer, long time, long duration)
        {
            IMFSample sample;
            Check(MFCreateSample(out sample), "sample");
            try
            {
                sample.AddBuffer(buffer);
                sample.SetSampleTime(time);
                sample.SetSampleDuration(duration);
                lock (gate) Check(writer.WriteSample(stream, sample), "write");
            }
            finally { Marshal.ReleaseComObject(sample); }
        }

        // Writes the index: the file plays only after this
        public void Finish()
        {
            lock (gate)
            {
                if (writer == null) return;
                try { if (started) Check(writer.Finalize_(), "finalize"); }
                finally
                {
                    Marshal.ReleaseComObject(writer);
                    writer = null;
                    MFShutdown();
                }
            }
        }

        public void Dispose()
        {
            try { Finish(); }
            catch (Exception ex) { Log.Write("rekam layar tutup: " + ex.Message); }
        }

        static IMFMediaType MediaType(Guid major, Guid sub)
        {
            IMFMediaType t;
            Check(MFCreateMediaType(out t), "media type");
            t.SetGUID(MajorType, major);
            t.SetGUID(SubType, sub);
            return t;
        }

        static ulong Pack(int hi, int lo) { return ((ulong)(uint)hi << 32) | (uint)lo; }

        static void Check(int hr, string what)
        {
            if (hr < 0) throw new IOException("Media Foundation " + what + " 0x" + hr.ToString("X8"));
        }

        const uint MfVersion = 0x00020070;
        static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static readonly Guid SubType = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static readonly Guid AvgBitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        static readonly Guid InterlaceMode = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        static readonly Guid DefaultStride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        static readonly Guid Mpeg2Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        static readonly Guid AudioChannelsKey = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        static readonly Guid AudioRateKey = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static readonly Guid AudioBits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        static readonly Guid AudioAvgBytes = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        static readonly Guid AudioBlockAlign = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        static readonly Guid VideoMajor = new Guid("73646976-0000-0010-8000-00AA00389B71");
        static readonly Guid AudioMajor = new Guid("73647561-0000-0010-8000-00AA00389B71");
        static readonly Guid VideoH264 = new Guid("34363248-0000-0010-8000-00AA00389B71");
        static readonly Guid VideoRgb32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        static readonly Guid AudioAac = new Guid("00001610-0000-0010-8000-00AA00389B71");
        static readonly Guid AudioPcm = new Guid("00000001-0000-0010-8000-00AA00389B71");
        static readonly Guid ReadWriteHardware = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        static readonly Guid TranscodeContainer = new Guid("150ff23f-4abc-478b-ac4f-e1916fba1cca");
        static readonly Guid ContainerMp4 = new Guid("dc6cd05d-b9d0-40ef-bd35-fa622c1ab28a");

        [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IMFAttributes attrs, uint size);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int max, out IMFMediaBuffer buffer);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IMFAttributes attrs, out IMFSinkWriter writer);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr count);

        // Vtable order matters; unused slots are placeholders
        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFAttributes
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            [PreserveSig] int SetUINT32([In] ref Guid key, uint value);
            [PreserveSig] int SetUINT64([In] ref Guid key, ulong value);
            void SetDouble();
            [PreserveSig] int SetGUID([In] ref Guid key, [In] ref Guid value);
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            [PreserveSig] int SetUINT32([In] ref Guid key, uint value);
            [PreserveSig] int SetUINT64([In] ref Guid key, ulong value);
            void SetDouble();
            [PreserveSig] int SetGUID([In] ref Guid key, [In] ref Guid value);
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
            void GetMajorType(); void IsCompressedFormat(); void IsEqual(); void GetRepresentation(); void FreeRepresentation();
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUINT32(); void SetUINT64(); void SetDouble(); void SetGUID();
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
            void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime();
            [PreserveSig] int SetSampleTime(long time);
            void GetSampleDuration();
            [PreserveSig] int SetSampleDuration(long duration);
            void GetBufferCount(); void GetBufferByIndex(); void ConvertToContiguousBuffer();
            [PreserveSig] int AddBuffer(IMFMediaBuffer buffer);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr buffer, out int max, out int current);
            [PreserveSig] int Unlock();
            void GetCurrentLength();
            [PreserveSig] int SetCurrentLength(int length);
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSinkWriter
        {
            [PreserveSig] int AddStream(IMFMediaType type, out uint stream);
            [PreserveSig] int SetInputMediaType(uint stream, IMFMediaType type, IMFAttributes encoding);
            [PreserveSig] int BeginWriting();
            [PreserveSig] int WriteSample(uint stream, IMFSample sample);
            void SendStreamTick(); void PlaceMarker(); void NotifyEndOfSegment(); void Flush();
            [PreserveSig] int Finalize_();
        }
    }

    // Whole screen to MP4: GDI frames at a steady rate, system sound and or the mic mixed in
    sealed class ScreenRecorder : IDisposable
    {
        public readonly string Path;
        public readonly Rectangle Area;
        public readonly int Fps;
        readonly bool withSystem, withMic, withCursor;
        Mp4Writer mp4;
        Thread video, audio;
        volatile bool stop;
        readonly Stopwatch clock = new Stopwatch();
        Recorder sysRec, micRec;
        readonly AudioQueue sysQ = new AudioQueue(), micQ = new AudioQueue();
        public string Error { get; private set; }
        public int Frames { get; private set; }
        public int Dropped { get; private set; }

        public ScreenRecorder(string path, Rectangle area, int fps, bool system, bool mic, bool cursor)
        {
            Path = path;
            // H.264 wants even sizes
            Area = new Rectangle(area.X, area.Y, area.Width & ~1, area.Height & ~1);
            Fps = fps <= 0 ? 30 : fps;
            withSystem = system;
            withMic = mic;
            withCursor = cursor;
        }

        public TimeSpan Elapsed { get { return clock.Elapsed; } }
        public bool Running { get { return video != null && !stop; } }

        // Room for detail without huge files: about 0.12 bits a pixel a frame
        public static int BitrateFor(int w, int h, int fps)
        {
            long b = (long)(w * (long)h * fps * 0.12);
            return (int)Math.Max(2000000, Math.Min(16000000, b));
        }

        // Rekaman layar 2026-12-05 18.30.49.mp4
        public static string FileName(DateTime t) { return "Rekaman layar " + t.ToString("yyyy-MM-dd HH.mm.ss") + ".mp4"; }

        public void Start() { Prepare(); Begin(); }

        // Opens the file and encoder; blocks about a second, throws if it cannot.
        // Nothing is captured until Begin
        public void Prepare()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            // Media Foundation objects stay on this MTA thread and the audio one:
            // a UI (STA) thread cannot reach them
            video = new Thread(Prof.Wrap(VideoLoop)) { IsBackground = true, Name = "rekam-layar", Priority = ThreadPriority.AboveNormal };
            video.SetApartmentState(ApartmentState.MTA);
            video.Start();
            ready.WaitOne(15000);
            if (mp4 == null)
            {
                stop = true;
                go.Set();
                throw new IOException(Error ?? "encoder tidak siap");
            }
        }

        // Opens the sound devices, then the clock and frames start
        public void Begin()
        {
            if (mp4 == null || stop) return;
            if (mp4.HasAudio)
            {
                if (withSystem) sysRec = OpenRecorder(true, sysQ);
                if (withMic) micRec = OpenRecorder(false, micQ);
            }
            // Both recorders count from their open: start the clock right after
            clock.Start();
            if (sysRec != null || micRec != null)
            {
                audio = new Thread(Prof.Wrap(AudioLoop)) { IsBackground = true, Name = "rekam-layar-suara" };
                audio.SetApartmentState(ApartmentState.MTA);
                audio.Start();
            }
            go.Set();
        }

        public bool HasSystem { get { return sysRec != null; } }
        public bool HasMic { get { return micRec != null; } }

        static Recorder OpenRecorder(bool loopback, Stream into)
        {
            var r = new Recorder(loopback, into, false, Mp4Writer.AudioRate, Mp4Writer.AudioChannels);
            if (r.Start()) return r;
            r.Dispose();
            Log.Write("rekam layar: " + (loopback ? "suara sistem" : "mikrofon") + " tidak bisa dibuka");
            return null;
        }

        readonly ManualResetEvent ready = new ManualResetEvent(false), go = new ManualResetEvent(false);
        volatile bool drain;

        // Stops, then writes the file's index; false if nothing usable came out
        public bool Stop()
        {
            stop = true;
            // Still waiting for Begin: let the worker out
            go.Set();
            // Recorders flush everything they heard before the mixer drains
            if (sysRec != null) sysRec.Stop();
            if (micRec != null) micRec.Stop();
            drain = true;
            if (video != null && video != Thread.CurrentThread) video.Join(15000);
            clock.Stop();
            return Error == null && Frames > 0;
        }

        public void Dispose()
        {
            if (!stop) Stop();
            if (sysRec != null) { sysRec.Dispose(); sysRec = null; }
            if (micRec != null) { micRec.Dispose(); micRec = null; }
            ready.Close();
            go.Close();
        }

        void VideoLoop()
        {
            try { mp4 = new Mp4Writer(Path, Area.Width, Area.Height, Fps, BitrateFor(Area.Width, Area.Height, Fps), withSystem || withMic); }
            catch (Exception ex) { Error = ex.Message; Log.Write("rekam layar mulai: " + ex.Message); }
            finally { ready.Set(); }
            if (mp4 == null) return;
            go.WaitOne();
            if (stop) { CloseWriter(); return; }
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bits;
            var bi = new BITMAPINFO { Size = 40, Width = Area.Width, Height = -Area.Height, Planes = 1, BitCount = 32 };
            IntPtr dib = CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
            IntPtr old = SelectObject(mem, dib);
            long frameTicks = 10000000L / Fps;
            try
            {
                for (int n = 0; !stop; n++)
                {
                    // Frame n is due at n / fps; a late frame gives up its slot instead of piling up
                    long due = n * frameTicks, now = clock.Elapsed.Ticks;
                    while (now < due && !stop)
                    {
                        Thread.Sleep((int)Math.Max(1, (due - now) / 10000));
                        now = clock.Elapsed.Ticks;
                    }
                    if (stop) break;
                    if (now - due > frameTicks) { Dropped++; continue; }
                    // CAPTUREBLT: layered windows too; Tyg's own stay out (excluded from capture)
                    BitBlt(mem, 0, 0, Area.Width, Area.Height, screen, Area.X, Area.Y, 0x00CC0020 | 0x40000000);
                    if (withCursor) DrawCursor(mem);
                    GdiFlush();
                    mp4.WriteVideo(bits, Area.Width * 4, due, frameTicks);
                    Frames++;
                }
            }
            catch (Exception ex) { Error = ex.Message; Log.Write("rekam layar video: " + ex.Message); stop = true; }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(dib);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
            // The audio thread writes until drained; the index goes in last
            if (audio != null) audio.Join(10000);
            CloseWriter();
        }

        void CloseWriter()
        {
            try { mp4.Finish(); }
            catch (Exception ex)
            {
                // Cancelled before a frame: no samples is expected
                if (Frames > 0 && Error == null) Error = ex.Message;
                if (Frames > 0) Log.Write("rekam layar: " + ex.Message);
            }
        }

        // The app window in front on this screen, as drawn (no invisible resize border);
        // empty when there is none
        public static Rectangle FrontWindow(int ownPid)
        {
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2))
            {
                if (!IsWindowVisible(h) || IsIconic(h)) continue;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid) continue;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                // Tool windows and owned pop-ups are not what people mean
                if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) continue;
                if (GetWindow(h, 4) != IntPtr.Zero) continue;
                if (GetWindowTextLength(h) == 0) continue;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) continue;
                var cls = new System.Text.StringBuilder(64);
                GetClassName(h, cls, 64);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") continue;
                RECT r;
                if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) continue;
                var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                // Maximized windows hang a few pixels off the screen
                rect.Intersect(System.Windows.Forms.Screen.FromHandle(h).Bounds);
                if (rect.Width >= 64 && rect.Height >= 64) return rect;
            }
            return Rectangle.Empty;
        }

        void DrawCursor(IntPtr dc)
        {
            var ci = new CURSORINFO { Size = Marshal.SizeOf(typeof(CURSORINFO)) };
            if (!GetCursorInfo(ref ci) || (ci.Flags & 1) == 0 || ci.Cursor == IntPtr.Zero) return;
            ICONINFO ii;
            int hx = 0, hy = 0;
            if (GetIconInfo(ci.Cursor, out ii))
            {
                hx = ii.HotX; hy = ii.HotY;
                if (ii.Mask != IntPtr.Zero) DeleteObject(ii.Mask);
                if (ii.Color != IntPtr.Zero) DeleteObject(ii.Color);
            }
            DrawIconEx(dc, ci.X - hx - Area.X, ci.Y - hy - Area.Y, ci.Cursor, 0, 0, 0, IntPtr.Zero, 3);
        }

        // Both sources pad silence to wall time, so equal byte counts are the same moment
        void AudioLoop()
        {
            var a = new byte[0];
            var b = new byte[0];
            long samples = 0;
            const int frameBytes = Mp4Writer.AudioChannels * 2;
            try
            {
                while (true)
                {
                    bool ending = drain;
                    int have = int.MaxValue;
                    if (sysRec != null) have = Math.Min(have, sysQ.Count);
                    if (micRec != null) have = Math.Min(have, micQ.Count);
                    have -= have % frameBytes;
                    if (have > 0)
                    {
                        if (a.Length < have) { a = new byte[have]; b = new byte[have]; }
                        if (sysRec != null && micRec != null)
                        {
                            sysQ.Take(a, have);
                            micQ.Take(b, have);
                            Mix(a, b, have);
                        }
                        else (sysRec != null ? sysQ : micQ).Take(a, have);
                        mp4.WriteAudio(a, have, samples * 10000000L / Mp4Writer.AudioRate);
                        samples += have / frameBytes;
                    }
                    if (ending) break;
                    Thread.Sleep(20);
                }
            }
            catch (Exception ex) { Log.Write("rekam layar suara: " + ex.Message); }
        }

        // Sum, clipped
        public static void Mix(byte[] into, byte[] add, int count)
        {
            for (int i = 0; i + 1 < count; i += 2)
            {
                int v = (short)(into[i] | into[i + 1] << 8) + (short)(add[i] | add[i + 1] << 8);
                v = Math.Max(-32768, Math.Min(32767, v));
                into[i] = (byte)v;
                into[i + 1] = (byte)(v >> 8);
            }
        }

        // Bytes from a recorder, taken by the mixer
        sealed class AudioQueue : Stream
        {
            readonly Queue<byte[]> chunks = new Queue<byte[]>();
            int head, count;

            public int Count { get { lock (chunks) return count; } }

            public override void Write(byte[] buffer, int offset, int n)
            {
                if (n <= 0) return;
                var c = new byte[n];
                Buffer.BlockCopy(buffer, offset, c, 0, n);
                lock (chunks) { chunks.Enqueue(c); count += n; }
            }

            public void Take(byte[] into, int n)
            {
                lock (chunks)
                {
                    int at = 0;
                    while (at < n && chunks.Count > 0)
                    {
                        var c = chunks.Peek();
                        int k = Math.Min(n - at, c.Length - head);
                        Buffer.BlockCopy(c, head, into, at, k);
                        at += k;
                        head += k;
                        if (head == c.Length) { chunks.Dequeue(); head = 0; }
                    }
                    count -= at;
                }
            }

            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { return Count; } }
            public override long Position { get { return 0; } set { } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int n) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
        }

        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; public int Colors; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool Icon; public int HotX, HotY; public IntPtr Mask, Color; }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    }
}
