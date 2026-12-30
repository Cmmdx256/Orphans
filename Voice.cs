using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
namespace Orphans;

internal enum MicTrouble { None, Missing, Busy, Failed, Silent }

// The audio devices. One background thread records and plays, so a slow frame or a loading
// screen neither cuts the microphone nor starves the speaker. It never calls into Unity.
// Nothing is captured until the player opts in and presses Talk or the test button.
internal sealed class Voice : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack=2)]
    struct Format
    {
        public ushort Type, Channels;
        public uint Rate, Bytes;
        public ushort Align, Bits, Extra;
        public static Format Of(int rate, int channels, int bits, bool floating)
        {
            int align = channels * bits / 8;
            return new Format { Type = (ushort)(floating ? 3 : 1), Channels = (ushort)channels, Rate = (uint)rate,
                Bytes = (uint)(rate * align), Align = (ushort)align, Bits = (ushort)bits };
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr Data;
        public uint Size, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }
    const string Api = "winmm.dll";
    const uint Mapper = uint.MaxValue, Preferred = 0x2015;
    const int Done = 1, Allocated = 4;
    [DllImport(Api)] static extern int waveInOpen(out IntPtr h, uint id, ref Format fmt, IntPtr cb, IntPtr data, uint flags);
    [DllImport(Api)] static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveInAddBuffer(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveInStart(IntPtr h);
    [DllImport(Api)] static extern int waveInStop(IntPtr h);
    [DllImport(Api)] static extern int waveInReset(IntPtr h);
    [DllImport(Api)] static extern int waveInClose(IntPtr h);
    [DllImport(Api)] static extern int waveInMessage(IntPtr h, uint message, ref uint device, ref uint flags);
    [DllImport(Api)] static extern uint waveInGetNumDevs();
    [DllImport(Api)] static extern int waveInGetDevCapsW(UIntPtr id, [Out] byte[] caps, uint n);
    [DllImport(Api)] static extern int waveOutOpen(out IntPtr h, uint id, ref Format fmt, IntPtr cb, IntPtr data, uint flags);
    [DllImport(Api)] static extern int waveOutPrepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveOutWrite(IntPtr h, IntPtr p, int n);
    [DllImport(Api)] static extern int waveOutReset(IntPtr h);
    [DllImport(Api)] static extern int waveOutClose(IntPtr h);
    [DllImport(Api)] static extern int waveOutMessage(IntPtr h, uint message, ref uint device, ref uint flags);
    [DllImport(Api)] static extern int waveOutGetDevCapsW(UIntPtr id, [Out] byte[] caps, uint n);

    // One open device and its buffers. A buffer belongs to Windows from the moment it is
    // queued until it is marked done.
    sealed class Wave : IDisposable
    {
        static readonly int Size = Marshal.SizeOf<Header>(),
            FlagsAt = (int)Marshal.OffsetOf<Header>(nameof(Header.Flags)),
            RecordedAt = (int)Marshal.OffsetOf<Header>(nameof(Header.Recorded));
        readonly bool input;
        readonly IntPtr handle;
        readonly IntPtr[] headers;
        // When each buffer was handed to Windows; negative while it is ours.
        readonly double[] queued;
        readonly int bytes;
        int oldest;

        public static Wave Open(bool input, uint device, Format format, int bytes, int count, out int error)
        {
            IntPtr h;
            error = input ? waveInOpen(out h, device, ref format, IntPtr.Zero, IntPtr.Zero, 0)
                          : waveOutOpen(out h, device, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            if (error != 0) return null;
            var wave = new Wave(input, h, bytes, count);
            error = wave.Prepare();
            if (error == 0) return wave;
            wave.Dispose();
            return null;
        }

        Wave(bool input, IntPtr handle, int bytes, int count)
        {
            this.input = input;
            this.handle = handle;
            this.bytes = bytes;
            headers = new IntPtr[count];
            queued = new double[count];
        }

        int Prepare()
        {
            for (int i = 0; i < headers.Length; i++)
            {
                var p = Marshal.AllocHGlobal(Size + bytes);
                Marshal.StructureToPtr(new Header { Data = p + Size, Size = (uint)bytes }, p, false);
                int error = input ? waveInPrepareHeader(handle, p, Size) : waveOutPrepareHeader(handle, p, Size);
                if (error != 0) { Marshal.FreeHGlobal(p); return error; }
                headers[i] = p;
                queued[i] = -1;
                if (input && (error = waveInAddBuffer(handle, p, Size)) != 0) return error;
            }
            return 0;
        }

        public bool Start() => waveInStart(handle) == 0;
        public void Stop() => waveInStop(handle);
        bool Finished(int i) => (Marshal.ReadInt32(headers[i], FlagsAt) & Done) != 0;

        // The oldest finished recording, which goes straight back to Windows.
        public bool Read(byte[] data, out int length)
        {
            length = 0;
            if (!Finished(oldest)) return false;
            var p = headers[oldest];
            length = Math.Clamp(Marshal.ReadInt32(p, RecordedAt), 0, bytes);
            Marshal.Copy(p + Size, data, 0, length);
            waveInAddBuffer(handle, p, Size);
            oldest = (oldest + 1) % headers.Length;
            return true;
        }

        public bool Write(short[] samples, double now)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                if (queued[i] >= 0 && !Finished(i)) continue;
                Marshal.Copy(samples, 0, headers[i] + Size, bytes / 2);
                queued[i] = now;
                return waveOutWrite(handle, headers[i], Size) == 0;
            }
            return false;
        }
        public bool Room
        {
            get
            {
                for (int i = 0; i < headers.Length; i++) if (queued[i] < 0 || Finished(i)) return true;
                return false;
            }
        }
        // Sound that never finishes playing means the device is gone.
        public bool Stuck(double now)
        {
            for (int i = 0; i < headers.Length; i++) if (queued[i] >= 0 && !Finished(i) && now - queued[i] > 1) return true;
            return false;
        }

        public void Dispose()
        {
            if (input) waveInReset(handle); else waveOutReset(handle);
            foreach (var p in headers)
            {
                if (p == IntPtr.Zero) continue;
                // Memory Windows still holds is never freed.
                if ((input ? waveInUnprepareHeader(handle, p, Size) : waveOutUnprepareHeader(handle, p, Size)) == 0)
                    Marshal.FreeHGlobal(p);
            }
            if (input) waveInClose(handle); else waveOutClose(handle);
        }
    }

    // Tried in this order until the device accepts one.
    static readonly (int Rate, int Channels, int Bits, bool Float)[] Formats =
    {
        (48000, 1, 16, false), (48000, 2, 16, false), (44100, 1, 16, false), (44100, 2, 16, false), (16000, 1, 16, false),
        (8000, 1, 16, false), (48000, 2, 32, true), (48000, 2, 24, false), (96000, 2, 24, false), (11025, 1, 8, false)
    };

    static string Name(bool input, uint device)
    {
        var caps = new byte[input ? 80 : 84];
        int error = input ? waveInGetDevCapsW((UIntPtr)device, caps, 80) : waveOutGetDevCapsW((UIntPtr)device, caps, 84);
        return error == 0 ? System.Text.Encoding.Unicode.GetString(caps, 8, 64).Split('\0')[0] : "";
    }
    // The device Windows treats as the default right now.
    static string Default(bool input)
    {
        uint device = 0, flags = 0;
        var mapper = (IntPtr)(-1);
        int error = input ? waveInMessage(mapper, Preferred, ref device, ref flags) : waveOutMessage(mapper, Preferred, ref device, ref flags);
        return error == 0 ? Name(input, device) : "";
    }
    static string InputName(int id) => Name(true, (uint)id);
    static int Find(string name) => MicChoice.Find(name, (int)waveInGetNumDevs(), InputName);
    internal static string NextInput(string current, int step) =>
        MicChoice.Next(current, step, (int)waveInGetNumDevs(), InputName);

    readonly Thread thread;
    readonly AutoResetEvent wake = new(false);
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly ConcurrentQueue<byte[]> spoken = new();
    // Shared with the game thread and guarded by gate.
    readonly object gate = new();
    readonly VoiceMixer mixer = new();
    bool listen, talk;
    float volume = 1;
    double testUntil;
    string chosen = "";
    volatile bool stopping;
    // The audio thread's own.
    readonly VoiceInput input = new();
    readonly MicGuard guard = new();
    readonly byte[] recorded = new byte[96000 / 50 * 6];
    readonly short[] chunk = new short[VoiceJitter.Chunk * 2];
    Wave mic, speaker;
    bool sending;
    double released, stopped, micCheck, outputCheck, outputRetry;
    string openedFor = "", micName = "", outputName = "";

    volatile bool recording, noOutput, usingDefault;
    volatile MicTrouble trouble;
    volatile float level;
    public bool Recording => recording;
    public bool NoOutput => noOutput;
    // The chosen microphone is not there and the default one stands in.
    public bool UsingDefault => usingDefault;
    public MicTrouble Trouble => trouble;
    public float Level => level;
    double Now => clock.Elapsed.TotalSeconds;

    internal Voice()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Orphans voice", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    public void Set(bool hear, bool talking, int percent, string microphone)
    {
        lock (gate)
        {
            if (listen && !hear) mixer.Clear();
            listen = hear;
            talk = talking;
            if (talking) testUntil = 0;
            volume = percent * .01f;
            chosen = microphone ?? "";
        }
    }
    // Called every frame the test button is held; nothing recorded this way is sent.
    public void Test(string microphone)
    {
        lock (gate) { talk = false; testUntil = Now + .25; chosen = microphone ?? ""; }
    }
    public void Receive(int slot, byte[] block) { lock (gate) mixer.Receive(slot, block, Now); }
    public void Place(int slot, float left, float right, float muffle) { lock (gate) mixer.Place(slot, left, right, muffle); }
    public void Forget(int slot) { lock (gate) mixer.Forget(slot); }
    // Blocks of this player's own speech, ready to send.
    public bool Take(out byte[] block) => spoken.TryDequeue(out block);

    void Run()
    {
        try
        {
            while (!stopping)
            {
                double now = Now;
                bool talking, testing, hearing;
                string wanted;
                float loud;
                lock (gate) { talking = talk; testing = now < testUntil; hearing = listen; wanted = chosen; loud = volume; }
                // Losing the microphone must not silence the other players, and the other way round.
                try { Record(now, talking, testing, wanted); }
                catch (Exception) { CloseMic(); trouble = MicTrouble.Failed; guard.Fail((float)now); }
                try { Play(now, hearing, loud); }
                catch (Exception) { CloseSpeaker(); noOutput = true; outputRetry = now + 3; }
                wake.WaitOne(8);
            }
        }
        catch (Exception) { trouble = MicTrouble.Failed; noOutput = true; }
        finally { CloseMic(); CloseSpeaker(); }
    }

    void CloseMic() { var old = mic; mic = null; recording = false; level = 0; old?.Dispose(); }
    void CloseSpeaker() { var old = speaker; speaker = null; old?.Dispose(); }

    bool OpenMic(double now, string wanted)
    {
        if (!guard.Open((float)now)) return false;
        int found = wanted.Length == 0 ? -1 : Find(wanted), error = 0;
        usingDefault = wanted.Length > 0 && found < 0;
        if (waveInGetNumDevs() > 0)
            foreach (var (rate, channels, bits, floating) in Formats)
            {
                var format = Format.Of(rate, channels, bits, floating);
                mic = Wave.Open(true, found < 0 ? Mapper : (uint)found, format, rate / 50 * format.Align, 10, out error);
                if (mic != null)
                {
                    input.Format(rate, channels, bits, floating);
                    openedFor = wanted;
                    micName = found >= 0 ? wanted : Default(true);
                    micCheck = now + 1;
                    trouble = MicTrouble.None;
                    return true;
                }
                // Another program holds it for itself: no other format will help.
                if (error == Allocated) break;
            }
        trouble = waveInGetNumDevs() == 0 ? MicTrouble.Missing : error == Allocated ? MicTrouble.Busy : MicTrouble.Failed;
        guard.Fail((float)now);
        return false;
    }

    // Unplugged, plugged back in or a new Windows default: open again.
    bool Changed(double now, string wanted)
    {
        if (now < micCheck) return false;
        micCheck = now + 1;
        return micName != (wanted.Length > 0 && Find(wanted) >= 0 ? wanted : Default(true));
    }

    void Send(byte[] block)
    {
        spoken.Enqueue(block);
        while (spoken.Count > 32) spoken.TryDequeue(out _);
    }

    bool Drain()
    {
        bool received = false;
        for (int i = 0; i < 10 && mic.Read(recorded, out int length); i++)
        {
            if (length == 0) continue;
            input.Feed(recorded.AsSpan(0, length), sending ? Send : null);
            received = true;
        }
        return received;
    }

    void Record(double now, bool talking, bool testing, string wanted)
    {
        if (mic != null && (wanted != openedFor || Changed(now, wanted))) CloseMic();
        if (talking || testing)
        {
            released = now;
            // Windows may still own a partly recorded test buffer.
            if (sending != talking && mic != null) CloseMic();
            sending = talking;
            if (!recording && (mic != null || OpenMic(now, wanted)))
            {
                input.Start();
                if (!mic.Start()) { CloseMic(); trouble = MicTrouble.Failed; guard.Fail((float)now); return; }
                recording = true;
                guard.Open((float)now);
            }
        }
        // A moment more after the key, so the last word is whole.
        else if (recording && now - released > .25)
        {
            mic.Stop();
            Drain();
            input.Finish(sending ? Send : null);
            recording = false;
            stopped = now;
        }
        if (!recording)
        {
            level = 0;
            // Kept open a little so that the next word starts at once.
            if (mic != null && now - stopped > 15) CloseMic();
            return;
        }
        if (guard.Silent((float)now, Drain()))
        {
            CloseMic();
            trouble = MicTrouble.Failed;
            guard.Fail((float)now);
            return;
        }
        level = input.Level;
        trouble = input.Silence > 2.5f ? MicTrouble.Silent : MicTrouble.None;
    }

    void Play(double now, bool hearing, float loud)
    {
        if (speaker != null)
        {
            bool gone = !hearing || speaker.Stuck(now);
            if (!gone && now >= outputCheck) { outputCheck = now + 1; gone = Default(false) != outputName; }
            if (gone) CloseSpeaker();
        }
        if (!hearing) return;
        if (speaker == null)
        {
            if (now < outputRetry) return;
            speaker = Wave.Open(false, Mapper, Format.Of(VoiceCodec.Rate, 2, 16, false), chunk.Length * 2, 3, out _);
            noOutput = speaker == null;
            if (speaker == null) { outputRetry = now + 3; return; }
            outputName = Default(false);
            outputCheck = now + 1;
        }
        while (speaker.Room)
        {
            bool heard;
            lock (gate) heard = mixer.Mix(chunk, loud, now);
            if (!heard || !speaker.Write(chunk, now)) break;
        }
    }

    public void Dispose()
    {
        if (stopping) return;
        stopping = true;
        wake.Set();
        // A stuck driver must not hold the game; the thread closes the devices itself.
        thread.Join(500);
    }
}
