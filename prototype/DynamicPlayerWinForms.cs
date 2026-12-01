using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Windows.Forms;
using Thread = System.Threading.Thread;
using Microsoft.Win32;
using Windows.Media.Control;
using Windows.Storage.Streams;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;
        Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            Fail(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
        {
            Fail(e.ExceptionObject as Exception);
        };

        try
        {
            RunApp(args);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunApp(string[] args)
    {
        if (args != null && Array.IndexOf(args, "--settings") >= 0)
        {
            AppSettings.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SettingsForm(null));
            return;
        }

        bool created;
        using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "DynamicPlayer.M0.SingleInstance", out created))
        {
            if (!created)
            {
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new IslandForm());
        }
    }

    private static void Fail(Exception exception)
    {
        try
        {
            string text = exception == null ? "Unknown failure" : exception.ToString();
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prototype.log");
            File.AppendAllText(path,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  FATAL " + text + Environment.NewLine);
            Console.Error.WriteLine(text);
            MessageBox.Show(text, "Dynamic Player", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
        }
    }

    private static Assembly ResolveAssembly(object sender, ResolveEventArgs args)
    {
        if (args.Name.StartsWith("Windows,", StringComparison.OrdinalIgnoreCase))
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Windows.dll");
            if (File.Exists(path))
            {
                return Assembly.Load(File.ReadAllBytes(path));
            }
        }
        return null;
    }
}

internal sealed class SmtcState
{
    public bool HasSession;
    public string Source = "";
    public string Title = "";
    public string Artist = "";
    public string Album = "";
    public string Status = "";
    public double PositionMs;
    public double DurationMs;
    public double Rate = 1.0;
    public bool CanSeek;
    public string Error = "";
}

internal static class SmtcService
{
    private static readonly object Sync = new object();
    private static GlobalSystemMediaTransportControlsSessionManager _manager;

    private static GlobalSystemMediaTransportControlsSessionManager Manager()
    {
        if (_manager == null)
        {
            _manager = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().Result;
        }
        return _manager;
    }

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            return session.GetPlaybackInfo().PlaybackStatus
                == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }
        catch
        {
            return false;
        }
    }

    private static GlobalSystemMediaTransportControlsSession Pick()
    {
        GlobalSystemMediaTransportControlsSessionManager manager = Manager();
        GlobalSystemMediaTransportControlsSession current = manager.GetCurrentSession();

        if (current != null && IsPlaying(current))
        {
            return current;
        }

        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions = manager.GetSessions();
        for (int i = 0; i < sessions.Count; i++)
        {
            if (IsPlaying(sessions[i]))
            {
                return sessions[i];
            }
        }

        if (current != null)
        {
            return current;
        }

        if (sessions.Count > 0)
        {
            return sessions[0];
        }

        return null;
    }

    public static SmtcState GetState()
    {
        SmtcState state = new SmtcState();
        try
        {
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                if (session == null)
                {
                    return state;
                }

                state.HasSession = true;
                state.Source = session.SourceAppUserModelId;

                GlobalSystemMediaTransportControlsSessionMediaProperties props =
                    session.TryGetMediaPropertiesAsync().AsTask().Result;
                state.Title = props.Title == null ? "" : props.Title;
                state.Artist = props.Artist == null ? "" : props.Artist;
                state.Album = props.AlbumTitle == null ? "" : props.AlbumTitle;

                GlobalSystemMediaTransportControlsSessionPlaybackInfo playback = session.GetPlaybackInfo();
                state.Status = playback.PlaybackStatus.ToString();
                state.Rate = playback.PlaybackRate ?? 1.0;
                var controls = playback.Controls;
                state.CanSeek = controls != null && controls.IsPlaybackPositionEnabled;

                GlobalSystemMediaTransportControlsSessionTimelineProperties timeline =
                    session.GetTimelineProperties();
                state.PositionMs = timeline.Position.TotalMilliseconds;
                double durationMs = (timeline.EndTime - timeline.StartTime).TotalMilliseconds;
                if (durationMs <= 0 && timeline.MaxSeekTime > timeline.MinSeekTime)
                {
                    durationMs = (timeline.MaxSeekTime - timeline.MinSeekTime).TotalMilliseconds;
                }
                state.DurationMs = durationMs > 0 ? durationMs : 0;
                if (state.Rate <= 0)
                {
                    state.Rate = 1.0;
                }
            }
        }
        catch (Exception ex)
        {
            state.Error = ex.GetType().Name + ": " + ex.Message;
        }
        return state;
    }

    public static byte[] GetCover()
    {
        try
        {
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                if (session == null)
                {
                    return null;
                }

                GlobalSystemMediaTransportControlsSessionMediaProperties props =
                    session.TryGetMediaPropertiesAsync().AsTask().Result;
                IRandomAccessStreamReference thumbnail = props.Thumbnail;
                if (thumbnail == null)
                {
                    return null;
                }

                using (IRandomAccessStreamWithContentType stream = thumbnail.OpenReadAsync().AsTask().Result)
                using (Stream net = stream.AsStreamForRead())
                using (MemoryStream memory = new MemoryStream())
                {
                    net.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }
        catch
        {
            return null;
        }
    }

    public static bool Toggle()
    {
        try
        {
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                return session != null && session.TryTogglePlayPauseAsync().AsTask().Result;
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool Next()
    {
        try
        {
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                return session != null && session.TrySkipNextAsync().AsTask().Result;
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool Previous()
    {
        try
        {
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                return session != null && session.TrySkipPreviousAsync().AsTask().Result;
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool Seek(double positionMs)
    {
        try
        {
            if (positionMs < 0)
            {
                positionMs = 0;
            }
            long ticks = (long)(positionMs * TimeSpan.TicksPerMillisecond);
            lock (Sync)
            {
                GlobalSystemMediaTransportControlsSession session = Pick();
                return session != null &&
                       session.TryChangePlaybackPositionAsync(ticks).AsTask().Result;
            }
        }
        catch
        {
            return false;
        }
    }
}

[ComImport]
[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorComObject
{
}

[ComImport]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig]
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

    [PreserveSig]
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
}

[ComImport]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig]
    int Activate(ref Guid iid, int classContext, IntPtr activationParams,
        [MarshalAs(UnmanagedType.IUnknown)] out object instance);
}

[ComImport]
[Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    [PreserveSig]
    int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity,
        IntPtr format, IntPtr audioSessionGuid);

    [PreserveSig]
    int GetBufferSize(out uint frames);

    [PreserveSig]
    int GetStreamLatency(out long latency);

    [PreserveSig]
    int GetCurrentPadding(out uint frames);

    [PreserveSig]
    int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);

    [PreserveSig]
    int GetMixFormat(out IntPtr format);

    [PreserveSig]
    int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

    [PreserveSig]
    int Start();

    [PreserveSig]
    int Stop();

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int SetEventHandle(IntPtr handle);

    [PreserveSig]
    int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport]
[Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    [PreserveSig]
    int GetBuffer(out IntPtr data, out uint frames, out uint flags,
        out ulong devicePosition, out ulong qpcPosition);

    [PreserveSig]
    int ReleaseBuffer(uint frames);

    [PreserveSig]
    int GetNextPacketSize(out uint frames);
}

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct WAVEFORMATEX
{
    public ushort wFormatTag;
    public ushort nChannels;
    public uint nSamplesPerSec;
    public uint nAvgBytesPerSec;
    public ushort nBlockAlign;
    public ushort wBitsPerSample;
    public ushort cbSize;
}

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct WAVEFORMATEXTENSIBLE
{
    public WAVEFORMATEX Format;
    public ushort wValidBitsPerSample;
    public uint dwChannelMask;
    public Guid SubFormat;
}

// Real-time peak level of the media app's audio session. WASAPI exposes a peak
// meter on every session; querying it costs no audio capture and only a handful
// of COM objects. The session is matched to the SMTC source by process name and
// falls back to the loudest non-system session while the player is UWP-packaged.
internal static class AudioSessionMeter
{
    private const int ERender = 0;
    private const int EMultimedia = 1;
    private const int ClsCtxInProcServer = 1;
    private const double RescanSeconds = 30.0;
    private const double RetrySeconds = 1.0;

    private static IAudioMeterInformation _meter;
    private static string _source = "";
    private static DateTime _lastScan = DateTime.MinValue;
    private static string _status = "";

    public static string Status
    {
        get { return _status; }
    }

    public static void Prepare(string source)
    {
        if (string.IsNullOrEmpty(source))
        {
            Release();
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (source == _source)
        {
            if (_meter != null && (now - _lastScan).TotalSeconds < RescanSeconds)
            {
                return;
            }
            if (_meter == null && (now - _lastScan).TotalSeconds < RetrySeconds)
            {
                return;
            }
        }

        _source = source;
        _lastScan = now;
        Scan(source);
    }

    // Returns the linear peak (0..1) of the bound session, or -1 when no
    // session is bound so the caller can fall back to its synthetic wave.
    public static float Read()
    {
        IAudioMeterInformation meter = _meter;
        if (meter == null)
        {
            return -1f;
        }

        try
        {
            float peak;
            if (meter.GetPeakValue(out peak) < 0)
            {
                Lose();
                return -1f;
            }
            if (float.IsNaN(peak) || float.IsInfinity(peak) || peak < 0f)
            {
                return 0f;
            }
            return peak > 1f ? 1f : peak;
        }
        catch
        {
            Lose();
            return -1f;
        }
    }

    public static void Release()
    {
        _meter = null;
        _source = "";
        _status = "";
        _lastScan = DateTime.MinValue;
    }

    private static void Lose()
    {
        _meter = null;
        _status = "session lost";
        _lastScan = DateTime.MinValue;
    }

    private static void Scan(string source)
    {
        _meter = null;
        try
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out device) < 0 || device == null)
            {
                _status = "no output device";
                return;
            }

            Guid iid = typeof(IAudioSessionManager2).GUID;
            object managerObject;
            if (device.Activate(ref iid, ClsCtxInProcServer, IntPtr.Zero, out managerObject) < 0 ||
                managerObject == null)
            {
                _status = "no session manager";
                return;
            }

            IAudioSessionManager2 manager = (IAudioSessionManager2)managerObject;
            IAudioSessionEnumerator sessions;
            if (manager.GetSessionEnumerator(out sessions) < 0 || sessions == null)
            {
                _status = "no session list";
                return;
            }

            int count;
            if (sessions.GetCount(out count) < 0)
            {
                _status = "no session count";
                return;
            }

            int ownPid = Process.GetCurrentProcess().Id;
            string lowerSource = source.ToLowerInvariant();
            IAudioMeterInformation best = null;
            string bestInfo = "";
            int bestRank = -1;
            float bestPeak = -1f;
            int seen = 0;

            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl control;
                if (sessions.GetSession(i, out control) < 0 || control == null)
                {
                    continue;
                }
                try
                {
                    IAudioSessionControl2 control2 = control as IAudioSessionControl2;
                    if (control2 == null || control2.IsSystemSoundsSession() == 0)
                    {
                        continue;
                    }

                    int pid;
                    if (control2.GetProcessId(out pid) < 0 || pid <= 0 || pid == ownPid)
                    {
                        continue;
                    }

                    IAudioMeterInformation meter = control as IAudioMeterInformation;
                    if (meter == null)
                    {
                        continue;
                    }

                    float peak;
                    if (meter.GetPeakValue(out peak) < 0)
                    {
                        continue;
                    }

                    seen++;
                    string processName = ProcessName(pid);
                    bool exact = Matches(lowerSource, processName);
                    int rank = exact ? 2 : (peak > 0.0005f ? 1 : 0);
                    if (rank > bestRank || (rank == bestRank && peak > bestPeak))
                    {
                        bestRank = rank;
                        bestPeak = peak;
                        best = meter;
                        bestInfo = processName + " pid=" + pid + (exact ? " (name)" : " (peak)");
                    }
                }
                catch
                {
                }
            }

            if (best != null && bestRank > 0)
            {
                _meter = best;
                _status = bestInfo;
            }
            else
            {
                _status = "no session for " + source + " (" + seen + " active)";
            }
        }
        catch (Exception ex)
        {
            _status = "error: " + ex.GetType().Name;
        }
    }

    private static string ProcessName(int pid)
    {
        try
        {
            using (Process process = Process.GetProcessById(pid))
            {
                return process.ProcessName.ToLowerInvariant();
            }
        }
        catch
        {
            return "";
        }
    }

    private static bool Matches(string lowerSource, string lowerProcess)
    {
        if (lowerProcess.Length < 2)
        {
            return false;
        }
        return lowerSource == lowerProcess ||
               lowerSource == lowerProcess + ".exe" ||
               lowerSource.Contains(lowerProcess + ".exe");
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig]
        int GetAudioSessionControl(ref Guid audioSessionGuid, int streamFlags,
            out IAudioSessionControl sessionControl);

        [PreserveSig]
        int GetSimpleAudioVolume(ref Guid audioSessionGuid, int streamFlags, out IntPtr audioVolume);

        [PreserveSig]
        int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int sessionCount);

        [PreserveSig]
        int GetSession(int sessionCount, out IAudioSessionControl session);
    }

    [ComImport]
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
    }

    [ComImport]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig]
        int GetState(out int state);

        [PreserveSig]
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);

        [PreserveSig]
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string displayName, ref Guid eventContext);

        [PreserveSig]
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);

        [PreserveSig]
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string iconPath, ref Guid eventContext);

        [PreserveSig]
        int GetGroupingParam(out Guid groupingParam);

        [PreserveSig]
        int SetGroupingParam(ref Guid groupingParam, ref Guid eventContext);

        [PreserveSig]
        int RegisterAudioSessionNotification(IntPtr newNotifications);

        [PreserveSig]
        int UnregisterAudioSessionNotification(IntPtr newNotifications);

        [PreserveSig]
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionIdentifier);

        [PreserveSig]
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionInstanceIdentifier);

        [PreserveSig]
        int GetProcessId(out int processId);

        [PreserveSig]
        int IsSystemSoundsSession();

        [PreserveSig]
        int SetDuckingPreference(bool optOut);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float peak);
    }
}

// WASAPI loopback capture of the default output device, split into five bands
// with biquad band-pass filters and a per-band envelope follower. No audio is
// stored: each packet is filtered, sampled and released. The thread only runs
// while SMTC reports playback, and the session peak meter stays as a fallback.
internal static class AudioLoopbackMeter
{
    private const int BandCount = 5;
    private static readonly object Sync = new object();
    private static Session _session;
    private static string _status = "";
    private static int _lastFailureTick;

    public static string Status
    {
        get { return _status; }
    }

    public static bool HasData
    {
        get
        {
            Session session = _session;
            return session != null && session.HasData;
        }
    }

    public static void EnsureStarted()
    {
        lock (Sync)
        {
            if (_session != null)
            {
                if (!_session.Finished && !_session.Stale)
                {
                    return;
                }
                bool failed = _session.Finished && !_session.HasData;
                _session.Stop();
                _session = null;
                if (failed)
                {
                    _lastFailureTick = Environment.TickCount;
                }
            }

            if (_lastFailureTick != 0 &&
                unchecked(Environment.TickCount - _lastFailureTick) < 5000)
            {
                return;
            }

            _status = "";
            _session = new Session();
            _session.Begin();
        }
    }

    public static void Stop()
    {
        Session session;
        lock (Sync)
        {
            session = _session;
            _session = null;
            _lastFailureTick = 0;
        }
        if (session != null)
        {
            session.Stop();
        }
    }

    public static bool Read(float[] bands)
    {
        Session session = _session;
        return session != null && session.Read(bands);
    }

    internal static void Report(string status)
    {
        _status = status;
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, int coInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pointer);

    private sealed class Session
    {
        private static readonly double[] CenterHz = new double[] { 90, 300, 900, 2700, 7000 };
        private const double BandQ = 1.0;

        private readonly object _sync = new object();
        private readonly float[] _bands = new float[BandCount];
        private readonly double[] _env = new double[BandCount];
        private readonly double[] _x1 = new double[BandCount];
        private readonly double[] _x2 = new double[BandCount];
        private readonly double[] _y1 = new double[BandCount];
        private readonly double[] _y2 = new double[BandCount];
        private readonly double[] _b0 = new double[BandCount];
        private readonly double[] _b1 = new double[BandCount];
        private readonly double[] _b2 = new double[BandCount];
        private readonly double[] _a1 = new double[BandCount];
        private readonly double[] _a2 = new double[BandCount];
        private readonly double[] _attack = new double[BandCount];
        private readonly double[] _release = new double[BandCount];

        private volatile bool _run;
        private volatile bool _hasData;
        private volatile bool _finished;
        private volatile int _lastPacketTick;
        private Thread _thread;
        private float[] _sampleBuffer;
        private short[] _shortBuffer;
        private int[] _intBuffer;

        public bool HasData
        {
            get { return _hasData; }
        }

        public bool Finished
        {
            get { return _finished; }
        }

        public bool Stale
        {
            get
            {
                return _hasData &&
                    unchecked(Environment.TickCount - _lastPacketTick) > 3000;
            }
        }

        public void Begin()
        {
            _run = true;
            _finished = false;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Name = "DynamicPlayer.Loopback";
            _thread.Start();
        }

        public void Stop()
        {
            _run = false;
        }

        public bool Read(float[] bands)
        {
            if (!_hasData)
            {
                return false;
            }
            lock (_sync)
            {
                for (int i = 0; i < BandCount; i++)
                {
                    bands[i] = _bands[i];
                }
            }
            return true;
        }

        private void Run()
        {
            int coHr = AudioLoopbackMeter.CoInitializeEx(IntPtr.Zero, 0);
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) < 0 || device == null)
                {
                    AudioLoopbackMeter.Report("failed (no output device)");
                    return;
                }

                Guid clientIid = typeof(IAudioClient).GUID;
                object clientObject;
                if (device.Activate(ref clientIid, 1, IntPtr.Zero, out clientObject) < 0 ||
                    clientObject == null)
                {
                    AudioLoopbackMeter.Report("failed (no audio client)");
                    return;
                }
                client = (IAudioClient)clientObject;

                IntPtr formatPtr;
                if (client.GetMixFormat(out formatPtr) < 0 || formatPtr == IntPtr.Zero)
                {
                    AudioLoopbackMeter.Report("failed (no mix format)");
                    return;
                }

                FormatInfo info;
                int initHr;
                try
                {
                    info = FormatInfo.Read(formatPtr);
                    if (info == null)
                    {
                        AudioLoopbackMeter.Report("failed (unsupported format)");
                        return;
                    }
                    ConfigureFilters(info.SampleRate);
                    initHr = client.Initialize(0, 0x00020000, 2000000, 0, formatPtr, IntPtr.Zero);
                }
                finally
                {
                    AudioLoopbackMeter.CoTaskMemFree(formatPtr);
                }

                if (initHr < 0)
                {
                    AudioLoopbackMeter.Report("failed (initialize 0x" + initHr.ToString("X8") + ")");
                    return;
                }

                Guid captureIid = typeof(IAudioCaptureClient).GUID;
                object captureObject;
                if (client.GetService(ref captureIid, out captureObject) < 0 || captureObject == null)
                {
                    AudioLoopbackMeter.Report("failed (no capture client)");
                    return;
                }
                capture = (IAudioCaptureClient)captureObject;

                if (client.Start() < 0)
                {
                    AudioLoopbackMeter.Report("failed (start)");
                    return;
                }

                AudioLoopbackMeter.Report("loopback " + info.SampleRate + " Hz, " +
                    info.Channels + " ch, " +
                    (info.IsFloat ? "float32" : info.Bits + "-bit pcm"));

                while (_run)
                {
                    uint packet;
                    if (capture.GetNextPacketSize(out packet) < 0)
                    {
                        break;
                    }
                    if (packet == 0)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    while (packet > 0 && _run)
                    {
                        IntPtr data;
                        uint frames;
                        uint flags;
                        ulong devicePosition;
                        ulong qpcPosition;
                        if (capture.GetBuffer(out data, out frames, out flags,
                            out devicePosition, out qpcPosition) < 0)
                        {
                            packet = 0;
                            break;
                        }

                        try
                        {
                            _lastPacketTick = Environment.TickCount;
                            _hasData = true;
                            if (frames > 0)
                            {
                                if ((flags & 0x2) != 0 || data == IntPtr.Zero)
                                {
                                    FeedSilence((int)frames * info.Channels);
                                }
                                else
                                {
                                    Feed(data, frames, info);
                                }
                            }
                        }
                        finally
                        {
                            capture.ReleaseBuffer(frames);
                        }

                        if (capture.GetNextPacketSize(out packet) < 0)
                        {
                            packet = 0;
                            break;
                        }
                    }
                }

                client.Stop();
            }
            catch (Exception ex)
            {
                AudioLoopbackMeter.Report("failed (" + ex.GetType().Name + ")");
            }
            finally
            {
                _hasData = false;
                _finished = true;
                if (capture != null)
                {
                    try { Marshal.ReleaseComObject(capture); } catch { }
                }
                if (client != null)
                {
                    try { Marshal.ReleaseComObject(client); } catch { }
                }
                if (device != null)
                {
                    try { Marshal.ReleaseComObject(device); } catch { }
                }
                if (enumerator != null)
                {
                    try { Marshal.ReleaseComObject(enumerator); } catch { }
                }
                if (coHr >= 0)
                {
                    AudioLoopbackMeter.CoUninitialize();
                }
            }
        }

        private void ConfigureFilters(int sampleRate)
        {
            for (int i = 0; i < BandCount; i++)
            {
                double f0 = CenterHz[i];
                if (f0 > sampleRate * 0.45)
                {
                    f0 = sampleRate * 0.45;
                }
                double w0 = 2.0 * Math.PI * f0 / sampleRate;
                double alpha = Math.Sin(w0) / (2.0 * BandQ);
                double a0 = 1.0 + alpha;
                _b0[i] = alpha / a0;
                _b1[i] = 0.0;
                _b2[i] = -alpha / a0;
                _a1[i] = -2.0 * Math.Cos(w0) / a0;
                _a2[i] = (1.0 - alpha) / a0;
                _attack[i] = 1.0 - Math.Exp(-1.0 / (0.008 * sampleRate));
                _release[i] = 1.0 - Math.Exp(-1.0 / (0.080 * sampleRate));
            }
        }

        private void Feed(IntPtr data, uint frames, FormatInfo info)
        {
            int channels = info.Channels;
            int count = (int)frames * channels;
            if (_sampleBuffer == null || _sampleBuffer.Length < count)
            {
                _sampleBuffer = new float[count];
            }

            if (info.IsFloat)
            {
                Marshal.Copy(data, _sampleBuffer, 0, count);
            }
            else if (info.Bits == 16)
            {
                if (_shortBuffer == null || _shortBuffer.Length < count)
                {
                    _shortBuffer = new short[count];
                }
                Marshal.Copy(data, _shortBuffer, 0, count);
                for (int i = 0; i < count; i++)
                {
                    _sampleBuffer[i] = _shortBuffer[i] / 32768f;
                }
            }
            else
            {
                if (_intBuffer == null || _intBuffer.Length < count)
                {
                    _intBuffer = new int[count];
                }
                Marshal.Copy(data, _intBuffer, 0, count);
                for (int i = 0; i < count; i++)
                {
                    _sampleBuffer[i] = (float)(_intBuffer[i] / 2147483648.0);
                }
            }

            int used = channels >= 2 ? 2 : 1;
            for (int frame = 0; frame < frames; frame++)
            {
                int index = frame * channels;
                float sample = _sampleBuffer[index];
                if (used == 2)
                {
                    sample = (sample + _sampleBuffer[index + 1]) * 0.5f;
                }
                FeedSample(sample);
            }

            lock (_sync)
            {
                for (int i = 0; i < BandCount; i++)
                {
                    _bands[i] = (float)_env[i];
                }
            }
        }

        private void FeedSilence(int samples)
        {
            for (int i = 0; i < samples; i++)
            {
                FeedSample(0f);
            }
            lock (_sync)
            {
                for (int i = 0; i < BandCount; i++)
                {
                    _bands[i] = (float)_env[i];
                }
            }
        }

        private void FeedSample(float sample)
        {
            for (int i = 0; i < BandCount; i++)
            {
                double y = _b0[i] * sample + _b1[i] * _x1[i] + _b2[i] * _x2[i]
                    - _a1[i] * _y1[i] - _a2[i] * _y2[i];
                _x2[i] = _x1[i];
                _x1[i] = sample;
                _y2[i] = _y1[i];
                _y1[i] = y;

                double value = Math.Abs(y);
                double env = _env[i];
                env += (value - env) * (value > env ? _attack[i] : _release[i]);
                _env[i] = env;
            }
        }
    }

    private sealed class FormatInfo
    {
        private static readonly Guid IeeeFloatSubFormat =
            new Guid("00000003-0000-0010-8000-00AA00389B71");

        public int Channels;
        public int SampleRate;
        public int Bits;
        public bool IsFloat;

        public static FormatInfo Read(IntPtr pointer)
        {
            WAVEFORMATEX wf = (WAVEFORMATEX)Marshal.PtrToStructure(pointer, typeof(WAVEFORMATEX));
            int tag = wf.wFormatTag;
            int bits = wf.wBitsPerSample;
            bool isFloat = tag == 3;

            if (tag == 0xFFFE && wf.cbSize >= 22)
            {
                WAVEFORMATEXTENSIBLE ext =
                    (WAVEFORMATEXTENSIBLE)Marshal.PtrToStructure(pointer, typeof(WAVEFORMATEXTENSIBLE));
                isFloat = ext.SubFormat == IeeeFloatSubFormat;
                bits = ext.Format.wBitsPerSample;
            }

            if (wf.nChannels <= 0 || wf.nSamplesPerSec == 0)
            {
                return null;
            }
            if (isFloat && bits == 32)
            {
                return new FormatInfo
                {
                    Channels = wf.nChannels,
                    SampleRate = (int)wf.nSamplesPerSec,
                    Bits = 32,
                    IsFloat = true
                };
            }
            if (!isFloat && (bits == 16 || bits == 32))
            {
                return new FormatInfo
                {
                    Channels = wf.nChannels,
                    SampleRate = (int)wf.nSamplesPerSec,
                    Bits = bits,
                    IsFloat = false
                };
            }
            return null;
        }
    }
}

internal enum IslandView
{
    Idle,
    Compact,
    Expanded,
    TrackChange
}

internal sealed class IslandForm : Form
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
        ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
        int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_LAYERED = 0x00080000;

    private const int SwpNoSize = 0x0001;
    private const int SwpNoMove = 0x0002;
    private const int SwpNoActivate = 0x0010;

    private readonly string _logPath;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private readonly Font _titleFont;
    private readonly Font _artistFont;
    private readonly Font _cardTitleFont;
    private readonly Font _cardArtistFont;
    private readonly Font _timeFont;

    private readonly Timer _pollTimer;
    private readonly Timer _uiTimer;
    private readonly Timer _waveTimer;
    private readonly Timer _progressTimer;
    private readonly Timer _topmostTimer;
    private readonly Timer _cardTimer;
    private readonly Timer _showTimer;
    private readonly Timer _borderTimer;

    private NotifyIcon _tray;
    private ContextMenuStrip _trayMenu;
    private Icon _trayIcon;
    private bool _trayTipShown;
    private bool _allowShow;

    private IslandView _view = IslandView.Idle;
    private bool _playing;
    private bool _hasSession;
    private bool _seenSession;
    private string _trackKey = "";
    private string _cardKey = "";
    private string _pendingCardKey = "";
    private DateTime _pendingCardSince = DateTime.MinValue;
    private const double CardConfirmSeconds = 0.8;
    private string _title = "";
    private string _artist = "";
    private string _source = "";
    private double _durationMs;
    private double _basePositionMs;
    private double _baseT;
    private double _rate = 1.0;
    private bool _seeking;
    private bool _canSeek;
    private double _seekPreviewMs;
    private DateTime _seekHoldUntil = DateTime.MinValue;
    private DateTime _lastDragSeekAt = DateTime.MinValue;
    private double _pendingSeekTargetMs = -1;

    private Image _cover;
    private Image _coverPlaceholder;
    private bool _suppressCover;
    private Image _oldCover;
    private Color _accent = Color.FromArgb(91, 129, 204);
    private Color _waveColor = Color.White;
    private static readonly Color MonochromeWave = Color.FromArgb(222, 222, 228);
    private readonly float[] _levels = new float[5];
    private readonly float[] _bands = new float[5];
    private readonly float[] _bandPeak = new float[5];
    private string _lastLoopStatus = "";
    // Each band is normalized against its own slowly-decaying peak, then given a
    // mild downward trim so quiet bands still move and peaks stay punchy. The
    // session-peak fallback uses fixed weights and release speeds instead.
    private static readonly float[] BandTrims = new float[] { 1.0f, 0.92f, 0.88f, 0.82f, 0.78f };
    private static readonly float[] WaveWeights = new float[] { 1.0f, 0.55f, 0.85f, 0.45f, 0.72f };
    private static readonly float[] WaveReleases = new float[] { 0.14f, 0.26f, 0.20f, 0.34f, 0.28f };

    private bool _animating;
    private DateTime _animStart;
    private float _fromW;
    private float _fromH;
    private float _targetW;
    private float _targetH;

    private bool _inCard;
    private bool _flipping;
    private DateTime _flipStart;
    private DateTime _lastCardAt = DateTime.MinValue;
    private IslandView _cardReturnView = IslandView.Compact;

    private bool _blockClick;
    private bool _darkBackground;
    private float _darkMix;
    private float _darkMixTarget;
    private int _hoverButton;
    private int _pressedButton;

    // Play/pause toggle animation adapted from Uiverse.io by bbaginuk
    // https://uiverse.io/bbaginuk/tame-snake-32
    // MIT License, Copyright (c) catraco (Catraco), bbaginuk
    private bool _iconAnimating;
    private DateTime _iconAnimStart;
    private float _iconScale = 1f;
    private int _iconAlpha = 255;
    private float _controlsAlpha = 1f;
    private DateTime _controlsFadeStart = DateTime.MinValue;
    private DateTime _marqueeStart = DateTime.UtcNow;
    private ClickCatcher _clickCatcher;
    private GlowForm _glow;
    private readonly Timer _catcherTimer;
    private Bitmap _surface;
    private IslandView _transitionFrom;
    private IslandView _transitionTo;
    private DateTime _transitionStart;
    private bool _transitionActive;
    private float _fromRadius;
    private float _toRadius;

    public IslandForm()
    {
        _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prototype.log");
        Log("WinForms prototype starting");
        AppSettings.Load();

        FormBorderStyle = FormBorderStyle.None;
        Text = "Dynamic Player";
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(10, 10, 10);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _titleFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        _artistFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
        _cardTitleFont = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold, GraphicsUnit.Pixel);
        _cardArtistFont = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        _timeFont = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        _coverPlaceholder = LoadCoverPlaceholder();

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Width = 72;
        Height = 24;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + 8;
        UpdateRegion();

        _pollTimer = new Timer();
        _pollTimer.Interval = 500;
        _pollTimer.Tick += PollTimerTick;
        _pollTimer.Start();

        _uiTimer = new Timer();
        _uiTimer.Interval = 16;
        _uiTimer.Tick += UiTimerTick;
        _uiTimer.Start();

        _waveTimer = new Timer();
        _waveTimer.Interval = 33;
        _waveTimer.Tick += WaveTimerTick;
        _waveTimer.Start();

        _progressTimer = new Timer();
        _progressTimer.Interval = 250;
        _progressTimer.Tick += ProgressTimerTick;
        _progressTimer.Start();

        _topmostTimer = new Timer();
        _topmostTimer.Interval = 2000;
        _topmostTimer.Tick += TopmostTimerTick;
        _topmostTimer.Start();

        _cardTimer = new Timer();
        _cardTimer.Interval = 2500;
        _cardTimer.Tick += CardTimerTick;

        _showTimer = new Timer();
        _showTimer.Interval = 350;
        _showTimer.Tick += ShowTimerTick;
        _showTimer.Start();

        _borderTimer = new Timer();
        _borderTimer.Interval = 400;
        _borderTimer.Tick += BorderTimerTick;
        _borderTimer.Start();

        _catcherTimer = new Timer();
        _catcherTimer.Interval = 300;
        _catcherTimer.Tick += CatcherTimerTick;

        Poll();
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override void SetVisibleCore(bool value)
    {
        // Application.Run shows the form immediately, before the island has been sized.
        // Keep it hidden until ShowTimerTick has applied the correct bounds.
        if (value && !_allowShow)
        {
            base.SetVisibleCore(false);
            return;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyNoActivate();
        SetTopmost();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyNoActivate();
        SetTopmost();
        ShowWindow(Handle, 4);
        Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _pollTimer.Stop();
        _uiTimer.Stop();
        _waveTimer.Stop();
        _progressTimer.Stop();
        _topmostTimer.Stop();
        _cardTimer.Stop();
        _showTimer.Stop();
        _borderTimer.Stop();
        _catcherTimer.Stop();
        AudioSessionMeter.Release();
        AudioLoopbackMeter.Stop();
        if (_coverPlaceholder != null)
        {
            _coverPlaceholder.Dispose();
            _coverPlaceholder = null;
        }
        if (_clickCatcher != null)
        {
            _clickCatcher.Close();
            _clickCatcher.Dispose();
            _clickCatcher = null;
        }
        if (_glow != null)
        {
            _glow.Hide();
            _glow.Dispose();
            _glow = null;
        }
        if (_settingsForm != null)
        {
            _settingsForm.Close();
            _settingsForm.Dispose();
            _settingsForm = null;
        }

        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }
        if (_trayIcon != null)
        {
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        if (_trayMenu != null)
        {
            _trayMenu.Dispose();
            _trayMenu = null;
        }
        if (_cover != null) { _cover.Dispose(); _cover = null; }
        if (_oldCover != null) { _oldCover.Dispose(); _oldCover = null; }
        if (_surface != null) { _surface.Dispose(); _surface = null; }

        _titleFont.Dispose();
        _artistFont.Dispose();
        _cardTitleFont.Dispose();
        _cardArtistFont.Dispose();
        _timeFont.Dispose();

        base.OnFormClosing(e);
    }

    private SettingsForm _settingsForm;

    private void CreateTray()
    {
        _trayMenu = new ContextMenuStrip();
        ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…");
        ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
        _trayMenu.Items.Add(settingsItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(exitItem);

        settingsItem.Click += delegate
        {
            ShowSettings();
        };
        exitItem.Click += delegate
        {
            Close();
        };

        _trayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if (_trayIcon == null)
        {
            _trayIcon = CreateTrayIcon();
        }
        Icon = _trayIcon;
        Log("Explorer tray available=" + (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero));
        _tray = new NotifyIcon();
        _tray.Icon = _trayIcon;
        _tray.Text = "Dynamic Player · 右键设置";
        _tray.ContextMenuStrip = _trayMenu;
        _tray.DoubleClick += delegate
        {
            ToggleVisibility();
        };
        _tray.Visible = true;
    }

    private void ToggleVisibility()
    {
        if (Visible)
        {
            Hide();
            if (_glow != null)
            {
                _glow.Hide();
            }
        }
        else
        {
            Show();
            SetTopmost();
            ShowWindow(Handle, 4);
            UpdateGlow();
        }
    }

    private static Icon CreateTrayIcon()
    {
        using (Bitmap bitmap = new Bitmap(32, 32))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using (GraphicsPath path = RoundedPath(new RectangleF(2, 7, 28, 18), 9))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(10, 10, 12)))
            using (Pen border = new Pen(Color.FromArgb(110, 190, 190, 195), 1.2f))
            {
                graphics.FillPath(fill, path);
                graphics.DrawPath(border, path);
            }

            using (SolidBrush bars = new SolidBrush(Color.FromArgb(235, 235, 240)))
            {
                graphics.FillRectangle(bars, 9, 16, 3, 4);
                graphics.FillRectangle(bars, 14, 12, 3, 12);
                graphics.FillRectangle(bars, 19, 15, 3, 6);
                graphics.FillRectangle(bars, 24, 17, 3, 2);
            }

            IntPtr handle = bitmap.GetHicon();
            Icon icon = (Icon)Icon.FromHandle(handle).Clone();
            DestroyIcon(handle);
            return icon;
        }
    }

    private void ShowSettings()
    {
        HideClickCatcher();
        if (_settingsForm == null || _settingsForm.IsDisposed)
        {
            _settingsForm = new SettingsForm(this);
            _settingsForm.FormClosed += delegate
            {
                _settingsForm = null;
                if (_view == IslandView.Expanded)
                {
                    _catcherTimer.Stop();
                    _catcherTimer.Start();
                }
            };
            _settingsForm.Show();
            _settingsForm.TopMost = true;
            _settingsForm.Activate();
            _settingsForm.BringToFront();
        }
        else
        {
            _settingsForm.Activate();
        }
    }

    internal void ApplySettings()
    {
        if (!AppSettings.ShowTrackCard && _view == IslandView.TrackChange)
        {
            _cardTimer.Stop();
            _inCard = false;
            _flipping = false;
            SetView(_cardReturnView);
        }
        if (_view == IslandView.Compact)
        {
            Size target = SizeFor(IslandView.Compact);
            bool headingToTarget = _animating &&
                _targetW == target.Width && _targetH == target.Height;
            if (!headingToTarget && (Width != target.Width || Height != target.Height))
            {
                StartSizeAnimation(target, IslandView.Compact);
            }
        }
        Invalidate();
        UpdateGlow();
    }

    private void ApplyNoActivate()
    {
        if (!IsHandleCreated)
        {
            return;
        }
        IntPtr style = GetWindowLongPtr(Handle, GWL_EXSTYLE);
        long value = style.ToInt64();
        value = value | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(value));
    }

    private void SetTopmost()
    {
        if (!IsHandleCreated)
        {
            return;
        }
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0,
            SwpNoSize | SwpNoMove | SwpNoActivate);
    }

    private void TopmostTimerTick(object sender, EventArgs e)
    {
        SetTopmost();
    }

    private void ShowTimerTick(object sender, EventArgs e)
    {
        _showTimer.Stop();

        // Create the tray icon once the message loop is running. Adding it from the
        // constructor (before Application.Run) can silently fail on Windows 11.
        if (_tray == null)
        {
            CreateTray();
        }

        // Create the handle while hidden, snap to the current view's size, then show.
        // Otherwise the window would flash at Windows' 136x39 minimum tracking size.
        IntPtr handle = Handle;
        Size initial = SizeFor(_view);
        _animating = false;
        _transitionActive = false;
        ApplyBounds(initial.Width, initial.Height);

        _allowShow = true;
        Visible = true;
        ShowWindow(handle, 5);
        SetTopmost();

        _darkBackground = DetectDarkBackground();
        _darkMix = _darkBackground ? 1f : 0f;
        _darkMixTarget = _darkMix;
        Invalidate();
        UpdateGlow();
        Log("Force show");
        if (!_trayTipShown && _tray != null)
        {
            _trayTipShown = true;
            _tray.ShowBalloonTip(5000, "Dynamic Player",
                "托盘图标在右下角通知区；右键打开设置，双击显示/隐藏。",
                ToolTipIcon.Info);
        }
    }

    private void BorderTimerTick(object sender, EventArgs e)
    {
        bool dark = DetectDarkBackground();
        if (dark != _darkBackground)
        {
            _darkBackground = dark;
            _darkMixTarget = dark ? 1f : 0f;
        }
    }

    private void ShowClickCatcher()
    {
        if (_clickCatcher == null)
        {
            _clickCatcher = new ClickCatcher();
            _clickCatcher.Click += delegate
            {
                if (_clickCatcher != null && DateTime.UtcNow >= _clickCatcher.ArmedAt)
                {
                    SetView(IslandView.Compact);
                }
            };
        }
        _clickCatcher.Bounds = SystemInformation.WorkingArea;
        if (!_clickCatcher.Visible)
        {
            _clickCatcher.Show();
        }
        _clickCatcher.ArmedAt = DateTime.UtcNow.AddMilliseconds(300);
        SetTopmost();
    }

    private void CatcherTimerTick(object sender, EventArgs e)
    {
        _catcherTimer.Stop();
        if (_view == IslandView.Expanded && (_settingsForm == null || _settingsForm.IsDisposed))
        {
            ShowClickCatcher();
        }
    }

    private void HideClickCatcher()
    {
        if (_clickCatcher != null && _clickCatcher.Visible)
        {
            _clickCatcher.Hide();
        }
    }

    private int SampleStrip(int x, int y, int width, int height, ref int count)
    {
        if (width <= 0 || height <= 0)
        {
            return 0;
        }
        try
        {
            using (Bitmap bitmap = new Bitmap(width, height))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height));
                int sum = 0;
                int stepX = Math.Max(1, width / 8);
                for (int yy = 0; yy < height; yy++)
                {
                    for (int xx = 0; xx < width; xx += stepX)
                    {
                        Color c = bitmap.GetPixel(xx, yy);
                        sum += (int)(0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
                        count++;
                    }
                }
                return sum;
            }
        }
        catch
        {
            return 0;
        }
    }

    private bool DetectDarkBackground()
    {
        try
        {
            int count = 0;
            int sum = 0;
            // Sample outside the soft glow margin so the glow does not bias the result.
            sum += SampleStrip(Left - 18, Top, 2, Height, ref count);
            sum += SampleStrip(Left + Width + 16, Top, 2, Height, ref count);
            sum += SampleStrip(Left, Top + Height + 16, Width, 2, ref count);
            if (count <= 0)
            {
                return false;
            }
            return (sum / (double)count) < 45.0;
        }
        catch
        {
            return false;
        }
    }

    private void Log(string message)
    {
        try
        {
            File.AppendAllText(_logPath,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }
        catch
        {
        }
    }

    private static Size SizeFor(IslandView view)
    {
        switch (view)
        {
            case IslandView.Idle:
                return new Size(72, 24);
            case IslandView.Expanded:
                return new Size(300, 150);
            case IslandView.TrackChange:
                return new Size(236, 270);
            default:
                return AppSettings.HideCompactProgress
                    ? new Size(72, 32)
                    : new Size(200, 32);
        }
    }

    private void SetView(IslandView view)
    {
        if (_view == view)
        {
            return;
        }

        IslandView oldView = _view;
        _view = view;
        _hoverButton = 0;
        _pressedButton = 0;

        if (view == IslandView.Expanded)
        {
            _catcherTimer.Stop();
            _catcherTimer.Start();
        }
        else
        {
            _catcherTimer.Stop();
            HideClickCatcher();
        }

        Log("View -> " + view);

        StartSizeAnimation(SizeFor(view), view);
        _controlsAlpha = view == IslandView.Expanded ? 0f : 1f;
        _controlsFadeStart = _animStart.AddMilliseconds(280);
        if (view == IslandView.Expanded)
        {
            _marqueeStart = DateTime.UtcNow;
        }
        _transitionFrom = oldView;
        _transitionTo = view;
        _transitionStart = _animStart;
        _transitionActive = oldView == IslandView.Expanded || oldView == IslandView.TrackChange;
        UpdateRegion();
        Invalidate();
    }

    private void StartSizeAnimation(Size target, IslandView view)
    {
        _fromW = Width;
        _fromH = Height;
        _targetW = target.Width;
        _targetH = target.Height;
        _fromRadius = GetRadius();
        _toRadius = RadiusForView(view, target.Height);
        _animStart = DateTime.UtcNow;
        _animating = true;
    }

    private void UiTimerTick(object sender, EventArgs e)
    {
        if (_darkMix != _darkMixTarget)
        {
            float step = 0.12f;
            if (_darkMix < _darkMixTarget)
            {
                _darkMix = Math.Min(_darkMixTarget, _darkMix + step);
            }
            else
            {
                _darkMix = Math.Max(_darkMixTarget, _darkMix - step);
            }
            Invalidate();
            UpdateGlow();
        }

        if (_animating)
        {
            double t = (DateTime.UtcNow - _animStart).TotalMilliseconds / 360.0;
            if (t > 1.0) t = 1.0;
            double eased = EaseInOutCubic(t);
            int w = (int)Math.Round(_fromW + (_targetW - _fromW) * eased);
            int h = (int)Math.Round(_fromH + (_targetH - _fromH) * eased);
            if (w < 1) w = 1;
            if (h < 1) h = 1;
            ApplyBounds(w, h);
            if (t >= 1.0)
            {
                _animating = false;
                _transitionActive = false;
            }
        }

        if (_flipping &&
            (DateTime.UtcNow - _flipStart).TotalMilliseconds >= 520.0)
        {
            _flipping = false;
        }

        if (_view == IslandView.TrackChange)
        {
            Invalidate();
        }

        if (_iconAnimating)
        {
            double t = (DateTime.UtcNow - _iconAnimStart).TotalMilliseconds / 300.0;
            if (t >= 1.0)
            {
                _iconAnimating = false;
                _iconScale = 1f;
                _iconAlpha = 255;
            }
            else if (t < 0.5)
            {
                double k = t / 0.5;
                _iconScale = (float)(0.5 + 0.6 * k);
                _iconAlpha = (int)(255 * k);
            }
            else
            {
                double k = (t - 0.5) / 0.5;
                _iconScale = (float)(1.1 - 0.1 * k);
                _iconAlpha = 255;
            }
            Invalidate();
        }

        if (_view == IslandView.Expanded && _controlsAlpha < 1f)
        {
            double controlsElapsed = (DateTime.UtcNow - _controlsFadeStart).TotalMilliseconds;
            _controlsAlpha = (float)Math.Max(0.0, Math.Min(1.0, controlsElapsed / 180.0));
        }

        if (Visible)
        {
            RenderLayered();
        }
    }

    private void ApplyBounds(int width, int height)
    {
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        int x = area.Left + (area.Width - width) / 2;
        int y = area.Top + 8;
        SetBounds(x, y, width, height);
        UpdateRegion();
        Invalidate();
        RenderLayered();
        UpdateGlow();
    }

    private void UpdateGlow()
    {
        bool show = Visible && AppSettings.ShowBorder && IsHandleCreated;
        if (!show)
        {
            if (_glow != null && _glow.Visible)
            {
                _glow.Hide();
            }
            return;
        }

        if (_glow == null)
        {
            _glow = new GlowForm();
        }

        int margin = GlowForm.GlowMargin;
        Rectangle bounds = new Rectangle(
            Left - margin,
            Top - margin,
            Width + margin * 2,
            Height + margin * 2);
        _glow.SetGlow(bounds, Width, Height, GetRadius(), _darkMix);
        if (!_glow.Visible)
        {
            _glow.Show();
            SetTopmost();
        }
    }

    private void UpdateRegion()
    {
        Region old = Region;
        Region = null;
        if (old != null)
        {
            old.Dispose();
        }
    }

    private void PollTimerTick(object sender, EventArgs e)
    {
        Poll();
    }

    private void Poll()
    {
        try
        {
            SmtcState state = SmtcService.GetState();
            if (state == null || !state.HasSession)
            {
                if (_hasSession)
                {
                    SetIdle();
                }
                return;
            }

            string status = state.Status;
            if (status == "Stopped" || status == "Closed")
            {
                SetIdle();
                return;
            }

            _hasSession = true;
            bool wasPlaying = _playing;
            _playing = status == "Playing";
            if (_playing)
            {
                AudioLoopbackMeter.EnsureStarted();
            }
            else if (wasPlaying)
            {
                AudioLoopbackMeter.Stop();
            }
            if (_seenSession && wasPlaying != _playing)
            {
                _iconAnimating = true;
                _iconAnimStart = DateTime.UtcNow;
                _iconScale = 0.5f;
                _iconAlpha = 0;
            }

            string title = state.Title;
            string artist = state.Artist;
            double duration = state.DurationMs;
            double position = state.PositionMs;
            double rate = state.Rate;
            if (rate <= 0)
            {
                rate = 1.0;
            }

            // Track changes are decided by SMTC media metadata only. Duration and
            // other timeline values move while seeking or buffering, so including
            // them here made a seek look like a new track.
            string key = title + "|" + artist + "|" + state.Album;
            bool changed = key != _trackKey;
            bool first = !_seenSession;

            // The cover and log still follow the metadata immediately, but the
            // card only fires after the new key survives one poll (0.8 s). This
            // absorbs transient title/artist updates while a video is seeking.
            bool cardReady = false;
            if (first)
            {
                _cardKey = key;
                _pendingCardKey = "";
                _pendingCardSince = DateTime.MinValue;
            }
            else if (key != _cardKey)
            {
                if (key == _pendingCardKey)
                {
                    if ((DateTime.UtcNow - _pendingCardSince).TotalSeconds >= CardConfirmSeconds)
                    {
                        cardReady = true;
                        _cardKey = key;
                        _pendingCardKey = "";
                        _pendingCardSince = DateTime.MinValue;
                    }
                }
                else
                {
                    _pendingCardKey = key;
                    _pendingCardSince = DateTime.UtcNow;
                }
            }
            else
            {
                _pendingCardKey = "";
                _pendingCardSince = DateTime.MinValue;
            }

            _trackKey = key;
            _title = title;
            _artist = artist;
            _source = state.Source;
            // The per-session meter is only a fallback: keep it unbound while the
            // loopback spectrum has data (or while paused) to save its COM objects.
            if (_playing && !AudioLoopbackMeter.HasData)
            {
                string meterStatus = AudioSessionMeter.Status;
                AudioSessionMeter.Prepare(state.Source);
                if (AudioSessionMeter.Status != meterStatus && AudioSessionMeter.Status.Length > 0)
                {
                    Log("Audio meter: " + AudioSessionMeter.Status);
                }
            }
            else
            {
                AudioSessionMeter.Release();
            }
            string loopStatus = AudioLoopbackMeter.Status;
            if (loopStatus.Length > 0 && loopStatus != _lastLoopStatus)
            {
                Log("Audio loopback: " + loopStatus);
                _lastLoopStatus = loopStatus;
            }
            _durationMs = duration;
            _rate = rate;
            _canSeek = state.CanSeek;
            if (changed)
            {
                _pendingSeekTargetMs = -1;
            }
            // Keep the optimistic position right after a seek; the player may not have
            // applied it yet. Polling corrects it again once the hold expires.
            double nowMs = _clock.Elapsed.TotalMilliseconds;
            if (changed || DateTime.UtcNow >= _seekHoldUntil)
            {
                if (_pendingSeekTargetMs >= 0 && !changed && DateTime.UtcNow >= _seekHoldUntil)
                {
                    Log("Seek verify target=" + (int)_pendingSeekTargetMs +
                        " actual=" + (int)position + " ms | " + _source);
                    _pendingSeekTargetMs = -1;
                }

                if (!changed && _playing)
                {
                    // Players such as NetEase publish the position in one-second
                    // steps. Keep extrapolating from the current base and take only
                    // part of the new sample's error, so the progress bar keeps
                    // moving instead of jumping once per update.
                    double extrapolated = _basePositionMs + (nowMs - _baseT) * _rate;
                    double error = position - extrapolated;
                    if (Math.Abs(error) > 2000.0)
                    {
                        _basePositionMs = position;
                    }
                    else
                    {
                        _basePositionMs = extrapolated + error * 0.25;
                    }
                    _baseT = nowMs;
                }
                else
                {
                    _basePositionMs = position;
                    _baseT = nowMs;
                }
            }

            if (changed)
            {
                Log("Track: " + title + " / " + artist + " | source=" + state.Source +
                    " | dur=" + (int)duration + "ms | pos=" + (int)position +
                    "ms | canSeek=" + state.CanSeek);
                _marqueeStart = DateTime.UtcNow;
                byte[] cover = SmtcService.GetCover();
                if (cover != null && cover.Length > 0)
                {
                    LoadCover(cover);
                }
                else
                {
                    _cover = null;
                    _accent = Color.FromArgb(91, 129, 204);
                    _waveColor = Color.White;
                }
                Invalidate();
            }

            if (first)
            {
                _seenSession = true;
                SetView(IslandView.Compact);
            }
            else
            {
                DateTime now = DateTime.UtcNow;
                bool cardAllowed = AppSettings.ShowTrackCard && _playing && (now - _lastCardAt).TotalSeconds >= 8.0;
                if (cardReady && cardAllowed && !_inCard)
                {
                    ShowCard();
                }
                else if (_view == IslandView.Idle)
                {
                    SetView(IslandView.Compact);
                }
            }

            Invalidate();

            if (!string.IsNullOrEmpty(state.Error))
            {
                Log("SMTC error: " + state.Error);
            }
        }
        catch (Exception ex)
        {
            Log("Poll error: " + ex);
        }
    }

    private void SetIdle()
    {
        _hasSession = false;
        _seenSession = false;
        _trackKey = "";
        _cardKey = "";
        _pendingCardKey = "";
        _pendingCardSince = DateTime.MinValue;
        _title = "";
        _artist = "";
        _playing = false;
        _iconAnimating = false;
        _iconScale = 1f;
        _iconAlpha = 255;
        _durationMs = 0;
        _basePositionMs = 0;
        _seeking = false;
        _canSeek = false;
        _seekPreviewMs = 0;
        _seekHoldUntil = DateTime.MinValue;
        _lastDragSeekAt = DateTime.MinValue;
        _pendingSeekTargetMs = -1;
        _inCard = false;
        _flipping = false;
        _cardTimer.Stop();
        AudioSessionMeter.Release();
        AudioLoopbackMeter.Stop();
        SetView(IslandView.Idle);
        Invalidate();
    }

    private void LoadCover(byte[] bytes)
    {
        try
        {
            using (MemoryStream memory = new MemoryStream(bytes))
            using (Image source = Image.FromStream(memory))
            {
                Bitmap bitmap = new Bitmap(200, 200);
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, 200, 200);
                }

                if (_oldCover != null)
                {
                    _oldCover.Dispose();
                }
                _oldCover = _cover;
                _cover = bitmap;

                Color accent = ComputeAccent(source);
                if (IsMonochrome(source) || IsNearBlack(source))
                {
                    accent = MonochromeWave;
                    _waveColor = MonochromeWave;
                }
                else
                {
                    _waveColor = Darken(accent, 0.86);
                }
                _accent = accent;
                Log("Cover loaded: " + bytes.Length + " bytes, accent " + ColorTranslator.ToHtml(_accent));
            }
        }
        catch (Exception ex)
        {
            Log("Cover error: " + ex.Message);
            _cover = null;
            _accent = Color.FromArgb(91, 129, 204);
            _waveColor = Color.White;
        }
    }

    private static Color ComputeAccent(Image image)
    {
        try
        {
            using (Bitmap small = new Bitmap(image, 32, 32))
            {
                Dictionary<int, int[]> buckets = new Dictionary<int, int[]>();
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        int max = Math.Max(c.R, Math.Max(c.G, c.B));
                        int min = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (max < 35 || min > 235)
                        {
                            continue;
                        }
                        int key = (c.R / 32) * 64 + (c.G / 32) * 8 + (c.B / 32);
                        if (!buckets.ContainsKey(key))
                        {
                            buckets[key] = new int[4];
                        }
                        int[] bucket = buckets[key];
                        bucket[0] += c.R;
                        bucket[1] += c.G;
                        bucket[2] += c.B;
                        bucket[3]++;
                    }
                }

                int bestScore = -1;
                int[] best = null;
                foreach (KeyValuePair<int, int[]> pair in buckets)
                {
                    int[] bucket = pair.Value;
                    int count = bucket[3];
                    int r = bucket[0] / count;
                    int g = bucket[1] / count;
                    int b = bucket[2] / count;
                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    int saturation = max - min;
                    int score = count * (35 + saturation);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new int[] { r, g, b };
                    }
                }

                if (best == null)
                {
                    return MonochromeWave;
                }

                int rr = best[0];
                int gg = best[1];
                int bb = best[2];
                int maxc = Math.Max(rr, Math.Max(gg, bb));
                int minc = Math.Min(rr, Math.Min(gg, bb));
                if (maxc - minc < 22)
                {
                    return MonochromeWave;
                }

                double average = (rr + gg + bb) / 3.0;
                if (average < 95)
                {
                    int lift = (int)((95 - average) * 0.8);
                    rr = Math.Min(255, rr + lift);
                    gg = Math.Min(255, gg + lift);
                    bb = Math.Min(255, bb + lift);
                }
                if (average > 205)
                {
                    rr = (int)(rr * 0.8);
                    gg = (int)(gg * 0.8);
                    bb = (int)(bb * 0.8);
                }

                return Color.FromArgb(rr, gg, bb);
            }
        }
        catch
        {
            return Color.FromArgb(91, 129, 204);
        }
    }

    private static Color Darken(Color color, double factor)
    {
        return Color.FromArgb(
            (int)Math.Round(color.R * factor),
            (int)Math.Round(color.G * factor),
            (int)Math.Round(color.B * factor));
    }

    private static bool IsNearBlack(Image image)
    {
        try
        {
            using (Bitmap small = new Bitmap(image, 16, 16))
            {
                double total = 0;
                int brightest = 0;
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        total += (c.R + c.G + c.B) / 3.0;
                        int max = Math.Max(c.R, Math.Max(c.G, c.B));
                        if (max > brightest)
                        {
                            brightest = max;
                        }
                    }
                }
                double average = total / 256.0;
                return average < 18.0 && brightest < 45;
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool IsMonochrome(Image image)
    {
        try
        {
            using (Bitmap small = new Bitmap(image, 32, 32))
            {
                double saturation = 0;
                int samples = 0;
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        Color c = small.GetPixel(x, y);
                        int max = Math.Max(c.R, Math.Max(c.G, c.B));
                        int min = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (max < 35 || min > 235)
                        {
                            continue;
                        }
                        saturation += max - min;
                        samples++;
                    }
                }
                if (samples == 0)
                {
                    return true;
                }
                return (saturation / samples) < 10.0;
            }
        }
        catch
        {
            return false;
        }
    }

    private void ShowCard()
    {
        if (_inCard)
        {
            return;
        }
        _inCard = true;
        _cardReturnView = _view == IslandView.Expanded ? IslandView.Expanded : IslandView.Compact;
        _lastCardAt = DateTime.UtcNow;
        _flipStart = DateTime.UtcNow;
        _flipping = true;
        SetView(IslandView.TrackChange);
        _cardTimer.Stop();
        _cardTimer.Start();
        Log("Track card: " + _title + " / " + _artist);
    }

    private void CardTimerTick(object sender, EventArgs e)
    {
        _cardTimer.Stop();
        _inCard = false;
        _flipping = false;
        if (_view == IslandView.TrackChange)
        {
            SetView(_cardReturnView);
        }
    }

    private void WaveTimerTick(object sender, EventArgs e)
    {
        bool waving = _view == IslandView.Compact || _view == IslandView.Expanded;
        if (!_playing)
        {
            if (!waving)
            {
                for (int i = 0; i < 5; i++)
                {
                    _levels[i] = 0.0f;
                }
                return;
            }

            // Let the bars sink after a pause instead of snapping to zero. The
            // per-band auto-gain peaks decay too, so a later resume re-seeds.
            bool changed = false;
            for (int i = 0; i < 5; i++)
            {
                _bandPeak[i] *= 0.94f;
                if (_levels[i] > 0.003f)
                {
                    _levels[i] *= 0.88f;
                    if (_levels[i] < 0.003f)
                    {
                        _levels[i] = 0.0f;
                    }
                    changed = true;
                }
            }
            if (changed)
            {
                Invalidate();
            }
            return;
        }

        double t = _clock.Elapsed.TotalSeconds;
        if (AudioLoopbackMeter.Read(_bands))
        {
            for (int i = 0; i < 5; i++)
            {
                float env = _bands[i];
                float peak = _bandPeak[i] * 0.978f;
                if (env > peak)
                {
                    peak = env;
                }
                _bandPeak[i] = peak;

                float value = 0f;
                if (env > 0.004f && peak > 0.012f)
                {
                    value = (env / peak - 0.30f) / 0.70f;
                    if (value < 0f) value = 0f;
                    if (value > 1f) value = 1f;
                    value = (float)Math.Pow(value, 1.15);
                }

                float target = value * BandTrims[i] * 0.98f;
                float k = target > _levels[i] ? 0.80f : 0.50f;
                _levels[i] = _levels[i] + (target - _levels[i]) * k;
            }
        }
        else
        {
            float peak = AudioSessionMeter.Read();
            if (peak >= 0f)
            {
                float amp = PeakToLevel(peak);
                for (int i = 0; i < 5; i++)
                {
                    double wobble = 0.70 + 0.30 * Math.Abs(Math.Sin(
                        2.0 * Math.PI * (0.65 + i * 0.22) * t + i * 1.37));
                    float target = (float)(amp * WaveWeights[i] * wobble);
                    if (target > 1f) target = 1f;
                    float k = target > _levels[i] ? 0.72f : WaveReleases[i];
                    _levels[i] = _levels[i] + (target - _levels[i]) * k;
                }
            }
            else
            {
                for (int i = 0; i < 5; i++)
                {
                    double phase = i * 0.9;
                    double level = 0.14
                        + 0.30 * Math.Abs(Math.Sin(2.0 * Math.PI * 0.55 * t + phase))
                        + 0.22 * Math.Abs(Math.Sin(2.0 * Math.PI * 1.35 * t + phase * 1.7))
                        + 0.14 * Math.Abs(Math.Sin(2.0 * Math.PI * 2.7 * t + i));
                    if (level < 0.10) level = 0.10;
                    if (level > 1.0) level = 1.0;
                    _levels[i] = _levels[i] + ((float)level - _levels[i]) * 0.25f;
                }
            }
        }

        if (waving)
        {
            Invalidate();
        }
    }

    // Map a linear peak to the visual range on a dB scale. The -30 dB floor and
    // the contrast curve exaggerate the swing between quiet and loud passages.
    private static float PeakToLevel(float peak)
    {
        if (peak <= 0.00001f)
        {
            return 0f;
        }
        double db = 20.0 * Math.Log10(peak);
        double level = (db + 30.0) / 30.0;
        if (level < 0.0)
        {
            level = 0.0;
        }
        if (level > 1.0)
        {
            level = 1.0;
        }
        return (float)(Math.Pow(level, 1.25) * 0.98);
    }

    private void ProgressTimerTick(object sender, EventArgs e)
    {
        if (_view == IslandView.Compact || _view == IslandView.Expanded)
        {
            Invalidate();
        }
    }

    private double CurrentPosition()
    {
        double position = _basePositionMs;
        if (_playing)
        {
            position += (_clock.Elapsed.TotalMilliseconds - _baseT) * _rate;
        }
        if (_durationMs > 0 && position > _durationMs)
        {
            position = _durationMs;
        }
        if (position < 0)
        {
            position = 0;
        }
        return position;
    }

    private bool TryGetProgressBar(out Rectangle bounds)
    {
        // Only the expanded control page is interactive; the compact bar is display-only.
        bounds = Rectangle.Empty;
        if (_view != IslandView.Expanded)
        {
            return false;
        }
        int progressW = Width - 50 - 56;
        if (progressW <= 0)
        {
            return false;
        }
        bounds = new Rectangle(50, 79 - 6, progressW, 14);
        return true;
    }

    private double SeekPositionFromX(Rectangle bar, int x)
    {
        double ratio = (x - bar.X) / (double)Math.Max(1, bar.Width);
        if (ratio < 0.0) ratio = 0.0;
        if (ratio > 1.0) ratio = 1.0;
        return ratio * _durationMs;
    }

    private int HitButton(Point point)
    {
        if (_view != IslandView.Expanded)
        {
            return 0;
        }
        int center = Width / 2;
        int buttonY = 94;
        if (new Rectangle(center - 72, buttonY, 44, 44).Contains(point))
        {
            return 1;
        }
        if (new Rectangle(center - 22, buttonY, 44, 44).Contains(point))
        {
            return 2;
        }
        if (new Rectangle(center + 28, buttonY, 44, 44).Contains(point))
        {
            return 3;
        }
        return 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_seeking)
        {
            Rectangle bar;
            if (TryGetProgressBar(out bar))
            {
                _seekPreviewMs = SeekPositionFromX(bar, e.X);
                if (_canSeek &&
                    (DateTime.UtcNow - _lastDragSeekAt).TotalMilliseconds >= 180)
                {
                    _lastDragSeekAt = DateTime.UtcNow;
                    if (SmtcService.Seek(_seekPreviewMs))
                    {
                        _basePositionMs = _seekPreviewMs;
                        _baseT = _clock.Elapsed.TotalMilliseconds;
                        _seekHoldUntil = DateTime.UtcNow.AddMilliseconds(600);
                    }
                }
                Invalidate();
            }
            return;
        }
        int hit = HitButton(e.Location);
        if (hit != _hoverButton)
        {
            _hoverButton = hit;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            Rectangle bar;
            if (TryGetProgressBar(out bar) && bar.Contains(e.Location))
            {
                if (_durationMs > 0 && _canSeek)
                {
                    _seeking = true;
                    _seekPreviewMs = SeekPositionFromX(bar, e.X);
                    _pressedButton = 0;
                    _lastDragSeekAt = DateTime.MinValue;
                    Capture = true;
                    Invalidate();
                }
                else
                {
                    // This player does not expose a timeline / position control:
                    // keep the click from collapsing the page.
                    _blockClick = true;
                }
                return;
            }
            int hit = HitButton(e.Location);
            if (hit != 0)
            {
                _pressedButton = hit;
                Invalidate();
            }
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverButton = 0;
        _pressedButton = 0;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (e.Button == MouseButtons.Right)
        {
            if (_view == IslandView.Compact || _view == IslandView.Expanded)
            {
                ShowCard();
            }
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        if (_blockClick)
        {
            _blockClick = false;
            _pressedButton = 0;
            return;
        }

        if (_seeking)
        {
            _seeking = false;
            Capture = false;
            Rectangle bar;
            if (TryGetProgressBar(out bar))
            {
                double target = SeekPositionFromX(bar, e.X);
                _seekPreviewMs = target;
                if (SmtcService.Seek(target))
                {
                    _basePositionMs = target;
                    _baseT = _clock.Elapsed.TotalMilliseconds;
                    _seekHoldUntil = DateTime.UtcNow.AddMilliseconds(600);
                    _pendingSeekTargetMs = target;
                    Log("Seek -> " + (int)target + " ms | " + _source);
                }
                else
                {
                    Log("Seek -> " + (int)target + " ms failed | " + _source);
                }
                _lastDragSeekAt = DateTime.MinValue;
            }
            Poll();
            Invalidate();
            return;
        }

        if (_view == IslandView.Expanded)
        {
            int hit = HitButton(e.Location);
            _pressedButton = 0;
            if (hit == 2)
            {
                SmtcService.Toggle();
                Poll();
                Invalidate();
                return;
            }
            if (hit == 1)
            {
                SmtcService.Previous();
                Poll();
                Invalidate();
                return;
            }
            if (hit == 3)
            {
                SmtcService.Next();
                Poll();
                Invalidate();
                return;
            }

            SetView(IslandView.Compact);
            return;
        }

        if (_view == IslandView.TrackChange)
        {
            _cardTimer.Stop();
            _inCard = false;
            _flipping = false;
            SetView(IslandView.Expanded);
            return;
        }

        if (_view == IslandView.Compact)
        {
            SetView(IslandView.Expanded);
        }
    }

    private static float RadiusForView(IslandView view, int height)
    {
        float radius = height / 2.0f;
        if (view == IslandView.Expanded)
        {
            radius = 26.0f;
        }
        else if (view == IslandView.TrackChange)
        {
            radius = 24.0f;
        }
        if (radius > height / 2.0f)
        {
            radius = height / 2.0f;
        }
        return radius;
    }

    private static double EaseInOutCubic(double t)
    {
        if (t < 0.0) t = 0.0;
        if (t > 1.0) t = 1.0;
        return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;
    }

    private float GetRadius()
    {
        if (_animating)
        {
            if (_transitionActive &&
                _transitionFrom == IslandView.Expanded &&
                _transitionTo == IslandView.Compact)
            {
                // Keep the corner radius proportional to the shrinking height
                // while the island is still large, then blend to the capsule
                // radius over the last 28 px. This makes it shrink directly as a
                // rounded rectangle and turn into a capsule at the end, instead
                // of becoming a large capsule first and then shrinking.
                float height = Height;
                if (height < 1f) height = 1f;
                float proportional = 26f * (height / 150f);
                float k = (60f - height) / 28f;
                if (k < 0f) k = 0f;
                if (k > 1f) k = 1f;
                k = k * k * (3f - 2f * k);
                return proportional + (16f - proportional) * k;
            }

            double t = (DateTime.UtcNow - _animStart).TotalMilliseconds / 360.0;
            double eased = EaseInOutCubic(t);
            return _fromRadius + (_toRadius - _fromRadius) * (float)eased;
        }
        return RadiusForView(_view, Height);
    }

    private void EnsureSurface()
    {
        int w = Math.Max(Width, 360);
        int h = Math.Max(Height, 300);
        if (_surface != null && _surface.Width >= w && _surface.Height >= h)
        {
            return;
        }
        if (_surface != null)
        {
            _surface.Dispose();
        }
        _surface = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    }

    private void UpdateLayeredSurface()
    {
        if (!IsHandleCreated || _surface == null || Width <= 0 || Height <= 0)
        {
            return;
        }
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = _surface.GetHbitmap(Color.FromArgb(0));
        IntPtr oldBitmap = SelectObject(memDc, hBitmap);

        SIZE size = new SIZE();
        size.cx = Width;
        size.cy = Height;
        POINT src = new POINT();
        src.X = 0;
        src.Y = 0;
        POINT dst = new POINT();
        dst.X = Left;
        dst.Y = Top;
        BLENDFUNCTION blend = new BLENDFUNCTION();
        blend.BlendOp = 0;
        blend.BlendFlags = 0;
        blend.SourceConstantAlpha = 255;
        blend.AlphaFormat = 1;

        UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);

        SelectObject(memDc, oldBitmap);
        DeleteObject(hBitmap);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        RenderLayered();
    }

    private void RenderLayered()
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }
        EnsureSurface();
        using (Graphics g = Graphics.FromImage(_surface))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);

            using (GraphicsPath path = RoundedPath(new RectangleF(0, 0, Width, Height), GetRadius()))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(10, 10, 10)))
            {
                g.FillPath(brush, path);
            }

            // Collapsing from the control page: draw one cover that shrinks and
            // moves in step with the window, instead of letting the large cover
            // get clipped and then snapping to the small compact cover.
            bool morphCover = _transitionActive && _animating &&
                _transitionFrom == IslandView.Expanded &&
                _transitionTo == IslandView.Compact;
            if (morphCover)
            {
                _suppressCover = true;
            }
            try
            {
                if (_transitionActive && _animating)
                {
                    double p = (DateTime.UtcNow - _transitionStart).TotalMilliseconds / 360.0;
                    if (p < 0.0) p = 0.0;
                    if (p > 1.0) p = 1.0;

                    if (p < 0.30)
                    {
                        DrawViewContent(g, _transitionFrom);
                        float fade = (float)Math.Min(1.0, p / 0.22);
                        FillContentFade(g, fade);
                    }
                    else if (p > 0.70)
                    {
                        DrawViewContent(g, _transitionTo);
                        float fade = (float)Math.Max(0.0, 1.0 - (p - 0.70) / 0.30);
                        FillContentFade(g, fade);
                    }
                }
                else
                {
                    DrawViewContent(g, _view);
                }
            }
            finally
            {
                _suppressCover = false;
            }

            if (morphCover)
            {
                DrawCollapseCover(g);
            }

            DrawHairline(g);
        }
        UpdateLayeredSurface();
    }

    private void DrawViewContent(Graphics g, IslandView view)
    {
        if (view == IslandView.Compact)
        {
            DrawCompact(g);
        }
        else if (view == IslandView.Expanded)
        {
            DrawExpanded(g);
        }
        else if (view == IslandView.TrackChange)
        {
            DrawCard(g);
        }
    }

    private void DrawCollapseCover(Graphics g)
    {
        double t = (DateTime.UtcNow - _animStart).TotalMilliseconds / 360.0;
        if (t < 0.0) t = 0.0;
        if (t > 1.0) t = 1.0;
        float eased = (float)EaseInOutCubic(t);
        float x = 20f + (9f - 20f) * eased;
        float y = 12f + (5f - 12f) * eased;
        float size = 52f + (22f - 52f) * eased;
        float radius = 10f + (5.5f - 10f) * eased;
        DrawCover(g, new Rectangle(
            (int)Math.Round(x),
            (int)Math.Round(y),
            (int)Math.Round(size),
            (int)Math.Round(size)), radius, null);
    }

    private void FillContentFade(Graphics g, float fade)
    {
        if (fade <= 0.0f)
        {
            return;
        }
        int alpha = (int)(255 * Math.Min(1.0f, fade));
        if (alpha <= 0)
        {
            return;
        }
        using (GraphicsPath path = RoundedPath(new RectangleF(0, 0, Width, Height), GetRadius()))
        using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 10, 10, 10)))
        {
            g.FillPath(brush, path);
        }
    }

    private void DrawHairline(Graphics g)
    {
        if (!AppSettings.ShowBorder)
        {
            return;
        }
        if (Width < 4 || Height < 4)
        {
            return;
        }
        float radius = GetRadius();
        using (GraphicsPath path = RoundedPath(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Math.Max(0f, radius - 0.5f)))
        {
            int whiteAlpha = (int)Math.Round(60 * _darkMix);
            if (whiteAlpha > 0)
            {
                using (Pen pen = new Pen(Color.FromArgb(whiteAlpha, 190, 196, 208), 1f))
                {
                    g.DrawPath(pen, path);
                }
            }
        }
        int innerAlpha = (int)Math.Round(18 * _darkMix);
        if (innerAlpha > 0)
        {
            using (GraphicsPath inner = RoundedPath(new RectangleF(1.5f, 1.5f, Width - 3, Height - 3), Math.Max(0f, radius - 1.5f)))
            using (Pen pen = new Pen(Color.FromArgb(innerAlpha, 220, 226, 238), 2f))
            {
                g.DrawPath(pen, inner);
            }
        }
    }

    private void DrawCompact(Graphics g)
    {
        int w = Width;
        int h = Height;
        DrawCover(g, new Rectangle(9, 5, 22, 22), 5.5f, null);

        if (!AppSettings.HideCompactProgress)
        {
            int progressX = 40;
            int progressY = h / 2 - 1;
            int progressW = w - progressX - 8 - 20 - 8;
            DrawProgress(g, progressX, progressY, progressW, 2, false);
        }

        DrawWave(g, new Rectangle(w - 28, h / 2 - 7, 20, 14));
    }

    private void DrawExpanded(Graphics g)
    {
        int w = Width;

        int timeLeft = 20;
        int progressX = 56;
        int progressW = w - progressX - 56;
        int progressRight = progressX + progressW;
        int remainingX = progressRight + 7;

        double position = _seeking ? _seekPreviewMs : CurrentPosition();
        double duration = _durationMs;
        string elapsed = "--:--";
        string remaining = duration > 0 ? "" : "--:--";
        if (duration > 0)
        {
            elapsed = FormatTime(position);
            remaining = "-" + FormatTime(Math.Max(0, duration - position));
        }

        float remainingWidth = 0f;
        try
        {
            remainingWidth = g.MeasureString(remaining, _timeFont).Width;
        }
        catch
        {
        }
        int waveLeft = remainingX + (int)Math.Round((remainingWidth - 20f) / 2f);
        if (waveLeft < remainingX) waveLeft = remainingX;
        if (waveLeft > w - 24) waveLeft = w - 24;
        int titleX = 84;
        int titleW = Math.Max(40, waveLeft - 4 - titleX);

        DrawCover(g, new Rectangle(20, 12, 52, 52), 10, null);
        bool hasTitle = !string.IsNullOrEmpty(_title);
        bool hasArtist = !string.IsNullOrEmpty(_artist);
        if (hasTitle && hasArtist)
        {
            DrawScrollingText(g, _title, _titleFont, Color.White,
                new RectangleF(titleX, 19, titleW, 18));
            DrawScrollingText(g, _artist, _artistFont, Color.FromArgb(141, 140, 146),
                new RectangleF(titleX, 39, titleW, 18));
        }
        else if (hasTitle)
        {
            DrawScrollingText(g, _title, _titleFont, Color.White,
                new RectangleF(titleX, 29, titleW, 18));
        }
        else if (hasArtist)
        {
            DrawScrollingText(g, _artist, _artistFont, Color.FromArgb(141, 140, 146),
                new RectangleF(titleX, 29, titleW, 18));
        }
        // Center the waveform over the remaining-time label below it.
        DrawWave(g, new Rectangle(waveLeft, 31, 20, 14));

        DrawText(g, elapsed, _timeFont, Color.FromArgb(141, 140, 146),
            new RectangleF(timeLeft, 72, 32, 16), false);
        DrawText(g, remaining, _timeFont, Color.FromArgb(141, 140, 146),
            new RectangleF(remainingX, 72, w - progressRight - 9, 16), false);

        DrawProgress(g, progressX, 77, progressW, 6, true);

        int center = w / 2;
        int buttonY = 94;
        Rectangle prevRect = new Rectangle(center - 72, buttonY, 44, 44);
        Rectangle playRect = new Rectangle(center - 22, buttonY, 44, 44);
        Rectangle nextRect = new Rectangle(center + 28, buttonY, 44, 44);

        DrawButtonHover(g, prevRect, 1);
        DrawButtonHover(g, playRect, 2);
        DrawButtonHover(g, nextRect, 3);

        DrawPrevButton(g, prevRect);
        if (_playing)
        {
            DrawPauseButton(g, playRect);
        }
        else
        {
            DrawPlayButton(g, playRect);
        }
        DrawNextButton(g, nextRect);
    }

    private void DrawCard(Graphics g)
    {
        int w = Width;
        int coverSize = 160;
        int coverX = (w - coverSize) / 2;
        int coverY = 14;

        double p = 1.0;
        if (_flipping)
        {
            p = (DateTime.UtcNow - _flipStart).TotalMilliseconds / 520.0;
            if (p > 1.0) p = 1.0;
        }
        float scaleX = (float)Math.Abs(Math.Cos(p * Math.PI));
        if (scaleX < 0.02f) scaleX = 0.02f;
        Image image = p < 0.5 ? _oldCover : _cover;

        GraphicsState state = g.Save();
        g.TranslateTransform(w / 2.0f, coverY + coverSize / 2.0f);
        g.ScaleTransform(scaleX, 1.0f);
        g.TranslateTransform(-w / 2.0f, -(coverY + coverSize / 2.0f));
        DrawCover(g, new Rectangle(coverX, coverY, coverSize, coverSize), 14, image);
        int shadeAlpha = (int)(90.0 * Math.Sin(p * Math.PI));
        if (shadeAlpha > 0)
        {
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(shadeAlpha, 0, 0, 0)))
            using (GraphicsPath shadePath = RoundedPath(new RectangleF(coverX, coverY, coverSize, coverSize), 14))
            {
                g.FillPath(shade, shadePath);
            }
        }
        g.Restore(state);

        int alpha = p >= 0.5 ? 255 : 80;
        float cardTitleY = string.IsNullOrEmpty(_artist) ? 210f : 198f;
        DrawText(g, _title, _cardTitleFont, Color.FromArgb(alpha, 255, 255, 255),
            new RectangleF(14, cardTitleY, w - 28, 24), true);
        if (!string.IsNullOrEmpty(_artist))
        {
            DrawText(g, _artist, _cardArtistFont, Color.FromArgb(alpha, 141, 140, 146),
                new RectangleF(14, 224, w - 28, 18), true);
        }
    }

    private void DrawProgress(Graphics g, int x, int y, int width, int height, bool rounded)
    {
        if (width <= 0)
        {
            return;
        }

        RectangleF bounds = new RectangleF(x, y, width, height);
        GraphicsPath trackPath = rounded && height >= 2
            ? RoundedPath(bounds, height / 2.0f)
            : null;
        try
        {
            using (SolidBrush track = new SolidBrush(Color.FromArgb(44, 44, 46)))
            {
                if (trackPath != null)
                {
                    g.FillPath(track, trackPath);
                }
                else
                {
                    g.FillRectangle(track, x, y, width, height);
                }
            }

            GraphicsState clipState = null;
            if (trackPath != null)
            {
                clipState = g.Save();
                g.SetClip(trackPath, CombineMode.Intersect);
            }
            try
            {
                if (_durationMs > 0)
                {
                    double position = _seeking ? _seekPreviewMs : CurrentPosition();
                    double ratio = position / _durationMs;
                    if (ratio < 0) ratio = 0;
                    if (ratio > 1) ratio = 1;
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(255, 229, 229, 234)))
                    {
                        // Fractional width + anti-aliasing keeps the leading edge
                        // moving smoothly instead of stepping one pixel at a time.
                        float fillWidth = (float)(width * ratio);
                        if (fillWidth > 0f)
                        {
                            g.FillRectangle(fill, x, y, fillWidth, height);
                        }
                    }
                    return;
                }

                if (!_playing)
                {
                    return;
                }

                // The player exposes no duration (for example NetEase Cloud Music): show an
                // indeterminate low-alpha segment sliding back and forth.
                double raw = (DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond) % 2.4 / 2.4;
                double phase = raw < 0.5 ? raw * 2.0 : (1.0 - raw) * 2.0;
                int segmentWidth = Math.Max(24, width / 4);
                int travel = width + segmentWidth;
                int segmentX = x + (int)(phase * travel) - segmentWidth;
                int left = Math.Max(x, segmentX);
                int right = Math.Min(x + width, segmentX + segmentWidth);
                if (right > left)
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(110, 229, 229, 234)))
                    {
                        g.FillRectangle(fill, left, y, right - left, height);
                    }
                }
            }
            finally
            {
                if (clipState != null)
                {
                    g.Restore(clipState);
                }
            }
        }
        finally
        {
            if (trackPath != null)
            {
                trackPath.Dispose();
            }
        }
    }

    private void DrawWave(Graphics g, Rectangle bounds)
    {
        float centerY = bounds.Y + bounds.Height / 2.0f;
        float step = bounds.Width / 5.0f;
        float maxHeight = Math.Max(2.0f, bounds.Height - 2.0f);
        for (int i = 0; i < 5; i++)
        {
            float x = bounds.X + step * (i + 0.5f);
            float level = _levels[i];
            float barHeight = 3.0f + level * maxHeight;
            using (Pen pen = new Pen(_waveColor, 2.0f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x, centerY - barHeight / 2.0f, x, centerY + barHeight / 2.0f);
            }
        }
    }

    private static Image LoadCoverPlaceholder()
    {
        try
        {
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("DynamicPlayer.CoverPlaceholder.png"))
            {
                if (stream != null)
                {
                    using (Image image = Image.FromStream(stream))
                    {
                        return new Bitmap(image);
                    }
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private void DrawCover(Graphics g, Rectangle bounds, float radius, Image overrideImage)
    {
        if (_suppressCover)
        {
            return;
        }

        Image image = overrideImage;
        if (image == null)
        {
            image = _cover;
        }

        using (GraphicsPath path = RoundedPath(bounds, radius))
        {
            if (image != null)
            {
                // Fill the rounded path with a pre-scaled texture instead of clipping a
                // DrawImage call. GDI+ clips are aliased; FillPath is anti-aliased, so
                // the cover edges and corners stay smooth.
                using (Bitmap scaled = new Bitmap(bounds.Width, bounds.Height,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (Graphics scaledGraphics = Graphics.FromImage(scaled))
                    {
                        scaledGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        scaledGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        scaledGraphics.DrawImage(image, new Rectangle(0, 0, bounds.Width, bounds.Height));
                    }
                    using (TextureBrush brush = new TextureBrush(scaled, WrapMode.Clamp))
                    {
                        brush.TranslateTransform(bounds.X, bounds.Y);
                        g.FillPath(brush, path);
                    }
                }
            }
            else
            {
                using (SolidBrush background = new SolidBrush(Color.Black))
                {
                    g.FillPath(background, path);
                }
                if (_coverPlaceholder != null)
                {
                    float iconSize = Math.Min(bounds.Width, bounds.Height) * 0.62f;
                    RectangleF iconBounds = new RectangleF(
                        bounds.X + (bounds.Width - iconSize) / 2f,
                        bounds.Y + (bounds.Height - iconSize) / 2f,
                        iconSize, iconSize);
                    InterpolationMode previousInterpolation = g.InterpolationMode;
                    PixelOffsetMode previousOffset = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(_coverPlaceholder, iconBounds);
                    g.InterpolationMode = previousInterpolation;
                    g.PixelOffsetMode = previousOffset;
                }
            }
        }
    }

    private void DrawText(Graphics g, string text, Font font, Color color, RectangleF bounds, bool centered)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        using (SolidBrush brush = new SolidBrush(color))
        using (StringFormat format = new StringFormat())
        {
            format.Trimming = StringTrimming.EllipsisCharacter;
            format.FormatFlags = StringFormatFlags.NoWrap;
            format.Alignment = centered ? StringAlignment.Center : StringAlignment.Near;
            format.LineAlignment = StringAlignment.Center;
            g.DrawString(text, font, brush, bounds, format);
        }
    }

    private void DrawScrollingText(Graphics g, string text, Font font, Color color, RectangleF bounds)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        float textWidth = g.MeasureString(text, font).Width;
        if (textWidth <= bounds.Width)
        {
            DrawText(g, text, font, color, bounds, false);
            return;
        }

        const float gap = 36f;
        const double holdSeconds = 1.2;
        const double speed = 30.0;
        double travel = textWidth + gap;
        double cycle = holdSeconds + travel / speed;
        double phase = (DateTime.UtcNow - _marqueeStart).TotalSeconds % cycle;
        if (phase < 0.0)
        {
            phase += cycle;
        }
        double offset = phase < holdSeconds ? 0.0 : Math.Min(travel, (phase - holdSeconds) * speed);

        GraphicsState state = g.Save();
        g.SetClip(bounds);
        using (SolidBrush brush = new SolidBrush(color))
        using (StringFormat format = new StringFormat())
        {
            format.Trimming = StringTrimming.None;
            format.FormatFlags = StringFormatFlags.NoWrap;
            format.Alignment = StringAlignment.Near;
            format.LineAlignment = StringAlignment.Center;
            RectangleF first = new RectangleF(bounds.X - (float)offset, bounds.Y, textWidth + 2f, bounds.Height);
            g.DrawString(text, font, brush, first, format);
            RectangleF second = new RectangleF(first.X + textWidth + gap, bounds.Y, textWidth + 2f, bounds.Height);
            g.DrawString(text, font, brush, second, format);
        }
        g.Restore(state);
    }

    private void DrawTextRight(Graphics g, string text, Font font, Color color, RectangleF bounds)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        using (SolidBrush brush = new SolidBrush(color))
        using (StringFormat format = new StringFormat())
        {
            format.Alignment = StringAlignment.Far;
            format.LineAlignment = StringAlignment.Center;
            g.DrawString(text, font, brush, bounds, format);
        }
    }

    private void DrawButtonHover(Graphics g, Rectangle bounds, int id)
    {
        if (_hoverButton != id && _pressedButton != id)
        {
            return;
        }
        int alpha = (int)((_pressedButton == id ? 30 : 16) * _controlsAlpha);
        if (alpha <= 0)
        {
            return;
        }
        using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
        {
            g.FillEllipse(brush, bounds);
        }
    }

    private void DrawPlayButton(Graphics g, Rectangle bounds)
    {
        float cx = bounds.X + bounds.Width / 2.0f + 3.0f;
        float cy = bounds.Y + bounds.Height / 2.0f;
        GraphicsState state = g.Save();
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(_iconScale, _iconScale);
        g.TranslateTransform(-cx, -cy);
        PointF[] points = new PointF[]
        {
            new PointF(cx - 11, cy - 11),
            new PointF(cx + 11, cy),
            new PointF(cx - 11, cy + 11)
        };
        using (SolidBrush brush = new SolidBrush(Color.FromArgb((int)(_iconAlpha * _controlsAlpha), 255, 255, 255)))
        using (GraphicsPath path = RoundedTrianglePath(points, 3.4f))
        {
            g.FillPath(brush, path);
        }
        g.Restore(state);
    }

    private void DrawPauseButton(Graphics g, Rectangle bounds)
    {
        float cx = bounds.X + bounds.Width / 2.0f;
        float cy = bounds.Y + bounds.Height / 2.0f;
        GraphicsState state = g.Save();
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(_iconScale, _iconScale);
        g.TranslateTransform(-cx, -cy);
        using (SolidBrush brush = new SolidBrush(Color.FromArgb((int)(_iconAlpha * _controlsAlpha), 255, 255, 255)))
        using (GraphicsPath left = RoundedPath(new RectangleF(cx - 12, cy - 11, 9, 22), 2.5f))
        using (GraphicsPath right = RoundedPath(new RectangleF(cx + 3, cy - 11, 9, 22), 2.5f))
        {
            g.FillPath(brush, left);
            g.FillPath(brush, right);
        }
        g.Restore(state);
    }

    private void DrawPrevButton(Graphics g, Rectangle bounds)
    {
        float cx = bounds.X + bounds.Width / 2.0f;
        float cy = bounds.Y + bounds.Height / 2.0f;
        int alpha = (int)(255 * _controlsAlpha);
        using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
        using (GraphicsPath first = RoundedTrianglePath(new PointF[]
        {
            new PointF(cx - 12, cy),
            new PointF(cx - 1, cy - 9),
            new PointF(cx - 1, cy + 9)
        }, 2.2f))
        using (GraphicsPath second = RoundedTrianglePath(new PointF[]
        {
            new PointF(cx + 1, cy),
            new PointF(cx + 12, cy - 9),
            new PointF(cx + 12, cy + 9)
        }, 2.2f))
        {
            g.FillPath(brush, first);
            g.FillPath(brush, second);
        }
    }

    private void DrawNextButton(Graphics g, Rectangle bounds)
    {
        float cx = bounds.X + bounds.Width / 2.0f;
        float cy = bounds.Y + bounds.Height / 2.0f;
        int alpha = (int)(255 * _controlsAlpha);
        using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
        using (GraphicsPath first = RoundedTrianglePath(new PointF[]
        {
            new PointF(cx - 12, cy - 9),
            new PointF(cx - 1, cy),
            new PointF(cx - 12, cy + 9)
        }, 2.2f))
        using (GraphicsPath second = RoundedTrianglePath(new PointF[]
        {
            new PointF(cx + 1, cy - 9),
            new PointF(cx + 12, cy),
            new PointF(cx + 1, cy + 9)
        }, 2.2f))
        {
            g.FillPath(brush, first);
            g.FillPath(brush, second);
        }
    }

    private static string FormatTime(double milliseconds)
    {
        if (milliseconds < 0) milliseconds = 0;
        TimeSpan span = TimeSpan.FromMilliseconds(milliseconds);
        if (span.TotalHours >= 1)
        {
            return string.Format("{0}:{1:00}:{2:00}", (int)span.TotalHours, span.Minutes, span.Seconds);
        }
        return string.Format("{0}:{1:00}", (int)Math.Floor(span.TotalMinutes), span.Seconds);
    }

    private static PointF MoveToward(PointF from, PointF to, float distance)
    {
        float dx = to.X - from.X;
        float dy = to.Y - from.Y;
        float length = (float)Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001f)
        {
            return from;
        }
        return new PointF(from.X + dx / length * distance, from.Y + dy / length * distance);
    }

    private static void AddRoundedTriangleCorner(GraphicsPath path, PointF start, PointF corner, PointF end)
    {
        PointF c1 = new PointF(start.X + (corner.X - start.X) * 2f / 3f,
                               start.Y + (corner.Y - start.Y) * 2f / 3f);
        PointF c2 = new PointF(end.X + (corner.X - end.X) * 2f / 3f,
                               end.Y + (corner.Y - end.Y) * 2f / 3f);
        path.AddBezier(start, c1, c2, end);
    }

    private static GraphicsPath RoundedTrianglePath(PointF[] points, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        PointF[] inner = new PointF[3];
        PointF[] outer = new PointF[3];
        for (int i = 0; i < 3; i++)
        {
            PointF current = points[i];
            PointF previous = points[(i + 2) % 3];
            PointF next = points[(i + 1) % 3];
            inner[i] = MoveToward(current, previous, radius);
            outer[i] = MoveToward(current, next, radius);
        }
        path.AddLine(outer[0], inner[1]);
        AddRoundedTriangleCorner(path, inner[1], points[1], outer[1]);
        path.AddLine(outer[1], inner[2]);
        AddRoundedTriangleCorner(path, inner[2], points[2], outer[2]);
        path.AddLine(outer[2], inner[0]);
        AddRoundedTriangleCorner(path, inner[0], points[0], outer[0]);
        path.CloseFigure();
        return path;
    }

    private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        if (radius <= 0.1f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        float diameter = radius * 2.0f;
        if (diameter > bounds.Width) diameter = bounds.Width;
        if (diameter > bounds.Height) diameter = bounds.Height;
        RectangleF arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);

        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class GlowForm : Form
    {
        public const int GlowMargin = 6;
        public const int WhiteGlowMargin = 4;
        private Bitmap _surface;

        public GlowForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000   // WS_EX_LAYERED
                            | 0x00000020   // WS_EX_TRANSPARENT
                            | 0x08000000   // WS_EX_NOACTIVATE
                            | 0x00000080;  // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        public void SetGlow(Rectangle bounds, int pillWidth, int pillHeight, float radius, float darkMix)
        {
            Bounds = bounds;
            int width = bounds.Width;
            int height = bounds.Height;
            if (_surface == null || _surface.Width != width || _surface.Height != height)
            {
                if (_surface != null)
                {
                    _surface.Dispose();
                }
                _surface = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }

            using (Graphics g = Graphics.FromImage(_surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float whiteMax = 12f * darkMix;
                float blackMax = 38f * (1f - darkMix);
                for (int i = 1; i <= WhiteGlowMargin; i++)
                {
                    double t = (i - 1) / (double)Math.Max(1, WhiteGlowMargin - 1);
                    int alpha = (int)(whiteMax * (1.0 - t) * (1.0 - t));
                    if (alpha <= 0)
                    {
                        continue;
                    }
                    RectangleF rect = new RectangleF(
                        GlowMargin - i,
                        GlowMargin - i,
                        pillWidth + i * 2,
                        pillHeight + i * 2);
                    using (GraphicsPath path = IslandForm.RoundedPath(rect, radius + i))
                    using (Pen pen = new Pen(Color.FromArgb(alpha, 205, 212, 226), 1.4f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
                for (int i = 1; i <= GlowMargin; i++)
                {
                    double t = (i - 1) / (double)Math.Max(1, GlowMargin - 1);
                    int alpha = (int)(blackMax * (1.0 - t) * (1.0 - t));
                    if (alpha <= 0)
                    {
                        continue;
                    }
                    RectangleF rect = new RectangleF(
                        GlowMargin - i,
                        GlowMargin - i,
                        pillWidth + i * 2,
                        pillHeight + i * 2);
                    using (GraphicsPath path = IslandForm.RoundedPath(rect, radius + i))
                    using (Pen pen = new Pen(Color.FromArgb(alpha, 0, 0, 0), 1.4f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            IntPtr screenDc = IslandForm.GetDC(IntPtr.Zero);
            IntPtr memDc = IslandForm.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = _surface.GetHbitmap(Color.FromArgb(0));
            IntPtr oldBitmap = IslandForm.SelectObject(memDc, hBitmap);
            IslandForm.SIZE size = new IslandForm.SIZE();
            size.cx = width;
            size.cy = height;
            IslandForm.POINT src = new IslandForm.POINT();
            IslandForm.POINT dst = new IslandForm.POINT();
            dst.X = Left;
            dst.Y = Top;
            IslandForm.BLENDFUNCTION blend = new IslandForm.BLENDFUNCTION();
            blend.BlendOp = 0;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = 1;
            IslandForm.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size,
                memDc, ref src, 0, ref blend, 2);
            IslandForm.SelectObject(memDc, oldBitmap);
            IslandForm.DeleteObject(hBitmap);
            IslandForm.DeleteDC(memDc);
            IslandForm.ReleaseDC(IntPtr.Zero, screenDc);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _surface != null)
            {
                _surface.Dispose();
                _surface = null;
            }
            base.Dispose(disposing);
        }
    }
}

internal sealed class ClickCatcher : Form
{
    public DateTime ArmedAt = DateTime.MinValue;

    public ClickCatcher()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.Black;
        Opacity = 0.01;
        Bounds = SystemInformation.WorkingArea;
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080;
            return cp;
        }
    }
}

internal static class AppSettings
{
    private const string SettingsPath = @"Software\DynamicPlayer";
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "DynamicPlayer";

    public static bool ShowTrackCard = true;
    public static bool ShowBorder = true;
    public static bool HideCompactProgress = false;

    public static void Load()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsPath, false))
        {
            if (key != null)
            {
                ShowTrackCard = ReadInt(key, "TrackCard", 1) != 0;
                ShowBorder = ReadInt(key, "Border", 1) != 0;
                HideCompactProgress = ReadInt(key, "HideCompactProgress", 0) != 0;
            }
        }
        RepairAutoStart();
    }

    public static void Save()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsPath))
        {
            key.SetValue("TrackCard", ShowTrackCard ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("Border", ShowBorder ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("HideCompactProgress", HideCompactProgress ? 1 : 0, RegistryValueKind.DWord);
        }
    }

    public static bool IsAutoStart()
    {
        try
        {
            return File.Exists(StartupFile);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enabled)
    {
        string file = StartupFile;
        if (enabled)
        {
            string folder = Path.GetDirectoryName(file);
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(file, BuildStartupScript(), Encoding.Unicode);
        }
        else if (File.Exists(file))
        {
            File.Delete(file);
        }

        // Clean up the old Run-key entry from earlier builds; the Startup file is the source of truth now.
        try
        {
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunPath, true))
            {
                if (run != null)
                {
                    run.DeleteValue(RunValue, false);
                }
            }
        }
        catch
        {
        }
    }

    private static string BuildStartupScript()
    {
        return "Set shell = CreateObject(\"WScript.Shell\")\r\n" +
               "shell.Run \"\"\"" + Application.ExecutablePath + "\"\"\", 0, False\r\n";
    }

    private static void RepairAutoStart()
    {
        try
        {
            string file = StartupFile;
            if (!File.Exists(file))
            {
                return;
            }

            string expected = BuildStartupScript();
            string current = File.ReadAllText(file, Encoding.Unicode);
            if (string.Equals(current, expected, StringComparison.Ordinal))
            {
                return;
            }

            // If autostart is on but the target executable no longer exists (the app
            // was moved or an old copy was deleted), repoint it at the running copy.
            const string marker = "\"\"\"";
            int start = current.IndexOf(marker, StringComparison.Ordinal);
            if (start >= 0)
            {
                start += marker.Length;
                int end = current.IndexOf(marker, start, StringComparison.Ordinal);
                if (end > start)
                {
                    string target = current.Substring(start, end - start);
                    if (File.Exists(target))
                    {
                        return;
                    }
                }
            }

            File.WriteAllText(file, expected, Encoding.Unicode);
        }
        catch
        {
        }
    }

    private static string StartupFile
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                "DynamicPlayer.vbs");
        }
    }

    private static int ReadInt(RegistryKey key, string name, int fallback)
    {
        object value = key.GetValue(name);
        if (value is int)
        {
            return (int)value;
        }
        if (value is long)
        {
            return (int)(long)value;
        }
        return fallback;
    }
}

internal sealed class SettingsForm : Form
{
    private readonly IslandForm _owner;
    private bool _suppress;

    public SettingsForm(IslandForm owner)
    {
        _owner = owner;

        Text = "Dynamic Player 设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = true;
        ClientSize = new Size(400, 370);
        BackColor = Color.FromArgb(16, 16, 18);
        ForeColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);

        Label title = new Label();
        title.Text = "Dynamic Player";
        title.AutoSize = true;
        title.Location = new Point(20, 16);
        title.ForeColor = Color.White;
        title.Font = new Font("Microsoft YaHei UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel);
        Controls.Add(title);

        Label subtitle = new Label();
        subtitle.Text = "轻量音乐监控 · 设置";
        subtitle.AutoSize = true;
        subtitle.Location = new Point(22, 48);
        subtitle.ForeColor = Color.FromArgb(141, 140, 146);
        Controls.Add(subtitle);

        CheckBox card = AddCheck("显示切歌翻牌卡片", 90, AppSettings.ShowTrackCard);
        card.CheckedChanged += delegate
        {
            if (_suppress) return;
            AppSettings.ShowTrackCard = card.Checked;
            AppSettings.Save();
            Apply();
        };

        CheckBox border = AddCheck("深色背景显示细描边", 122, AppSettings.ShowBorder);
        border.CheckedChanged += delegate
        {
            if (_suppress) return;
            AppSettings.ShowBorder = border.Checked;
            AppSettings.Save();
            Apply();
        };

        CheckBox compact = AddCheck("播放小条不显示进度条（只留封面和波形）", 154, AppSettings.HideCompactProgress);
        compact.CheckedChanged += delegate
        {
            if (_suppress) return;
            AppSettings.HideCompactProgress = compact.Checked;
            AppSettings.Save();
            Apply();
        };

        CheckBox autoStart = AddCheck("开机自启（隐藏控制台）", 186, AppSettings.IsAutoStart());
        autoStart.CheckedChanged += delegate
        {
            if (_suppress) return;
            try
            {
                AppSettings.SetAutoStart(autoStart.Checked);
            }
            catch
            {
                _suppress = true;
                autoStart.Checked = !autoStart.Checked;
                _suppress = false;
                MessageBox.Show(this, "无法写入启动项。请把 DynamicPlayer.exe 的快捷方式手动放进启动文件夹（Win+R → shell:startup）。", "Dynamic Player",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        Label note = new Label();
        note.Text = "设置保存在 HKCU\\Software\\DynamicPlayer。\r\n开机自启写入 Startup 文件夹（不写 Run 键）。\r\n托盘图标依赖 Explorer；找不到时用 settings.cmd。";
        note.AutoSize = false;
        note.Size = new Size(356, 58);
        note.Location = new Point(22, 228);
        note.ForeColor = Color.FromArgb(112, 112, 120);
        note.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        Controls.Add(note);

        Button close = new Button();
        close.Text = "关闭";
        close.FlatStyle = FlatStyle.Flat;
        close.FlatAppearance.BorderColor = Color.FromArgb(91, 129, 204);
        close.BackColor = Color.FromArgb(34, 44, 64);
        close.ForeColor = Color.White;
        close.Location = new Point(286, 318);
        close.Size = new Size(92, 30);
        close.Click += delegate { Close(); };
        Controls.Add(close);

        AcceptButton = close;
    }

    private CheckBox AddCheck(string text, int y, bool value)
    {
        CheckBox box = new CheckBox();
        box.Text = text;
        box.Checked = value;
        box.AutoSize = true;
        box.Location = new Point(22, y);
        box.ForeColor = Color.White;
        box.BackColor = Color.FromArgb(16, 16, 18);
        box.FlatStyle = FlatStyle.Flat;
        box.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        Controls.Add(box);
        return box;
    }

    private void Apply()
    {
        if (_owner != null)
        {
            _owner.ApplySettings();
        }
    }
}
