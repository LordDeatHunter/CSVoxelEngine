using System;
using Silk.NET.OpenAL;

namespace VoxelEngine.Audio;

/// <summary>
/// The process's one OpenAL Soft device and context, shared by every <see cref="AudioOutput"/>:
/// opened by the first <see cref="Acquire"/> and closed by the last <see cref="Release"/>. The
/// natives come from the Silk.NET.OpenAL.Soft.Native package (Windows, Linux and macOS), so the
/// game plays on every OS it runs on; a machine with no device makes <see cref="Acquire"/> throw. The context asks
/// OpenAL Soft for HRTF or forbids it (<see cref="SetHrtf"/>): binaural rendering that places a positional sound
/// (<see cref="SpatialVoices"/>) in front, behind, above or below over headphones, where plain panning only says
/// left or right. OpenAL Soft stays on the output it opened, so <see cref="FollowDefaultOutput"/> moves it along when
/// the player switches to another one.
/// </summary>
internal static unsafe class AudioDevice
{
    // ALC_SOFT_HRTF: the context attribute (ALC_TRUE asks for HRTF, ALC_FALSE forbids it) and the status query
    private const int AlcHrtfSoft = 0x1992;
    private const int AlcHrtfStatusSoft = 0x1993;
    private const string HrtfExtension = "ALC_SOFT_HRTF";
    // ALC_ENUMERATE_ALL_EXT: asked of no device, it lists the outputs afresh with the system's default first
    private const int AlcAllDevicesSpecifier = 0x1013;
    // ALC_EXT_disconnect: 0 once the output is gone (unplugged, switched off)
    private const int AlcConnected = 0x313;

    private static readonly object Gate = new();
    private static volatile bool _hrtf = true;
    private static ALContext? _alc;
    private static AL? _al;
    private static Device* _device;
    private static Context* _context;
    private static int _users;
    // The system's default output when the device was last opened on it
    private static string _defaultOutput = "";
    // Set while the default output refuses to open: when to try it again
    private static long? _retryAt;

    /// <summary>The AL API with the shared context current, opening the device on first use.</summary>
    public static AL Acquire()
    {
        lock (Gate)
        {
            if (_users == 0) Open();
            _users++;
            return _al!;
        }
    }

    /// <summary>Drops one <see cref="Acquire"/>; the last one closes the device.</summary>
    public static void Release()
    {
        lock (Gate)
        {
            if (_users == 0) return;
            if (--_users == 0) Close();
        }
    }

    private static void Open()
    {
        _alc = ALContext.GetApi(soft: true);
        _al = AL.GetApi(soft: true);
        _defaultOutput = DefaultOutputName();
        // An empty name opens the system's default output.
        _device = _alc.OpenDevice("");
        if (_device == null)
        {
            Close();
            throw new InvalidOperationException("no audio output device could be opened");
        }

        var attributes = stackalloc int[] { AlcHrtfSoft, _hrtf ? 1 : 0, 0 };
        _context = _alc.CreateContext(_device, attributes);
        if (_context == null || !_alc.MakeContextCurrent(_context))
        {
            Close();
            throw new InvalidOperationException("the audio device refused a context");
        }
        LogHrtf();
    }

    /// <summary>
    /// Asks for HRTF (3D audio for headphones) or forbids it. Before the device opens this is what it opens with; an
    /// open device is reset in place (<c>alcResetDeviceSOFT</c>), with every stream and voice playing on.
    /// </summary>
    public static void SetHrtf(bool enabled)
    {
        // Asked every frame, so an unchanged setting must not wait for a switch of the output in progress
        if (_hrtf == enabled) return;
        lock (Gate)
        {
            _hrtf = enabled;
            if (_device == null || _alc == null || !_alc.IsExtensionPresent(_device, HrtfExtension)) return;
            var reset = (delegate* unmanaged[Cdecl]<Device*, int*, byte>)_alc.GetProcAddress(_device, "alcResetDeviceSOFT");
            if (reset == null) return;
            var attributes = stackalloc int[] { AlcHrtfSoft, enabled ? 1 : 0, 0 };
            if (reset(_device, attributes) == 0)
                Log.Warn("Audio: the device refused to switch 3D audio (HRTF)");
            LogHrtf();
        }
    }

    /// <summary>
    /// Moves the open device to the system's default output when that changed or the current output is gone
    /// (<c>alcReopenDeviceSOFT</c>), with every stream and voice playing on. An output that does not open, such as a
    /// headset still connecting, is tried again after <see cref="AudioConfig.OutputRetryMilliseconds"/> (every try
    /// interrupts the sound). Listing the outputs may take milliseconds, so this belongs on the audio thread.
    /// </summary>
    public static void FollowDefaultOutput()
    {
        // On Linux the sound server moves the stream by itself
        if (OperatingSystem.IsLinux()) return;
        lock (Gate)
        {
            if (_device == null || _alc == null || Environment.TickCount64 < _retryAt) return;
            var output = DefaultOutputName();
            if (output.Length == 0) return;
            if (output == _defaultOutput && IsConnected()) return;

            var reopen = (delegate* unmanaged[Cdecl]<Device*, byte*, int*, byte>)_alc.GetProcAddress(_device, "alcReopenDeviceSOFT");
            if (reopen == null) return;
            var attributes = stackalloc int[] { AlcHrtfSoft, _hrtf ? 1 : 0, 0 };
            // It also reports success for an output that opened but would not start, which then counts as disconnected
            if (reopen(_device, null, attributes) == 0 || !IsConnected())
            {
                if (_retryAt == null) Log.Warn($"Audio: could not switch to the output '{output}', trying again");
                _retryAt = Environment.TickCount64 + AudioConfig.OutputRetryMilliseconds;
                return;
            }
            _retryAt = null;
            _defaultOutput = output;
            Log.WriteLine($"Audio: now playing on '{output}'");
            LogHrtf();
        }
    }

    private static bool IsConnected()
    {
        var connected = 1;
        _alc!.GetContextProperty(_device, (GetContextInteger)AlcConnected, 1, &connected);
        return connected != 0;
    }

    private static string DefaultOutputName() =>
        _alc!.GetContextProperty(null, (GetContextString)AlcAllDevicesSpecifier) ?? "";

    // What the device made of the request: OpenAL Soft may deny HRTF (an output format it cannot render on)
    private static void LogHrtf()
    {
        if (!_alc!.IsExtensionPresent(_device, HrtfExtension))
        {
            Log.WriteLine("Audio: 3D audio (HRTF) is not supported by this OpenAL; sounds are panned only");
            return;
        }
        int status;
        _alc.GetContextProperty(_device, (GetContextInteger)AlcHrtfStatusSoft, 1, &status);
        var text = status switch
        {
            0 => "off",
            1 or 3 => "on",
            2 => "denied by the OpenAL configuration",
            4 => "on (headphones detected)",
            5 => "unavailable for this output format",
            _ => $"in an unknown state ({status})",
        };
        Log.WriteLine($"Audio: 3D audio (HRTF) {text}");
    }

    private static void Close()
    {
        if (_alc != null)
        {
            if (_context != null)
            {
                _alc.MakeContextCurrent(null);
                _alc.DestroyContext(_context);
            }

            if (_device != null) _alc.CloseDevice(_device);
        }

        _context = null;
        _device = null;
        _al?.Dispose();
        _alc?.Dispose();
        _al = null;
        _alc = null;
    }
}
