using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NoSpeaker
{
    // A bidirectional channel for 20-byte HID++ long reports. Read returns null on timeout.
    public interface IHidReportChannel : IDisposable
    {
        void Write(byte[] report);
        byte[] Read(int timeoutMs);
    }

    public sealed class HidppException : InvalidOperationException
    {
        public int ErrorCode { get; }
        public HidppException(string message, int errorCode) : base(message) { ErrorCode = errorCode; }
    }

    public sealed class MouseInfo
    {
        public string Name { get; }
        public string Connection { get; }
        public bool Enabled { get; }
        public int Intensity { get; }
        public string[] Waveforms { get; }
        public MouseInfo(string name, string connection, bool enabled, int intensity, string[] waveforms)
        {
            Name = name; Connection = connection; Enabled = enabled; Intensity = intensity; Waveforms = waveforms;
        }
    }

    public sealed class Hidpp
    {
        public const byte LongReport = 0x11;
        public const byte ShortReport = 0x10;
        public const byte SoftwareId = 0x0D;
        public const byte DirectIndex = 0xFF;
        public const int ReportLength = 20;
        readonly IHidReportChannel _channel;

        public Hidpp(IHidReportChannel channel) { _channel = channel ?? throw new ArgumentNullException(nameof(channel)); }

        public static byte[] BuildRequest(byte deviceIndex, byte featureIndex, byte function, byte[] parameters)
        {
            var report = new byte[ReportLength];
            report[0] = LongReport;
            report[1] = deviceIndex;
            report[2] = featureIndex;
            report[3] = (byte)(((function & 0x0F) << 4) | SoftwareId);
            if (parameters != null) Array.Copy(parameters, 0, report, 4, Math.Min(parameters.Length, ReportLength - 4));
            return report;
        }

        // Returns the reply payload, null for unrelated reports, or throws for an HID++ error reply.
        public static byte[] MatchReply(byte[] request, byte[] reply)
        {
            if (reply == null || reply.Length < 7 || (reply[0] != LongReport && reply[0] != ShortReport)) return null;
            // Direct Bluetooth replies sometimes address device 0 instead of 0xFF.
            if (reply[1] != request[1] && !(request[1] == DirectIndex && reply[1] == 0)) return null;
            if ((reply[2] == 0xFF || reply[2] == 0x8F) && reply[3] == request[2] && reply[4] == request[3])
                throw new HidppException("The device returned HID++ error 0x" + reply[5].ToString("X2") + ".", reply[5]);
            if (reply[2] != request[2] || reply[3] != request[3]) return null;
            var payload = new byte[reply.Length - 4];
            Array.Copy(reply, 4, payload, 0, payload.Length);
            return payload;
        }

        public byte[] Request(byte deviceIndex, byte featureIndex, byte function, int timeoutMs, params byte[] parameters)
        {
            byte[] request = BuildRequest(deviceIndex, featureIndex, function, parameters);
            _channel.Write(request);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0)
                    throw new TimeoutException("No HID++ reply from device 0x" + deviceIndex.ToString("X2") + ".");
                byte[] payload = MatchReply(request, _channel.Read(remaining));
                if (payload != null) return payload;
            }
        }
    }

    // Plays the built-in haptic waveforms of Logitech mice with HID++ feature 0x19B0, such as
    // the MX Master 4. The firmware only accepts waveform IDs, not frequencies or audio.
    public static class Mouse
    {
        public const ushort HapticFeature = 0x19B0;
        const byte GetCapabilities = 0, GetConfiguration = 1, GetStatus = 3, PlayWaveform = 4;
        const int ProbeTimeoutMs = 300, RequestTimeoutMs = 1500;
        static readonly byte[] DeviceIndexes = { Hidpp.DirectIndex, 1, 2, 3, 4, 5, 6 };

        static readonly (string Name, byte Id)[] KnownWaveforms =
        {
            ("SHARP_STATE_CHANGE", 0x00), ("DAMP_STATE_CHANGE", 0x01), ("SHARP_COLLISION", 0x02),
            ("DAMP_COLLISION", 0x03), ("SUBTLE_COLLISION", 0x04), ("HAPPY_ALERT", 0x05),
            ("ANGRY_ALERT", 0x06), ("COMPLETED", 0x07), ("SQUARE", 0x08), ("WAVE", 0x09),
            ("FIREWORK", 0x0A), ("MAD", 0x0B), ("KNOCK", 0x0C), ("JINGLE", 0x0D),
            ("RINGING", 0x0E), ("WHISPER_COLLISION", 0x1B)
        };

        static IHidReportChannel _channel;
        static Hidpp _hidpp;
        static byte _device, _feature;
        static uint _supported;
        static volatile bool _stopRequested;
        static ConsoleCancelEventHandler _cancelHandler;

        [DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")]
        static extern uint timeEndPeriod(uint milliseconds);

        public static MouseInfo Info { get; private set; }
        public static bool StopRequested => _stopRequested;

        public static string[] WaveformNames()
        {
            var names = new string[KnownWaveforms.Length];
            for (int i = 0; i < names.Length; i++) names[i] = KnownWaveforms[i].Name;
            return names;
        }

        public static byte WaveformId(string name)
        {
            string key = (name ?? "").Trim().Replace('-', '_').Replace(' ', '_').ToUpperInvariant();
            foreach (var waveform in KnownWaveforms)
                if (waveform.Name == key) return waveform.Id;
            throw new ArgumentException("Unknown haptic waveform '" + name + "'. Use one of: " + string.Join(", ", WaveformNames()) + ".");
        }

        static string WaveformName(byte id)
        {
            foreach (var waveform in KnownWaveforms) if (waveform.Id == id) return waveform.Name;
            return "0x" + id.ToString("X2");
        }

        public static bool Supports(string name)
        {
            EnsureOpen();
            return Supports(WaveformId(name));
        }

        // An empty capability mask is treated as "all known waveforms" rather than "none".
        static bool Supports(byte id)
        {
            if (_supported != 0) return id < 32 && (_supported & (1u << id)) != 0;
            foreach (var waveform in KnownWaveforms) if (waveform.Id == id) return true;
            return false;
        }

        public static void Open()
        {
            if (_channel != null) throw new InvalidOperationException("The mouse is already open.");
            List<HidCandidate> candidates = HidPlatform.Enumerate();
            var problems = new List<string>();
            try
            {
                foreach (HidCandidate candidate in candidates)
                {
                    IHidReportChannel channel = null;
                    try
                    {
                        channel = candidate.Open();
                        if (Attach(channel, candidate.Name)) return;
                    }
                    catch (Exception error) { problems.Add(candidate.Name + ": " + error.Message); }
                    channel?.Dispose();
                }
            }
            finally { foreach (HidCandidate candidate in candidates) candidate.Dispose(); }
            string detail = problems.Count > 0 ? " (" + string.Join("; ", problems) + ")" : "";
            throw new InvalidOperationException(
                "No Logitech mouse with haptic feedback was found. Connect an MX Master 4 by Bluetooth or a Logi Bolt receiver" + detail + ".");
        }

        // Adopts the channel if a device on it advertises haptics; returns false otherwise.
        public static bool Attach(IHidReportChannel channel, string name)
        {
            if (_channel != null) throw new InvalidOperationException("The mouse is already open.");
            var hidpp = new Hidpp(channel);
            foreach (byte device in DeviceIndexes)
            {
                byte feature;
                try { feature = hidpp.Request(device, 0, 0, ProbeTimeoutMs, (byte)(HapticFeature >> 8), (byte)(HapticFeature & 0xFF))[0]; }
                catch (TimeoutException) { continue; }
                catch (HidppException) { continue; }
                if (feature == 0)
                {
                    if (device == Hidpp.DirectIndex) return false;
                    continue;
                }
                byte[] capabilities = hidpp.Request(device, feature, GetCapabilities, RequestTimeoutMs);
                byte[] configuration = hidpp.Request(device, feature, GetConfiguration, RequestTimeoutMs);
                if (capabilities.Length < 8 || configuration.Length < 2)
                    throw new InvalidDataException("The mouse returned a short haptic response.");
                _channel = channel;
                _hidpp = hidpp;
                _device = device;
                _feature = feature;
                _supported = (uint)(capabilities[4] << 24 | capabilities[5] << 16 | capabilities[6] << 8 | capabilities[7]);
                _stopRequested = false;
                var supported = new List<string>();
                foreach (var waveform in KnownWaveforms) if (Supports(waveform.Id)) supported.Add(waveform.Name);
                Info = new MouseInfo(name,
                    device == Hidpp.DirectIndex ? "Direct" : "Receiver slot " + device,
                    (configuration[0] & 0x01) != 0, configuration[1], supported.ToArray());
                _cancelHandler = (_, eventArgs) => { eventArgs.Cancel = true; _stopRequested = true; };
                Console.CancelKeyPress += _cancelHandler;
                return true;
            }
            return false;
        }

        public static void Close()
        {
            _stopRequested = true;
            if (_cancelHandler != null) { Console.CancelKeyPress -= _cancelHandler; _cancelHandler = null; }
            _channel?.Dispose();
            _channel = null;
            _hidpp = null;
            Info = null;
            _supported = 0;
        }

        static void EnsureOpen()
        {
            if (_channel == null) throw new InvalidOperationException("No mouse is open.");
        }

        static void EnsureReady()
        {
            EnsureOpen();
            if (!Info.Enabled)
                throw new InvalidOperationException("Haptic feedback is turned off for this mouse. Turn it on in Logi Options+ and try again.");
            byte[] status = _hidpp.Request(_device, _feature, GetStatus, RequestTimeoutMs);
            if (status.Length == 0 || status[0] != 0)
                throw new InvalidOperationException("The haptic motor isn't ready (status " + (status.Length == 0 ? "missing" : status[0].ToString()) + ").");
        }

        static byte[] Resolve(string[] waveforms, bool skipUnsupported)
        {
            var ids = new byte[waveforms.Length];
            for (int i = 0; i < waveforms.Length; i++)
            {
                if (string.IsNullOrEmpty(waveforms[i]) || waveforms[i].Equals("Rest", StringComparison.OrdinalIgnoreCase)) { ids[i] = 0xFF; continue; }
                byte id = WaveformId(waveforms[i]);
                if (!Supports(id))
                {
                    if (skipUnsupported) { ids[i] = 0xFF; continue; }
                    throw new InvalidOperationException("This mouse doesn't support the " + WaveformName(id) + " waveform.");
                }
                ids[i] = id;
            }
            return ids;
        }

        public static void Play(string waveform) => PlayPattern(new[] { waveform }, new[] { 0.0 });

        // Plays each waveform at the start of its slot; "Rest" or an empty name leaves the slot silent.
        public static void PlayPattern(string[] waveforms, double[] seconds) => PlayPattern(waveforms, seconds, false);

        static void PlayPattern(string[] waveforms, double[] seconds, bool skipUnsupported)
        {
            if (waveforms == null || seconds == null || waveforms.Length != seconds.Length)
                throw new ArgumentException("Every waveform needs a duration.");
            foreach (double value in seconds)
                if (!(value >= 0) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(seconds));
            EnsureOpen();
            byte[] ids = Resolve(waveforms, skipUnsupported);
            EnsureReady();
            bool finerTimer = OperatingSystem.IsWindows() && timeBeginPeriod(1) == 0;
            try
            {
                long start = Stopwatch.GetTimestamp();
                double at = 0;
                for (int i = 0; i < ids.Length && !_stopRequested; i++)
                {
                    if (ids[i] != 0xFF) _hidpp.Request(_device, _feature, PlayWaveform, RequestTimeoutMs, ids[i]);
                    at += seconds[i];
                    WaitUntil(start, at);
                }
            }
            finally { if (finerTimer) timeEndPeriod(1); }
        }

        public static void Sparkle() => PlayPattern(
            new[] { "WHISPER_COLLISION", "SUBTLE_COLLISION", "DAMP_COLLISION", "SHARP_COLLISION", "Rest", "JINGLE" },
            new[] { 0.12, 0.12, 0.12, 0.12, 0.1, 0.0 }, true);

        public static void Heartbeat() => PlayPattern(
            new[] { "DAMP_COLLISION", "SUBTLE_COLLISION", "DAMP_COLLISION", "SUBTLE_COLLISION" },
            new[] { 0.17, 0.75, 0.17, 0.0 }, true);

        static void WaitUntil(long start, double seconds)
        {
            long target = start + (long)(seconds * Stopwatch.Frequency);
            while (!_stopRequested)
            {
                long remaining = target - Stopwatch.GetTimestamp();
                if (remaining <= 0) return;
                double ms = remaining * 1000.0 / Stopwatch.Frequency;
                if (ms > 2) Thread.Sleep((int)ms - 1);
                else Thread.Yield();
            }
        }
    }

    sealed class HidCandidate : IDisposable
    {
        public string Name { get; }
        readonly Func<IHidReportChannel> _open;
        readonly Action _release;
        public HidCandidate(string name, Func<IHidReportChannel> open, Action release = null)
        {
            Name = name; _open = open; _release = release;
        }
        public IHidReportChannel Open() => _open();
        public void Dispose() => _release?.Invoke();
    }

    static class HidPlatform
    {
        public const ushort LogitechVendorId = 0x046D;

        public static List<HidCandidate> Enumerate()
        {
            if (OperatingSystem.IsWindows()) return WindowsHid.Enumerate();
            if (OperatingSystem.IsMacOS()) return MacHid.Enumerate();
            throw new PlatformNotSupportedException("The mouse commands need Windows or macOS.");
        }
    }

    static class WindowsHid
    {
        const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, ShareReadWrite = 3, OpenExisting = 3;
        const uint FlagOverlapped = 0x40000000, WaitObject0 = 0;
        const int ErrorIoPending = 997, HidpStatusSuccess = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        struct HiddAttributes { public int Size; public ushort VendorId, ProductId, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        struct HidpCaps
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
        }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetAttributes(SafeFileHandle device, ref HiddAttributes attributes);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);
        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr data, out HidpCaps caps);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetProductString(SafeFileHandle device, [Out] char[] buffer, int bufferBytes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid guid, IntPtr deviceId, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid guid, IntPtr deviceId, [Out] char[] buffer, int length, int flags);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool ReadFile(SafeFileHandle file, IntPtr buffer, int length, IntPtr read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool WriteFile(SafeFileHandle file, IntPtr buffer, int length, IntPtr written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetOverlappedResult(SafeFileHandle file, IntPtr overlapped, out int transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CancelIoEx(SafeFileHandle file, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern IntPtr CreateEventW(IntPtr attributes, bool manualReset, bool initialState, IntPtr name);
        [DllImport("kernel32.dll")]
        internal static extern bool ResetEvent(IntPtr handle);
        [DllImport("kernel32.dll")]
        internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll")]
        internal static extern bool CloseHandle(IntPtr handle);

        public static List<HidCandidate> Enumerate()
        {
            var found = new List<HidCandidate>();
            HidD_GetHidGuid(out Guid guid);
            if (CM_Get_Device_Interface_List_SizeW(out int length, ref guid, IntPtr.Zero, 0) != 0 || length <= 1) return found;
            var buffer = new char[length];
            if (CM_Get_Device_Interface_ListW(ref guid, IntPtr.Zero, buffer, length, 0) != 0) return found;
            foreach (string path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                // Access 0 allows reading attributes of collections Windows opens exclusively.
                using SafeFileHandle handle = CreateFileW(path, 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (handle.IsInvalid) continue;
                var attributes = new HiddAttributes { Size = Marshal.SizeOf<HiddAttributes>() };
                if (!HidD_GetAttributes(handle, ref attributes) || attributes.VendorId != HidPlatform.LogitechVendorId) continue;
                if (!HidD_GetPreparsedData(handle, out IntPtr preparsed)) continue;
                HidpCaps caps;
                try { if (HidP_GetCaps(preparsed, out caps) != HidpStatusSuccess) continue; }
                finally { HidD_FreePreparsedData(preparsed); }
                if (caps.UsagePage < 0xFF00 || caps.OutputReportByteLength != Hidpp.ReportLength ||
                    caps.InputReportByteLength != Hidpp.ReportLength) continue;
                var name = new char[127];
                string product = HidD_GetProductString(handle, name, name.Length * 2)
                    ? new string(name).Split('\0')[0] : "";
                if (product.Length == 0) product = "Logitech device " + attributes.ProductId.ToString("X4");
                string devicePath = path;
                found.Add(new HidCandidate(product, () => new WindowsChannel(devicePath, product)));
            }
            return found;
        }
    }

    sealed class WindowsChannel : IHidReportChannel
    {
        readonly SafeFileHandle _handle;
        readonly IntPtr _event, _overlapped, _readBuffer, _writeBuffer;
        const int WriteTimeoutMs = 1000;

        public WindowsChannel(string path, string name)
        {
            _handle = WindowsHid.CreateFileW(path, 0x80000000 | 0x40000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (_handle.IsInvalid)
                throw new IOException("Windows couldn't open " + name + " (error " + Marshal.GetLastWin32Error() + ").");
            _event = WindowsHid.CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            _overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
            _readBuffer = Marshal.AllocHGlobal(Hidpp.ReportLength);
            _writeBuffer = Marshal.AllocHGlobal(Hidpp.ReportLength);
        }

        IntPtr PrepareOverlapped()
        {
            WindowsHid.ResetEvent(_event);
            Marshal.StructureToPtr(new NativeOverlapped { EventHandle = _event }, _overlapped, false);
            return _overlapped;
        }

        bool Complete(int timeoutMs, out int transferred)
        {
            if (WindowsHid.WaitForSingleObject(_event, (uint)Math.Max(0, timeoutMs)) != 0)
            {
                WindowsHid.CancelIoEx(_handle, _overlapped);
                WindowsHid.GetOverlappedResult(_handle, _overlapped, out _, true);
                transferred = 0;
                return false;
            }
            if (!WindowsHid.GetOverlappedResult(_handle, _overlapped, out transferred, false))
                throw new IOException("The mouse connection failed (error " + Marshal.GetLastWin32Error() + ").");
            return true;
        }

        public void Write(byte[] report)
        {
            Marshal.Copy(report, 0, _writeBuffer, Hidpp.ReportLength);
            PrepareOverlapped();
            if (!WindowsHid.WriteFile(_handle, _writeBuffer, Hidpp.ReportLength, IntPtr.Zero, _overlapped) &&
                Marshal.GetLastWin32Error() != 997)
                throw new IOException("Couldn't send to the mouse (error " + Marshal.GetLastWin32Error() + ").");
            if (!Complete(WriteTimeoutMs, out int written) || written != Hidpp.ReportLength)
                throw new IOException("The mouse didn't accept the HID++ report.");
        }

        public byte[] Read(int timeoutMs)
        {
            PrepareOverlapped();
            if (!WindowsHid.ReadFile(_handle, _readBuffer, Hidpp.ReportLength, IntPtr.Zero, _overlapped) &&
                Marshal.GetLastWin32Error() != 997)
                throw new IOException("Couldn't read from the mouse (error " + Marshal.GetLastWin32Error() + ").");
            if (!Complete(timeoutMs, out int read)) return null;
            var report = new byte[read];
            Marshal.Copy(_readBuffer, report, 0, read);
            return report;
        }

        public void Dispose()
        {
            _handle.Dispose();
            WindowsHid.CloseHandle(_event);
            Marshal.FreeHGlobal(_overlapped);
            Marshal.FreeHGlobal(_readBuffer);
            Marshal.FreeHGlobal(_writeBuffer);
        }
    }

    static class MacHid
    {
        const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
        const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        const int NumberSInt32 = 3, Utf8 = 0x08000100;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void ReportCallback(IntPtr context, int result, IntPtr sender, int type, uint reportId, IntPtr report, nint length);

        [DllImport(IOKit)] static extern IntPtr IOHIDManagerCreate(IntPtr allocator, uint options);
        [DllImport(IOKit)] static extern void IOHIDManagerSetDeviceMatching(IntPtr manager, IntPtr matching);
        [DllImport(IOKit)] static extern IntPtr IOHIDManagerCopyDevices(IntPtr manager);
        [DllImport(IOKit)] static extern IntPtr IOHIDDeviceGetProperty(IntPtr device, IntPtr key);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceOpen(IntPtr device, uint options);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceClose(IntPtr device, uint options);
        [DllImport(IOKit)] internal static extern int IOHIDDeviceSetReport(IntPtr device, int type, nint reportId, byte[] report, nint length);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceRegisterInputReportCallback(IntPtr device, IntPtr report, nint length, ReportCallback callback, IntPtr context);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceScheduleWithRunLoop(IntPtr device, IntPtr runLoop, IntPtr mode);
        [DllImport(IOKit)] internal static extern void IOHIDDeviceUnscheduleFromRunLoop(IntPtr device, IntPtr runLoop, IntPtr mode);
        [DllImport(CoreFoundation)] internal static extern IntPtr CFRunLoopGetCurrent();
        [DllImport(CoreFoundation)] internal static extern int CFRunLoopRunInMode(IntPtr mode, double seconds, byte returnAfterSourceHandled);
        [DllImport(CoreFoundation)] internal static extern void CFRunLoopStop(IntPtr runLoop);
        [DllImport(CoreFoundation)] internal static extern IntPtr CFRetain(IntPtr value);
        [DllImport(CoreFoundation)] internal static extern void CFRelease(IntPtr value);
        [DllImport(CoreFoundation)] static extern nint CFSetGetCount(IntPtr set);
        [DllImport(CoreFoundation)] static extern void CFSetGetValues(IntPtr set, [Out] IntPtr[] values);
        [DllImport(CoreFoundation)] static extern IntPtr CFDictionaryCreateMutable(IntPtr allocator, nint capacity, IntPtr keyCallbacks, IntPtr valueCallbacks);
        [DllImport(CoreFoundation)] static extern void CFDictionarySetValue(IntPtr dictionary, IntPtr key, IntPtr value);
        [DllImport(CoreFoundation)] static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);
        [DllImport(CoreFoundation)] static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int encoding);
        [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] static extern bool CFStringGetCString(IntPtr text, byte[] buffer, nint size, int encoding);
        [DllImport(CoreFoundation)] static extern IntPtr CFNumberCreate(IntPtr allocator, int type, ref int value);
        [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] static extern bool CFNumberGetValue(IntPtr number, int type, out int value);
        [DllImport(CoreFoundation)] static extern nint CFArrayGetCount(IntPtr array);
        [DllImport(CoreFoundation)] static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
        [DllImport(CoreFoundation)] static extern nuint CFGetTypeID(IntPtr value);
        [DllImport(CoreFoundation)] static extern nuint CFNumberGetTypeID();
        [DllImport(CoreFoundation)] static extern nuint CFStringGetTypeID();
        [DllImport(CoreFoundation)] static extern nuint CFArrayGetTypeID();

        static IntPtr _manager, _runLoopMode;

        internal static IntPtr RunLoopMode
        {
            get
            {
                if (_runLoopMode == IntPtr.Zero)
                    _runLoopMode = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(CoreFoundation), "kCFRunLoopDefaultMode"));
                return _runLoopMode;
            }
        }

        static IntPtr Key(string text) => CFStringCreateWithCString(IntPtr.Zero, text, Utf8);

        static IntPtr Property(IntPtr device, string name)
        {
            IntPtr key = Key(name);
            try { return IOHIDDeviceGetProperty(device, key); }
            finally { CFRelease(key); }
        }

        static int Number(IntPtr value) =>
            value != IntPtr.Zero && CFGetTypeID(value) == CFNumberGetTypeID() && CFNumberGetValue(value, NumberSInt32, out int result) ? result : 0;

        static string Text(IntPtr value)
        {
            if (value == IntPtr.Zero || CFGetTypeID(value) != CFStringGetTypeID()) return "";
            var buffer = new byte[256];
            return CFStringGetCString(value, buffer, buffer.Length, Utf8) ? Encoding.UTF8.GetString(buffer).Split('\0')[0] : "";
        }

        // Bluetooth devices expose several usage pairs on one IOHIDDevice; HID++ uses a vendor page.
        static bool HasVendorUsagePage(IntPtr device)
        {
            if (Number(Property(device, "PrimaryUsagePage")) >= 0xFF00) return true;
            IntPtr pairs = Property(device, "DeviceUsagePairs");
            if (pairs == IntPtr.Zero || CFGetTypeID(pairs) != CFArrayGetTypeID()) return false;
            IntPtr key = Key("DeviceUsagePage");
            try
            {
                for (nint i = 0; i < CFArrayGetCount(pairs); i++)
                    if (Number(CFDictionaryGetValue(CFArrayGetValueAtIndex(pairs, i), key)) >= 0xFF00) return true;
            }
            finally { CFRelease(key); }
            return false;
        }

        public static List<HidCandidate> Enumerate()
        {
            var found = new List<HidCandidate>();
            if (_manager == IntPtr.Zero) _manager = IOHIDManagerCreate(IntPtr.Zero, 0);
            IntPtr core = NativeLibrary.Load(CoreFoundation);
            IntPtr matching = CFDictionaryCreateMutable(IntPtr.Zero, 0,
                NativeLibrary.GetExport(core, "kCFTypeDictionaryKeyCallBacks"),
                NativeLibrary.GetExport(core, "kCFTypeDictionaryValueCallBacks"));
            int vendor = HidPlatform.LogitechVendorId;
            IntPtr vendorKey = Key("VendorID"), vendorValue = CFNumberCreate(IntPtr.Zero, NumberSInt32, ref vendor);
            CFDictionarySetValue(matching, vendorKey, vendorValue);
            CFRelease(vendorKey);
            CFRelease(vendorValue);
            IOHIDManagerSetDeviceMatching(_manager, matching);
            CFRelease(matching);
            IntPtr set = IOHIDManagerCopyDevices(_manager);
            if (set == IntPtr.Zero) return found;
            try
            {
                var devices = new IntPtr[(int)CFSetGetCount(set)];
                CFSetGetValues(set, devices);
                foreach (IntPtr device in devices)
                {
                    if (Number(Property(device, "MaxOutputReportSize")) < Hidpp.ReportLength || !HasVendorUsagePage(device)) continue;
                    string product = Text(Property(device, "Product"));
                    if (product.Length == 0) product = "Logitech device " + Number(Property(device, "ProductID")).ToString("X4");
                    CFRetain(device);
                    found.Add(new HidCandidate(product, () => new MacChannel(device, product), () => CFRelease(device)));
                }
            }
            finally { CFRelease(set); }
            return found;
        }
    }

    sealed class MacChannel : IHidReportChannel
    {
        const int NotPermitted = unchecked((int)0xE00002E2), BufferLength = 64;
        readonly IntPtr _device, _buffer;
        readonly MacHid.ReportCallback _callback;
        readonly BlockingCollection<byte[]> _reports = new BlockingCollection<byte[]>();
        readonly Thread _thread;
        volatile bool _running = true;
        IntPtr _runLoop;

        public MacChannel(IntPtr device, string name)
        {
            int result = MacHid.IOHIDDeviceOpen(device, 0);
            if (result != 0)
                throw new IOException(result == NotPermitted
                    ? "macOS didn't allow access to " + name + ". Allow your terminal in System Settings > Privacy & Security > Input Monitoring, then try again."
                    : "macOS couldn't open " + name + " (IOReturn 0x" + result.ToString("X8") + ").");
            _device = MacHid.CFRetain(device);
            _buffer = Marshal.AllocHGlobal(BufferLength);
            _callback = OnReport;
            MacHid.IOHIDDeviceRegisterInputReportCallback(_device, _buffer, BufferLength, _callback, IntPtr.Zero);
            using var ready = new ManualResetEventSlim();
            IntPtr mode = MacHid.RunLoopMode;
            // Input reports arrive on a run loop, so a dedicated thread runs one and queues them.
            _thread = new Thread(() =>
            {
                _runLoop = MacHid.CFRunLoopGetCurrent();
                MacHid.IOHIDDeviceScheduleWithRunLoop(_device, _runLoop, mode);
                ready.Set();
                while (_running) MacHid.CFRunLoopRunInMode(mode, 0.05, 0);
                MacHid.IOHIDDeviceUnscheduleFromRunLoop(_device, _runLoop, mode);
            }) { IsBackground = true, Name = "NoSpeaker HID" };
            _thread.Start();
            ready.Wait();
        }

        void OnReport(IntPtr context, int result, IntPtr sender, int type, uint reportId, IntPtr report, nint length)
        {
            if (result != 0 || length <= 0) return;
            var data = new byte[(int)length];
            Marshal.Copy(report, data, 0, data.Length);
            if (reportId != 0 && data[0] != reportId)
            {
                var withId = new byte[data.Length + 1];
                withId[0] = (byte)reportId;
                Array.Copy(data, 0, withId, 1, data.Length);
                data = withId;
            }
            _reports.Add(data);
        }

        public void Write(byte[] report)
        {
            int result = MacHid.IOHIDDeviceSetReport(_device, 1, report[0], report, report.Length);
            if (result != 0) throw new IOException("Couldn't send to the mouse (IOReturn 0x" + result.ToString("X8") + ").");
        }

        public byte[] Read(int timeoutMs) => _reports.TryTake(out byte[] report, Math.Max(0, timeoutMs)) ? report : null;

        public void Dispose()
        {
            _running = false;
            if (_runLoop != IntPtr.Zero) MacHid.CFRunLoopStop(_runLoop);
            bool stopped = _thread.Join(1000);
            MacHid.IOHIDDeviceClose(_device, 0);
            MacHid.CFRelease(_device);
            // The callback may still write into the buffer if the run loop thread didn't stop.
            if (stopped) Marshal.FreeHGlobal(_buffer);
            _reports.Dispose();
        }
    }
}
