using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NoSpeaker
{
    public sealed class Tone
    {
        public double Frequency;
        public double Amplitude;

        public Tone(double frequency, double amplitude)
        {
            Frequency = frequency;
            Amplitude = amplitude;
        }
    }

    public sealed class Frame
    {
        public double F1 = 500, F2 = 1500, F3 = 2500;
        public double A1 = 1, A2 = 0.5, A3 = 0.25;
        public double Level, F0 = 110;
        public bool Voiced;
    }

    public static class Native
    {
        const string MultiTouchPath = "/System/Library/PrivateFrameworks/MultitouchSupport.framework/MultitouchSupport";
        const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        const uint RtldNow = 2;
        const int Utf8 = 0x08000100;

        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlopen")]
        static extern IntPtr DlOpen(string path, int mode);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlsym")]
        static extern IntPtr DlSym(IntPtr handle, string name);
        [DllImport(CoreFoundationPath)]
        static extern IntPtr CFStringCreateWithCString(IntPtr allocator, IntPtr text, int encoding);
        [DllImport(CoreFoundationPath)]
        static extern IntPtr CFNumberCreate(IntPtr allocator, int type, ref double value);
        [DllImport(CoreFoundationPath)]
        static extern IntPtr CFDictionaryCreateMutable(IntPtr allocator, nint capacity, IntPtr keyCallbacks, IntPtr valueCallbacks);
        [DllImport(CoreFoundationPath)]
        static extern void CFDictionarySetValue(IntPtr dictionary, IntPtr key, IntPtr value);
        [DllImport(CoreFoundationPath)]
        static extern IntPtr CFArrayCreateMutable(IntPtr allocator, nint capacity, IntPtr callbacks);
        [DllImport(CoreFoundationPath)]
        static extern void CFArrayAppendValue(IntPtr array, IntPtr value);
        [DllImport(CoreFoundationPath)]
        static extern nint CFArrayGetCount(IntPtr array);
        [DllImport(CoreFoundationPath)]
        static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
        [DllImport(CoreFoundationPath)]
        static extern void CFRelease(IntPtr value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate IntPtr CreateList();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int GetDeviceId(IntPtr device, out ulong id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        delegate bool IsBuiltIn(IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate IntPtr CreateActuator(ulong id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int ActuatorOpen(IntPtr actuator);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int ActuatorClose(IntPtr actuator);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate IntPtr CreateActuation(IntPtr dictionary, int unknown);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int PlayActuation(IntPtr actuation, IntPtr actuator, uint unknown, float strength, float unknown2);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int ContactCallback(IntPtr device, IntPtr data, int count, double timestamp, int frame);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void RegisterContact(IntPtr device, ContactCallback callback);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void DeviceAction(IntPtr device, int unknown);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void DeviceStop(IntPtr device);

        static IntPtr _multiTouch, _coreFoundation, _deviceList, _actuator;
        static CreateList _createList;
        static GetDeviceId _getDeviceId;
        static IsBuiltIn _isBuiltIn;
        static CreateActuator _createActuator;
        static ActuatorOpen _actuatorOpen;
        static ActuatorClose _actuatorClose;
        static CreateActuation _createActuation;
        static PlayActuation _playActuation;
        static RegisterContact _registerContact, _unregisterContact;
        static DeviceAction _deviceStart;
        static DeviceStop _deviceStop;
        static ContactCallback _contactCallback;
        static IntPtr _contactDevice;
        static bool _touchDown;
        static float _touchX, _touchY, _touchSize;
        static readonly object ContactLock = new object();
        static readonly object DictionaryLock = new object();
        static volatile bool _inputRunning, _stopRequested, _skipRequested, _jumpToCredits, _atCredits;
        static Thread _inputThread;
        static ConsoleCancelEventHandler _cancelHandler;
        static bool _cancelHandlerAdded;
        static long _clockStart;
        static double _ticksPerSecond;
        static ulong _motorDeviceId;
        static bool _motorBuiltIn;
        static bool _closed;

        public static bool StopRequested { get { return _stopRequested; } }
        public static bool SkipRequested { get { return _skipRequested; } }
        public static bool JumpToCredits { get { return _jumpToCredits; } }
        public static bool MotorBuiltIn { get { return _motorBuiltIn; } }
        public static bool TouchDown { get { lock (ContactLock) return _touchDown; } }
        public static float TouchX { get { lock (ContactLock) return _touchX; } }
        public static float TouchY { get { lock (ContactLock) return _touchY; } }
        public static float TouchSize { get { lock (ContactLock) return _touchSize; } }

        public static void Initialize(bool external)
        {
            if (_actuator != IntPtr.Zero || _deviceList != IntPtr.Zero || _multiTouch != IntPtr.Zero || _coreFoundation != IntPtr.Zero)
                throw new InvalidOperationException("The trackpad is already open.");
            _closed = false;
            _stopRequested = false;
            _skipRequested = false;
            _jumpToCredits = false;
            _atCredits = false;
            lock (ContactLock) { _touchDown = false; _touchX = _touchY = _touchSize = 0; }
            if (!OperatingSystem.IsMacOS())
                throw new PlatformNotSupportedException("NO SPEAKER needs macOS and a Force Touch trackpad.");

            _coreFoundation = NativeLibrary.Load(CoreFoundationPath);
            _multiTouch = DlOpen(MultiTouchPath, (int)RtldNow);
            if (_multiTouch == IntPtr.Zero)
                throw new InvalidOperationException("macOS couldn't load MultitouchSupport.framework.");

            _createList = Load<CreateList>("MTDeviceCreateList");
            _getDeviceId = Load<GetDeviceId>("MTDeviceGetDeviceID");
            _isBuiltIn = Load<IsBuiltIn>("MTDeviceIsBuiltIn", false);
            _createActuator = Load<CreateActuator>("MTActuatorCreateFromDeviceID");
            _actuatorOpen = Load<ActuatorOpen>("MTActuatorOpen");
            _actuatorClose = Load<ActuatorClose>("MTActuatorClose");
            _createActuation = Load<CreateActuation>("MTActuationCreateFromDictionary");
            _playActuation = Load<PlayActuation>("MTActuationActuate");
            _registerContact = Load<RegisterContact>("MTRegisterContactFrameCallback", false);
            _unregisterContact = Load<RegisterContact>("MTUnregisterContactFrameCallback", false);
            _deviceStart = Load<DeviceAction>("MTDeviceStart", false);
            _deviceStop = Load<DeviceStop>("MTDeviceStop", false);

            if (external && _isBuiltIn == null)
                throw new InvalidOperationException("This macOS version can't distinguish external trackpads.");
            _deviceList = _createList();
            if (_deviceList == IntPtr.Zero || CFArrayGetCount(_deviceList) == 0)
                throw new InvalidOperationException("No trackpad was found. Connect a Force Touch trackpad and try again.");

            var devices = new List<(ulong Id, bool BuiltIn)>();
            for (nint i = 0; i < CFArrayGetCount(_deviceList); i++)
            {
                IntPtr device = CFArrayGetValueAtIndex(_deviceList, i);
                if (_getDeviceId(device, out ulong id) == 0)
                    devices.Add((id, _isBuiltIn != null && _isBuiltIn(device)));
            }

            devices.Sort((left, right) =>
                left.BuiltIn == right.BuiltIn ? 0 : left.BuiltIn ? -1 : 1);
            foreach (var device in devices)
            {
                if (external && device.BuiltIn) continue;
                IntPtr actuator = _createActuator(device.Id);
                if (actuator != IntPtr.Zero && _actuatorOpen(actuator) == 0)
                {
                    _motorDeviceId = device.Id;
                    _motorBuiltIn = device.BuiltIn;
                    _actuator = actuator;
                    StartClock();
                    return;
                }
                if (actuator != IntPtr.Zero) CFRelease(actuator);
            }

            throw new InvalidOperationException(external
                ? "No external Force Touch trackpad is available. Connect a Magic Trackpad 2 or newer."
                : "A trackpad was found, but its Force Touch motor couldn't be opened.");
        }

        static T Load<T>(string name, bool required = true) where T : class
        {
            IntPtr symbol = DlSym(_multiTouch, name);
            if (symbol == IntPtr.Zero)
            {
                if (required) throw new InvalidOperationException("This macOS version is missing the trackpad function " + name + ".");
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer(symbol, typeof(T)) as T;
        }

        static void StartClock()
        {
            _clockStart = Stopwatch.GetTimestamp();
            _ticksPerSecond = Stopwatch.Frequency;
        }

        static double Now() => (Stopwatch.GetTimestamp() - _clockStart) / _ticksPerSecond;

        static void WaitUntil(double seconds)
        {
            long target = _clockStart + (long)(seconds * _ticksPerSecond);
            while (!_stopRequested)
            {
                long remaining = target - Stopwatch.GetTimestamp();
                if (remaining <= 0) return;
                double ms = remaining * 1000.0 / _ticksPerSecond;
                if (ms > 2) Thread.Sleep((int)ms - 1);
                else if (ms > 0.5) Thread.Yield();
                else Thread.SpinWait(32);
            }
        }

        static IntPtr NewString(string text)
        {
            IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(text);
            try { return CFStringCreateWithCString(IntPtr.Zero, utf8, Utf8); }
            finally { Marshal.FreeCoTaskMem(utf8); }
        }

        static IntPtr NewNumber(double value) => CFNumberCreate(IntPtr.Zero, 13, ref value);

        static void SetString(IntPtr dictionary, string key, string value)
        {
            IntPtr k = NewString(key), v = NewString(value);
            try { CFDictionarySetValue(dictionary, k, v); }
            finally { CFRelease(k); CFRelease(v); }
        }

        static void SetNumber(IntPtr dictionary, string key, double value)
        {
            IntPtr k = NewString(key), v = NewNumber(value);
            try { CFDictionarySetValue(dictionary, k, v); }
            finally { CFRelease(k); CFRelease(v); }
        }

        static IntPtr NewMutableDictionary()
        {
            IntPtr keys = NativeLibrary.GetExport(_coreFoundation, "kCFTypeDictionaryKeyCallBacks");
            IntPtr values = NativeLibrary.GetExport(_coreFoundation, "kCFTypeDictionaryValueCallBacks");
            return CFDictionaryCreateMutable(IntPtr.Zero, 0, keys, values);
        }

        static IntPtr NewMutableArray()
        {
            IntPtr callbacks = NativeLibrary.GetExport(_coreFoundation, "kCFTypeArrayCallBacks");
            return CFArrayCreateMutable(IntPtr.Zero, 0, callbacks);
        }

        public static void Play(Tone[] tones, double milliseconds, float level)
        {
            if (_actuator == IntPtr.Zero || tones == null || tones.Length == 0 ||
                _stopRequested || _skipRequested || _jumpToCredits) return;
            lock (DictionaryLock)
            {
                IntPtr root = NewMutableDictionary(), waveform = NewMutableDictionary(), array = NewMutableArray();
                try
                {
                    SetString(waveform, "Type", "Gaussian");
                    SetNumber(waveform, "Amplitude", 0);
                    SetNumber(waveform, "DurationMS", milliseconds);
                    IntPtr waveformKey = NewString("BaseWaveform");
                    try { CFDictionarySetValue(root, waveformKey, waveform); }
                    finally { CFRelease(waveformKey); }
                    double amplitudeSum = 0;
                    foreach (Tone tone in tones) amplitudeSum += Math.Max(0, tone.Amplitude);
                    amplitudeSum = Math.Max(amplitudeSum, 1e-4);
                    for (int i = 0; i < tones.Length; i++)
                    {
                        IntPtr item = NewMutableDictionary();
                        SetString(item, "Type", "Sine");
                        SetNumber(item, "Amplitude", Math.Max(0, tones[i].Amplitude) / amplitudeSum);
                        SetNumber(item, "DurationMS", milliseconds);
                        SetNumber(item, "DelayMS", 0);
                        SetNumber(item, "FrequencykHz", tones[i].Frequency / 1000);
                        CFArrayAppendValue(array, item);
                        CFRelease(item);
                    }
                    IntPtr key = NewString("Tones");
                    try { CFDictionarySetValue(root, key, array); }
                    finally { CFRelease(key); }
                    IntPtr actuation = _createActuation(root, 0);
                    if (actuation == IntPtr.Zero)
                        throw new InvalidOperationException("macOS couldn't create the trackpad vibration.");
                    try
                    {
                        int result = _playActuation(actuation, _actuator, 0, Math.Clamp(level, 0, 1), 0);
                        if (result != 0) throw new InvalidOperationException("The trackpad couldn't play the vibration (error " + result + ").");
                    }
                    finally { CFRelease(actuation); }
                }
                finally
                {
                    CFRelease(array);
                    CFRelease(waveform);
                    CFRelease(root);
                }
            }
        }

        public static void StartInput()
        {
            if (_inputRunning) return;
            if (!_cancelHandlerAdded)
            {
                _cancelHandler = (_, eventArgs) =>
                {
                    eventArgs.Cancel = true;
                    if (_atCredits || _jumpToCredits) _stopRequested = true;
                    else _jumpToCredits = true;
                };
                Console.CancelKeyPress += _cancelHandler;
                _cancelHandlerAdded = true;
            }
            _inputRunning = true;
            _inputThread = new Thread(() =>
            {
                while (_inputRunning)
                {
                    try
                    {
                        if (!Console.KeyAvailable) { Thread.Sleep(10); continue; }
                        ConsoleKeyInfo key = Console.ReadKey(true);
                        if (key.Key == ConsoleKey.Q || key.Key == ConsoleKey.Escape)
                        {
                            if (_atCredits || _jumpToCredits) _stopRequested = true;
                            else _jumpToCredits = true;
                        }
                        else if (key.Key == ConsoleKey.Spacebar || key.Key == ConsoleKey.S) _skipRequested = true;
                        else if (_atCredits) _stopRequested = true;
                    }
                    catch (InvalidOperationException) { Thread.Sleep(50); }
                    catch (IOException) { Thread.Sleep(50); }
                }
            });
            _inputThread.IsBackground = true;
            _inputThread.Start();
        }

        public static void StopInput()
        {
            _inputRunning = false;
            if (_inputThread != null && _inputThread.IsAlive) _inputThread.Join(200);
        }

        public static void BeginPart() { _skipRequested = false; }
        public static void BeginCredits() { _jumpToCredits = false; _skipRequested = false; _atCredits = true; }
        public static void EndCredits() { _atCredits = false; }

        public static Frame[] Render(string text, string voice)
        {
            string path = Path.Combine(Path.GetTempPath(), "nospeaker-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                var args = new List<string> { "-o", path, "--file-format=WAVE", "--data-format=LEF32@16000" };
                if (!String.IsNullOrEmpty(voice)) { args.Add("-v"); args.Add(voice); }
                args.Add(text);
                var start = new ProcessStartInfo("/usr/bin/say") { UseShellExecute = false, RedirectStandardError = true };
                foreach (string arg in args) start.ArgumentList.Add(arg);
                using (var process = Process.Start(start))
                {
                    if (process == null) throw new InvalidOperationException("Couldn't start macOS speech synthesis (/usr/bin/say).");
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InvalidOperationException("macOS couldn't prepare speech: " + error.Trim());
                }
                float[] samples = ReadWave(path);
                var frames = Analyze(samples);
                int first = 0, last = frames.Length - 1;
                while (first <= last && frames[first].Level == 0) first++;
                while (last >= first && frames[last].Level == 0) last--;
                if (last < first) return Array.Empty<Frame>();
                var result = new Frame[last - first + 1];
                Array.Copy(frames, first, result, 0, result.Length);
                return result;
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        static float[] ReadWave(string path)
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidDataException("Speech output isn't a WAV file.");
            reader.ReadUInt32();
            if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidDataException("Speech output isn't a WAV file.");
            short format = 0, bits = 0, channels = 0;
            int sampleRate = 0;
            byte[] data = null;
            while (stream.Position + 8 <= stream.Length)
            {
                string chunk = new string(reader.ReadChars(4));
                uint size = reader.ReadUInt32();
                long next = stream.Position + size + (size & 1);
                if (stream.Position + size > stream.Length)
                    throw new InvalidDataException("Speech output contains a truncated WAV chunk.");
                if (chunk == "fmt ")
                {
                    if (size < 16) throw new InvalidDataException("Speech output contains an invalid WAV format.");
                    format = reader.ReadInt16(); channels = reader.ReadInt16(); sampleRate = reader.ReadInt32();
                    reader.ReadInt32(); reader.ReadInt16(); bits = reader.ReadInt16();
                    if (format == -2 && size >= 40)
                    {
                        ushort extensionSize = reader.ReadUInt16();
                        reader.ReadUInt16();
                        reader.ReadUInt32();
                        byte[] subFormat = reader.ReadBytes(16);
                        if (extensionSize >= 22 && new Guid(subFormat) == new Guid("00000003-0000-0010-8000-00aa00389b71"))
                            format = 3;
                    }
                }
                else if (chunk == "data") data = reader.ReadBytes(checked((int)size));
                stream.Position = Math.Min(next, stream.Length);
            }
            if (format != 3 || channels < 1 || sampleRate != 16000 || bits != 32 || data == null)
                throw new InvalidDataException("macOS returned speech in an unsupported WAV format.");
            int count = data.Length / (4 * channels);
            var samples = new float[count];
            for (int i = 0; i < count; i++) samples[i] = BitConverter.ToSingle(data, i * 4 * channels);
            return samples;
        }

        static (double[] A, double Error) Lpc(double[] x, int order)
        {
            var r = new double[order + 1];
            for (int k = 0; k <= order; k++)
            {
                double sum = 0;
                for (int i = k; i < x.Length; i++) sum += x[i] * x[i - k];
                r[k] = sum;
            }
            var a = new double[order + 1]; a[0] = 1;
            if (r[0] <= 1e-12) return (a, 0);
            r[0] *= 1.0001;
            double error = r[0];
            for (int i = 1; i <= order; i++)
            {
                double acc = r[i];
                for (int j = 1; j < i; j++) acc += a[j] * r[i - j];
                double k = -acc / error;
                var next = (double[])a.Clone();
                for (int j = 1; j < i; j++) next[j] = a[j] + k * a[i - j];
                next[i] = k; a = next; error *= 1 - k * k;
            }
            return (a, error);
        }

        static Complex[] Roots(double[] coefficients)
        {
            int p = coefficients.Length - 1;
            var z = new Complex[p];
            for (int k = 0; k < p; k++)
            {
                double angle = 2 * Math.PI * k / p + 0.4;
                z[k] = Complex.FromPolarCoordinates(0.9, angle);
            }
            Complex Poly(Complex x)
            {
                Complex sum = Complex.One;
                for (int k = 1; k <= p; k++) sum = sum * x + coefficients[k];
                return sum;
            }
            for (int iter = 0; iter < 300; iter++)
            {
                double moved = 0;
                for (int i = 0; i < p; i++)
                {
                    Complex divisor = Complex.One;
                    for (int j = 0; j < p; j++) if (i != j) divisor *= z[i] - z[j];
                    if (divisor == Complex.Zero) divisor = new Complex(1e-12, 0);
                    Complex step = Poly(z[i]) / divisor;
                    z[i] -= step;
                    moved = Math.Max(moved, Math.Abs(step.Real) + Math.Abs(step.Imaginary));
                }
                if (moved < 1e-10) break;
            }
            return z;
        }

        static Frame[] Analyze(float[] samples)
        {
            const int sampleRate = 16000, win = 400, hop = 160, order = 18;
            var hamming = new double[win];
            for (int i = 0; i < win; i++) hamming[i] = 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (win - 1));
            var frames = new List<Frame>();
            var rms = new List<double>();
            Frame previous = new Frame();
            for (int offset = 0; offset + win <= samples.Length; offset += hop)
            {
                var segment = new double[win];
                double squares = 0;
                int zeroCrossings = 0;
                for (int i = 0; i < win; i++)
                {
                    segment[i] = samples[offset + i];
                    squares += segment[i] * segment[i];
                    if (i > 0 && (segment[i] >= 0) != (segment[i - 1] >= 0)) zeroCrossings++;
                }
                rms.Add(Math.Sqrt(squares / win));
                int bestLag = 0; double bestCorrelation = 0;
                for (int lag = sampleRate / 300; lag <= sampleRate / 70 && lag < win - 40; lag++)
                {
                    double sum = 0, ea = 0, eb = 0;
                    for (int i = 0; i < win - lag; i++)
                    {
                        sum += segment[i] * segment[i + lag];
                        ea += segment[i] * segment[i]; eb += segment[i + lag] * segment[i + lag];
                    }
                    double correlation = sum / Math.Max(Math.Sqrt(ea * eb), 1e-12);
                    if (correlation > bestCorrelation) { bestCorrelation = correlation; bestLag = lag; }
                }
                var frame = new Frame
                {
                    F1 = previous.F1, F2 = previous.F2, F3 = previous.F3,
                    A1 = previous.A1, A2 = previous.A2, A3 = previous.A3,
                    F0 = previous.F0,
                    Voiced = bestCorrelation > 0.35 && (double)zeroCrossings / win < 0.22
                };
                if (frame.Voiced && bestLag > 0) frame.F0 = (double)sampleRate / bestLag;
                var preemphasized = new double[win];
                for (int i = 0; i < win; i++)
                    preemphasized[i] = (segment[i] - 0.97 * (i > 0 ? segment[i - 1] : 0)) * hamming[i];
                var (a, error) = Lpc(preemphasized, order);
                var candidates = new List<double>();
                if (error > 0)
                {
                    foreach (Complex root in Roots(a))
                    {
                        if (root.Imaginary <= 0) continue;
                        double frequency = Math.Atan2(root.Imaginary, root.Real) * sampleRate / (2 * Math.PI);
                        double bandwidth = -Math.Log(Math.Max(1e-9, root.Magnitude)) * sampleRate / Math.PI;
                        if (frequency > 150 && frequency < 4200 && bandwidth < 500) candidates.Add(frequency);
                    }
                }
                double Pick(double lo, double hi, double near)
                {
                    double best = 0, distance = Double.MaxValue;
                    foreach (double value in candidates)
                    {
                        if (value >= lo && value <= hi && Math.Abs(value - near) < distance)
                        { best = value; distance = Math.Abs(value - near); }
                    }
                    return best;
                }
                frame.F1 = Pick(200, 1000, previous.F1) is double f1 && f1 > 0 ? f1 : frame.F1;
                frame.F2 = Pick(Math.Max(frame.F1 + 200, 650), 2700, previous.F2) is double f2 && f2 > 0 ? f2 : frame.F2;
                frame.F3 = Pick(Math.Max(frame.F2 + 300, 1700), 3900, previous.F3) is double f3 && f3 > 0 ? f3 : frame.F3;
                if (error > 0)
                {
                    double Amplitude(double frequency)
                    {
                        double w = 2 * Math.PI * frequency / sampleRate, real = 0, imaginary = 0;
                        for (int i = 0; i <= order; i++)
                        { real += a[i] * Math.Cos(w * i); imaginary -= a[i] * Math.Sin(w * i); }
                        return 1 / Math.Max(Math.Sqrt(real * real + imaginary * imaginary), 1e-6);
                    }
                    frame.A1 = Amplitude(frame.F1); frame.A2 = Amplitude(frame.F2); frame.A3 = Amplitude(frame.F3);
                }
                frames.Add(frame); previous = frame;
            }
            double peak = rms.Count == 0 ? 1 : Max(rms);
            for (int i = 0; i < frames.Count; i++)
            {
                double relative = rms[i] / Math.Max(peak, 1e-9);
                frames[i].Level = relative < 0.02 ? 0 : Math.Min(1, Math.Pow(relative, 0.45));
                if (frames[i].Level == 0) frames[i].Voiced = false;
            }
            Frame[] raw = new Frame[frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                Frame f = frames[i];
                raw[i] = new Frame { F1 = f.F1, F2 = f.F2, F3 = f.F3, F0 = f.F0 };
            }
            double Median(Func<Frame, double> selector, int index)
            {
                int low = Math.Max(0, index - 2), high = Math.Min(raw.Length - 1, index + 2);
                var values = new double[high - low + 1];
                for (int k = low; k <= high; k++) values[k - low] = selector(raw[k]);
                Array.Sort(values);
                return values[values.Length / 2];
            }
            for (int i = 0; i < frames.Count; i++)
            {
                frames[i].F1 = Median(f => f.F1, i);
                frames[i].F2 = Median(f => f.F2, i);
                frames[i].F3 = Median(f => f.F3, i);
                frames[i].F0 = Math.Clamp(Median(f => f.F0, i), 70, 250);
            }
            return frames.ToArray();
        }

        static double Max(List<double> values)
        {
            double max = 0;
            foreach (double value in values) if (value > max) max = value;
            return max;
        }

        public static void Speak(string text, string voice)
        {
            Frame[] frames = Render(text, voice);
            double start = Now(), t = 0, total = frames.Length * .010;
            while (t < total && !_stopRequested && !_jumpToCredits && !_skipRequested)
            {
                Frame f = frames[Math.Min(frames.Length - 1, (int)(t / .010))];
                double step = 0.005;
                if (f.Level > 0 && f.Voiced)
                {
                    step = 1 / f.F0;
                    double first = f.A1, second = f.A2 * 1.8;
                    double sum = Math.Max(first + second, 1e-9);
                    Play(new[] { new Tone(f.F1, first / sum), new Tone(f.F2, second / sum) },
                        step * 1000, (float)f.Level);
                }
                else if (f.Level > 0)
                {
                    step = 0.004;
                    Play(new[] { new Tone(2700 + Random.Shared.NextDouble() * 1600, 1),
                                 new Tone(2700 + Random.Shared.NextDouble() * 1600, 1),
                                 new Tone(2700 + Random.Shared.NextDouble() * 1600, 1) },
                         step * 1000, (float)(f.Level * 0.7));
                }
                t += step;
                WaitUntil(start + t);
            }
        }

        public static void Sweep(double seconds)
        {
            double start = Now(), t = 0;
            while (t < seconds && !_stopRequested && !_jumpToCredits && !_skipRequested)
            {
                double frequency = 100 * Math.Pow(40, t / seconds);
                double step = Math.Max(1, Math.Round(0.02 * frequency)) / frequency;
                Play(new[] { new Tone(frequency, 1) }, step * 1000, 1);
                t += step; WaitUntil(start + t);
            }
        }

        public static void PlaySong(double[] frequencies, double[] beats, double tempo, float level)
        {
            double start = Now(), at = 0;
            for (int i = 0; i < frequencies.Length && !_stopRequested && !_jumpToCredits && !_skipRequested; i++)
            {
                double end = at + beats[i] * 60 / tempo;
                while (at < end && !_stopRequested && !_jumpToCredits && !_skipRequested)
                {
                    double step = Math.Min(0.02, end - at);
                    if (frequencies[i] > 0)
                        Play(new[] { new Tone(frequencies[i], 1) }, step * 1000, level);
                    at += step;
                    WaitUntil(start + at);
                }
            }
        }

        public static void Heartbeat()
        {
            for (int i = 0; i < 2 && !_stopRequested && !_jumpToCredits && !_skipRequested; i++)
            {
                Thump(1); Thread.Sleep(170); Thump(0.7); Thread.Sleep(750);
            }
        }

        static void Thump(double amplitude)
        {
            double start = Now(), t = 0;
            while (t < 0.11 && !_stopRequested && !_jumpToCredits && !_skipRequested)
            {
                double frequency = 120 + 780 * Math.Exp(-t / 0.02);
                double step = 1 / frequency;
                Play(new[] { new Tone(frequency, 1) }, step * 1000, (float)(amplitude * Math.Exp(-t / 0.05)));
                t += step; WaitUntil(start + t);
            }
        }

        public static void Melody()
        {
            string[] notes = { "E6", "G6", "A6", "G6", "E6", "C6", "E6", "G6", "A6", "C7", "A6", "G6", "E6", "C6", "A5", "C6", "E6", "A6" };
            double[] beats = { .5, .5, 1, .5, .5, 1, .5, .5, .5, .5, 1, 1, .5, .5, 1, .5, .5, 2.5 };
            double beat = 60.0 / 112, start = Now(), at = 0, t = 0, previous = 0;
            for (int i = 0; i < notes.Length && !_stopRequested && !_jumpToCredits && !_skipRequested; i++)
            {
                double target = NoteHz(notes[i]), length = beats[i] * beat;
                double sounding = (i == 5 || i == 11 || i == 17) ? length * .86 : length;
                while (t < at + sounding && !_stopRequested && !_jumpToCredits && !_skipRequested)
                {
                    double age = t - at, frequency = target;
                    if (previous > 0 && age < .045) frequency = previous * Math.Pow(target / previous, age / .045);
                    if (age > .2) frequency *= Math.Pow(2, Math.Min(1, (age - .2) / .25) * .22 * Math.Sin(2 * Math.PI * 5.8 * age) / 12);
                    double step = Math.Max(1, Math.Round((age < .06 ? .02 : .045) * frequency)) / frequency;
                    Play(new[] { new Tone(frequency, 1) }, step * 1000, 1);
                    t += step; WaitUntil(start + t);
                }
                previous = (i == 5 || i == 11 || i == 17) ? 0 : target;
                at += length;
                if (t < at) { t = at; WaitUntil(start + t); }
            }
        }

        public static void Groove(string text, string voice)
        {
            const double bpm = 92, sixteenth = 15 / bpm;
            string[] patterns = { "X.........X..x..", "....X.......X...", "x.x.x.x.x.x.xxx." };
            double[] bass = { 110, 87.31, 130.81, 98 };
            Frame[] rap = Render(text, voice);
            var hits = new List<(double At, int Kind, double Accent)>();
            for (int i = 0; i < 64; i++)
                for (int kind = 0; kind < patterns.Length; kind++)
                {
                    char hit = patterns[kind][i % 16];
                    if (hit != '.') hits.Add((i * sixteenth, kind, hit == 'X' ? 1 : .65));
                }
            double start = Now();
            var ringing = new List<(double At, int Kind, double Accent)>();
            double t = 0, rapStart = 32 * sixteenth, end = 64 * sixteenth;
            int next = 0;
            while (t < end && !_stopRequested && !_jumpToCredits && !_skipRequested)
            {
                while (next < hits.Count && hits[next].At <= t + .0005) ringing.Add(hits[next++]);
                ringing.RemoveAll(hit => t - hit.At > .2);
                var tones = new List<Tone>();
                int stepIndex = (int)(t / sixteenth);
                int bar = stepIndex / 16;
                double carrier = bass[bar % bass.Length];
                int frameIndex = (int)((t - rapStart) / .010);
                Frame frame = t >= rapStart && frameIndex < rap.Length ? rap[frameIndex] : null;
                bool talking = frame != null && frame.Level > 0;
                if (talking && frame.Voiced) carrier = frame.F0;
                double step = 1 / carrier;
                if (talking)
                {
                    if (frame.Voiced)
                    {
                        double sum = Math.Max(frame.A1 + frame.A2 * 1.8, 1e-9);
                        tones.Add(new Tone(frame.F1, frame.Level * frame.A1 / sum));
                        tones.Add(new Tone(frame.F2, frame.Level * frame.A2 * 1.8 / sum));
                    }
                    else
                    {
                        step = .004;
                        for (int i = 0; i < 2; i++)
                            tones.Add(new Tone(2700 + Random.Shared.NextDouble() * 1600, frame.Level * .4));
                    }
                }
                else
                {
                    int lastBass = (stepIndex % 16) switch { >= 10 => 10, >= 6 => 6, _ => 0 };
                    double ageBass = t - (bar * 16 + lastBass) * sixteenth;
                    double envelope = (ageBass < .01 ? ageBass / .01 : 1) * (.25 + .75 * Math.Exp(-ageBass * 7));
                    foreach (double target in new[] { 880.0, 1320.0 })
                    {
                        double harmonic = Math.Max(1, Math.Round(target / carrier)) * carrier;
                        tones.Add(new Tone(harmonic, .45 * envelope * (target < 1000 ? .6 : .4)));
                    }
                }
                foreach (var hit in ringing)
                {
                    double age = t - hit.At;
                    double duck = talking ? new[] { .4, .25, 0.0 }[hit.Kind] : 1;
                    if (hit.Kind == 0 && age < .14)
                        tones.Add(new Tone(150 + 850 * Math.Exp(-age / .018),
                            duck * .9 * hit.Accent * 1.3 * Math.Exp(-age / .05)));
                    else if (hit.Kind == 1 && age < .16)
                    {
                        double amplitude = duck * .9 * hit.Accent * Math.Exp(-age / .045);
                        tones.Add(new Tone(1300 + Random.Shared.NextDouble() * 2500, amplitude * .55));
                        tones.Add(new Tone(1300 + Random.Shared.NextDouble() * 2500, amplitude * .45));
                    }
                    else if (hit.Kind == 2 && age < .05 && duck > 0)
                        tones.Add(new Tone(3951, .9 * hit.Accent * .55 * Math.Exp(-age / .012)));
                }
                if (next < hits.Count)
                {
                    double untilHit = hits[next].At - t;
                    if (untilHit > .0035 && untilHit < step) step = untilHit;
                }
                tones.Sort((left, right) => right.Amplitude.CompareTo(left.Amplitude));
                if (tones.Count > 6) tones.RemoveRange(6, tones.Count - 6);
                double total = 0;
                foreach (Tone tone in tones) total += tone.Amplitude;
                if (total > .01) Play(tones.ToArray(), step * 1000, (float)Math.Min(1, total));
                t += step;
                WaitUntil(start + t);
            }
        }

        public static void Sparkle()
        {
            foreach (string note in new[] { "A5", "C6", "E6", "A6", "C7" })
            {
                if (_stopRequested) break;
                double frequency = NoteHz(note);
                double duration = Math.Round(.07 * frequency) / frequency;
                Play(new[] { new Tone(frequency, 1) }, duration * 1000, .9f);
                WaitUntil(Now() + duration);
            }
            double start = Now(), t = 0;
            while (t < .6 && !_stopRequested)
            {
                double duration = Math.Round(.02 * 3951) / 3951.0;
                Play(new[] { new Tone(3951, 1) }, duration * 1000, (float)Math.Exp(-t / .18));
                t += duration;
                WaitUntil(start + t);
            }
        }

        static double NoteHz(string note)
        {
            string names = "C C# D D# E F F# G G# A A# B";
            string[] list = names.Split(' ');
            int octave = note[note.Length - 1] - '0';
            string name = note.Substring(0, note.Length - 1);
            int semitone = Array.IndexOf(list, name) - 9 + (octave - 4) * 12;
            return 440 * Math.Pow(2, semitone / 12.0);
        }

        public static void StartTouch()
        {
            if (_registerContact == null || _unregisterContact == null || _deviceStart == null || _deviceStop == null)
                throw new InvalidOperationException("Touch input isn't available on this macOS version.");
            for (nint i = 0; i < CFArrayGetCount(_deviceList); i++)
            {
                IntPtr device = CFArrayGetValueAtIndex(_deviceList, i);
                if (_getDeviceId(device, out ulong id) != 0 || id != _motorDeviceId) continue;
                _contactDevice = device;
                _contactCallback = OnContact;
                _registerContact(device, _contactCallback);
                _deviceStart(device, 0);
                return;
            }
            throw new InvalidOperationException("The selected trackpad didn't accept touch input.");
        }

        static int OnContact(IntPtr device, IntPtr data, int count, double timestamp, int frame)
        {
            bool down = false;
            float x = 0, y = 0, size = 0;
            for (int i = 0; data != IntPtr.Zero && i < count; i++)
            {
                IntPtr record = IntPtr.Add(data, i * 96);
                int state = Marshal.ReadInt32(record, 20);
                if (state < 3 || state > 5) continue;
                down = true;
                x = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(record, 32)), 0);
                y = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(record, 36)), 0);
                size = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(record, 48)), 0);
            }
            lock (ContactLock) { _touchDown = down; _touchX = x; _touchY = y; _touchSize = size; }
            return 0;
        }

        public static bool TouchPlay()
        {
            if (_registerContact == null || _unregisterContact == null || _deviceStart == null || _deviceStop == null)
                return false;
            StartTouch();
            try
            {
                double deadline = Now() + 8;
                while (Now() < deadline && !TouchDown && !_stopRequested && !_jumpToCredits && !_skipRequested) Thread.Sleep(5);
                if (!TouchDown) return false;
                deadline = Now() + 12;
                double[] scale = { NoteHz("G5"), NoteHz("A5"), NoteHz("B5"), NoteHz("C6"), NoteHz("E6"),
                                   NoteHz("F6"), NoteHz("G6"), NoteHz("A6"), NoteHz("B6"), NoteHz("C7") };
                double current = scale[4], downAt = Now(), start = Now(), t = 0;
                bool lastDown = false;
                while (Now() < deadline && !_stopRequested && !_jumpToCredits && !_skipRequested)
                {
                    if (!TouchDown) { lastDown = false; Thread.Sleep(3); start = Now(); t = 0; continue; }
                    if (!lastDown) downAt = Now();
                    lastDown = true;
                    int index = Math.Clamp((int)(TouchX * scale.Length), 0, scale.Length - 1);
                    double target = scale[index];
                    current *= Math.Pow(target / current, .3);
                    double age = Now() - downAt;
                    double depth = .05 + .45 * Math.Clamp(TouchY, 0, 1);
                    double frequency = current * Math.Pow(2, depth * Math.Sin(2 * Math.PI * 6 * age) / 12);
                    double level = Math.Clamp(.3 + TouchSize * .8, .5, 1);
                    double step = Math.Max(1, Math.Round(.02 * frequency)) / frequency;
                    Play(new[] { new Tone(frequency, 1) }, step * 1000, (float)level);
                    t += step; WaitUntil(start + t);
                }
                return true;
            }
            finally
            {
                if (_contactDevice != IntPtr.Zero)
                {
                    _unregisterContact?.Invoke(_contactDevice, _contactCallback);
                    _deviceStop?.Invoke(_contactDevice);
                    _contactDevice = IntPtr.Zero;
                }
            }
        }

        public static void Close()
        {
            if (_closed) return;
            _closed = true;
            StopInput();
            _stopRequested = true;
            if (_cancelHandlerAdded)
            {
                Console.CancelKeyPress -= _cancelHandler;
                _cancelHandlerAdded = false;
            }
            if (_actuator != IntPtr.Zero)
            {
                _actuatorClose?.Invoke(_actuator);
                CFRelease(_actuator);
                _actuator = IntPtr.Zero;
            }
            if (_deviceList != IntPtr.Zero) { CFRelease(_deviceList); _deviceList = IntPtr.Zero; }
            if (_multiTouch != IntPtr.Zero) { NativeLibrary.Free(_multiTouch); _multiTouch = IntPtr.Zero; }
            if (_coreFoundation != IntPtr.Zero) { NativeLibrary.Free(_coreFoundation); _coreFoundation = IntPtr.Zero; }
        }
    }
}
