using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public class CPHInline
{
    // ===== LIGHTS =====
    static readonly string[] LightIPs = { "192.168.0.X", "192.168.0.Y" }; // H618F, H6008
    const int GoveePort = 4003;                // Govee listens here
    const int GoveeReplyPort = 4002;           // Govee replies to status requests here
    const int StatusTimeoutMs = 1000;          // how long to wait for lights to report their state

    // ===== COLOUR =====
    const int R = 0, G = 200, B = 30;          // dark green (raise G for brighter, lower for darker)
    const int SpeakBrightness = 100;           // when you're talking
    const int SilentBrightness = 25;           // when you're quiet

    // ===== FALLBACK RESTORE (only used if a light doesn't report its state) =====
    const int RestoreR = 255, RestoreG = 180, RestoreB = 100;
    const int RestoreBrightness = 80;

    // ===== TIMING =====
    const int DurationSeconds = 120;            // override with arg %voiceLightSeconds%
    const int FlashCount = 3;                  // intro flashes, 0 to disable
    const int FlashMs = 150;

    // ===== MIC =====
    const string MicNameContains = "HyperX";   // part of the mic's name, blank = Windows default mic
    const float TalkThreshold = 0.06f;         // mic peak 0.0 to 1.0 that counts as speaking
    const int HoldMs = 250;                    // stay lit this long after you stop, avoids flicker between words
    const int PollMs = 40;                     // how often the mic level is checked
    const bool LogPeaks = true;                // logs mic name + loudest level each second, set false once calibrated

    static int running = 0;

    public bool Execute()
    {
        // Ignore if already running (backup to the redeem cooldown)
        if (Interlocked.Exchange(ref running, 1) == 1) return true;

        IAudioMeterInformation meter = null;
        try
        {
            int duration = DurationSeconds;
            if (CPH.TryGetArg("voiceLightSeconds", out int d) && d > 0) duration = d;

            meter = GetMicMeter();
            var saved = CaptureStates();

            using (var udp = new UdpClient())
            {
                Send(udp, TurnJson(true));
                Send(udp, ColourJson(R, G, B));
                Flash(udp);
                RunVoiceReactive(udp, meter, duration);
                Restore(udp, saved);
            }
        }
        catch (Exception ex)
        {
            CPH.LogError("[VoiceLights] " + ex.Message);
        }
        finally
        {
            if (meter != null) Marshal.ReleaseComObject(meter);
            Interlocked.Exchange(ref running, 0);
        }
        return true;
    }

    // Quick strobe at the start of the redeem
    void Flash(UdpClient udp)
    {
        for (int i = 0; i < FlashCount; i++)
        {
            Send(udp, BrightnessJson(100));
            Thread.Sleep(FlashMs);
            Send(udp, BrightnessJson(1));
            Thread.Sleep(FlashMs);
        }
    }

    // Bright when mic is loud, dim when quiet. Only sends on state change.
    void RunVoiceReactive(UdpClient udp, IAudioMeterInformation meter, int seconds)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(seconds);
        DateTime lastLoud = DateTime.MinValue;

        Send(udp, BrightnessJson(SilentBrightness));
        bool lit = false;
        float maxPeak = 0f;
        DateTime nextLog = DateTime.UtcNow.AddSeconds(1);

        while (DateTime.UtcNow < end)
        {
            float peak;
            meter.GetPeakValue(out peak);
            DateTime now = DateTime.UtcNow;

            if (LogPeaks)
            {
                if (peak > maxPeak) maxPeak = peak;
                if (now >= nextLog)
                {
                    CPH.LogInfo("[VoiceLights] loudest this second: " + maxPeak.ToString("0.000") + " (threshold " + TalkThreshold + ")");
                    maxPeak = 0f;
                    nextLog = now.AddSeconds(1);
                }
            }
            if (peak >= TalkThreshold) lastLoud = now;

            bool shouldLight = (now - lastLoud).TotalMilliseconds < HoldMs;
            if (shouldLight != lit)
            {
                Send(udp, BrightnessJson(shouldLight ? SpeakBrightness : SilentBrightness));
                lit = shouldLight;
            }

            Thread.Sleep(PollMs);
        }
    }

    // Put each light back how it was, or use the fallback if it never answered
    void Restore(UdpClient udp, Dictionary<string, LightState> saved)
    {
        foreach (var ip in LightIPs)
        {
            LightState st;
            if (saved.TryGetValue(ip, out st))
            {
                SendTo(udp, ip, ColourJson(st.R, st.G, st.B, st.Kelvin));
                SendTo(udp, ip, BrightnessJson(st.Brightness));
                if (!st.On) SendTo(udp, ip, TurnJson(false));
            }
            else
            {
                CPH.LogWarn("[VoiceLights] No saved state for " + ip + ", using fallback colour");
                SendTo(udp, ip, ColourJson(RestoreR, RestoreG, RestoreB));
                SendTo(udp, ip, BrightnessJson(RestoreBrightness));
            }
        }
    }

    // ===== SAVE CURRENT STATE =====
    class LightState
    {
        public bool On;
        public int Brightness, R, G, B, Kelvin;
    }

    // Ask every light for its status and collect the replies on port 4002
    Dictionary<string, LightState> CaptureStates()
    {
        var states = new Dictionary<string, LightState>();
        try
        {
            using (var listener = new UdpClient())
            using (var udp = new UdpClient())
            {
                listener.ExclusiveAddressUse = false;
                listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Client.Bind(new IPEndPoint(IPAddress.Any, GoveeReplyPort));
                listener.Client.ReceiveTimeout = 250;

                Send(udp, "{\"msg\":{\"cmd\":\"devStatus\",\"data\":{}}}");

                DateTime deadline = DateTime.UtcNow.AddMilliseconds(StatusTimeoutMs);
                while (states.Count < LightIPs.Length && DateTime.UtcNow < deadline)
                {
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        string json = Encoding.UTF8.GetString(listener.Receive(ref from));
                        var st = ParseStatus(json);
                        if (st != null) states[from.Address.ToString()] = st;
                    }
                    catch (SocketException) { } // timeout, keep waiting until deadline
                }
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn("[VoiceLights] Couldn't read light states: " + ex.Message);
        }
        return states;
    }

    LightState ParseStatus(string json)
    {
        if (!json.Contains("devStatus")) return null;
        return new LightState
        {
            On = ReadInt(json, "onOff") == 1,
            Brightness = Math.Max(1, ReadInt(json, "brightness")),
            R = ReadInt(json, "r"),
            G = ReadInt(json, "g"),
            B = ReadInt(json, "b"),
            Kelvin = ReadInt(json, "colorTemInKelvin")
        };
    }

    int ReadInt(string json, string field)
    {
        var m = Regex.Match(json, "\"" + field + "\"\\s*:\\s*(\\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    // ===== GOVEE LAN =====
    void Send(UdpClient udp, string json)
    {
        byte[] data = Encoding.UTF8.GetBytes(json);
        foreach (var ip in LightIPs) udp.Send(data, data.Length, ip, GoveePort);
    }

    void SendTo(UdpClient udp, string ip, string json)
    {
        byte[] data = Encoding.UTF8.GetBytes(json);
        udp.Send(data, data.Length, ip, GoveePort);
    }

    string TurnJson(bool on) =>
        "{\"msg\":{\"cmd\":\"turn\",\"data\":{\"value\":" + (on ? 1 : 0) + "}}}";

    string BrightnessJson(int value) =>
        "{\"msg\":{\"cmd\":\"brightness\",\"data\":{\"value\":" + value + "}}}";

    // kelvin 0 = use RGB colour, above 0 = white at that temperature
    string ColourJson(int r, int g, int b, int kelvin = 0) =>
        "{\"msg\":{\"cmd\":\"colorwc\",\"data\":{\"color\":{\"r\":" + r + ",\"g\":" + g + ",\"b\":" + b + "},\"colorTemInKelvin\":" + kelvin + "}}}";

    // ===== MIC LEVEL (Windows Core Audio, no references needed) =====
    const int eCapture = 1, eConsole = 0, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23, STGM_READ = 0;
    const ushort VT_LPWSTR = 31;
    static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
    static readonly PropertyKey PKEY_FriendlyName = new PropertyKey
    {
        fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
        pid = 14
    };

    IAudioMeterInformation GetMicMeter()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        IMMDevice device = null;

        if (LogPeaks) LogAllMics(enumerator);

        if (!string.IsNullOrEmpty(MicNameContains))
            device = FindMicByName(enumerator, MicNameContains);

        if (device == null)
            Check(enumerator.GetDefaultAudioEndpoint(eCapture, eConsole, out device), "default mic");

        CPH.LogInfo("[VoiceLights] Listening to mic: " + GetFriendlyName(device));

        Guid iid = IID_IAudioMeterInformation;
        object meter;
        Check(device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out meter), "mic meter");
        return (IAudioMeterInformation)meter;
    }

    IMMDevice FindMicByName(IMMDeviceEnumerator enumerator, string match)
    {
        IMMDeviceCollection devices;
        Check(enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out devices), "mic list");

        int count;
        devices.GetCount(out count);
        for (int i = 0; i < count; i++)
        {
            IMMDevice dev;
            devices.Item(i, out dev);
            string name = GetFriendlyName(dev);
            if (name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0) return dev;
        }
        CPH.LogWarn("[VoiceLights] Mic '" + match + "' not found, using default");
        return null;
    }

    // Lists every active mic in the log so you can pick the right name
    void LogAllMics(IMMDeviceEnumerator enumerator)
    {
        IMMDeviceCollection devices;
        if (enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out devices) != 0) return;
        int count;
        devices.GetCount(out count);
        for (int i = 0; i < count; i++)
        {
            IMMDevice dev;
            devices.Item(i, out dev);
            CPH.LogInfo("[VoiceLights] Available mic: " + GetFriendlyName(dev));
        }
    }

    string GetFriendlyName(IMMDevice dev)
    {
        IPropertyStore store;
        if (dev.OpenPropertyStore(STGM_READ, out store) != 0) return "";
        PropertyKey key = PKEY_FriendlyName;
        PropVariant pv;
        store.GetValue(ref key, out pv);
        string name = pv.vt == VT_LPWSTR ? Marshal.PtrToStringUni(pv.p) : "";
        PropVariantClear(ref pv);
        return name ?? "";
    }

    void Check(int hr, string what)
    {
        if (hr != 0) throw new Exception("Failed to get " + what + " (0x" + hr.ToString("X8") + ")");
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant pvar);

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}