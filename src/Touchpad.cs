using System.Diagnostics;
using System.Runtime.InteropServices;
using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 정밀 터치패드(HID Digitizer / Touch Pad)의 Raw Input을 받아 손가락 프레임을 낸다.
/// 다른 창이 포커스여도 받도록 RIDEV_INPUTSINK로 등록한다 (메시지 전용 창은 INPUTSINK가 안 되므로 숨은 일반 창 사용).
/// 키보드 입력은 받지 않는다.
/// </summary>
internal sealed class Touchpad : NativeWindow, IDisposable
{
    private const ushort UsagePage_Digitizer = 0x0D, Usage_TouchPad = 0x05;
    private const ushort UsagePage_Generic = 0x01, Usage_X = 0x30, Usage_Y = 0x31;
    private const ushort Usage_TipSwitch = 0x42, Usage_ContactId = 0x51, Usage_ContactCount = 0x54;

    public event Action<TouchFrame>? Frame;

    private readonly Dictionary<IntPtr, Device?> _devices = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private sealed class Device
    {
        public required IntPtr Preparsed;              // GetRawInputDeviceInfo로 받은 버퍼 (해제 필요)
        public required Finger[] Fingers;
        public ushort ContactCountCollection;
        public bool HasContactCount;
        public FrameAssembler Assembler = new();
        public string Describe() => $"fingers={Fingers.Length} contactCount={(HasContactCount ? "yes" : "no")} "
            + string.Join(" ", Fingers.Select(f => $"[lc{f.Collection} x:{f.MinX}..{f.MaxX} y:{f.MinY}..{f.MaxY}]"));
    }

    private sealed record Finger(ushort Collection, int MinX, int MaxX, int MinY, int MaxY);

    public string DeviceSummary { get; private set; } = "(no report yet)";

    public Touchpad()
    {
        CreateHandle(new CreateParams { Caption = "SpaceSwipe.RawInput" });
        var rid = new[] { new RAWINPUTDEVICE {
            usUsagePage = UsagePage_Digitizer, usUsage = Usage_TouchPad,
            dwFlags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, hwndTarget = Handle } };
        if (!RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
            Log.Write($"RegisterRawInputDevices failed: {Marshal.GetLastWin32Error()}");
        else
            Log.Write("touchpad raw input registered");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT) {
            try { OnInput(m.LParam); }
            catch (Exception e) { Log.Write("raw input error: " + e.Message); }
        }
        base.WndProc(ref m);
    }

    private unsafe void OnInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)sizeof(RAWINPUTHEADER);
        uint size = 0;
        GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0)
            return;
        byte* buf = stackalloc byte[(int)size];
        if (GetRawInputData(hRawInput, RID_INPUT, (IntPtr)buf, ref size, headerSize) != size)
            return;
        var header = *(RAWINPUTHEADER*)buf;
        if (header.dwType != RIM_TYPEHID)
            return;
        var dev = GetDevice(header.hDevice);
        if (dev == null)
            return;
        // RAWHID: dwSizeHid, dwCount, 그 뒤에 보고서들
        uint sizeHid = *(uint*)(buf + headerSize);
        uint count = *(uint*)(buf + headerSize + 4);
        byte* reports = buf + headerSize + 8;
        double now = _clock.Elapsed.TotalMilliseconds;
        for (uint i = 0; i < count; i++) {
            var frame = Parse(dev, (IntPtr)(reports + i * sizeHid), sizeHid, now);
            if (frame != null)
                Frame?.Invoke(frame);
        }
    }

    private static TouchFrame? Parse(Device dev, IntPtr report, uint length, double now)
    {
        int contactCount = -1;
        if (dev.HasContactCount
            && HidP_GetUsageValue(HidP_Input, UsagePage_Digitizer, dev.ContactCountCollection, Usage_ContactCount, out uint cc, dev.Preparsed, report, length) == HIDP_STATUS_SUCCESS)
            contactCount = (int)cc;

        var slots = new List<Contact>(dev.Fingers.Length);
        var usages = new ushort[16];
        foreach (var f in dev.Fingers) {
            if (HidP_GetUsageValue(HidP_Input, UsagePage_Generic, f.Collection, Usage_X, out uint x, dev.Preparsed, report, length) != HIDP_STATUS_SUCCESS
                || HidP_GetUsageValue(HidP_Input, UsagePage_Generic, f.Collection, Usage_Y, out uint y, dev.Preparsed, report, length) != HIDP_STATUS_SUCCESS)
                continue;
            HidP_GetUsageValue(HidP_Input, UsagePage_Digitizer, f.Collection, Usage_ContactId, out uint id, dev.Preparsed, report, length);
            uint n = (uint)usages.Length;
            bool tip = false;
            if (HidP_GetUsages(HidP_Input, UsagePage_Digitizer, f.Collection, usages, ref n, dev.Preparsed, report, length) == HIDP_STATUS_SUCCESS)
                for (int k = 0; k < n; k++)
                    if (usages[k] == Usage_TipSwitch)
                        tip = true;
            slots.Add(new Contact((int)id,
                Normalize((int)x, f.MinX, f.MaxX), Normalize((int)y, f.MinY, f.MaxY), tip));
        }
        return dev.Assembler.Add(contactCount, slots, now);
    }

    private static double Normalize(int v, int min, int max) => max > min ? Math.Clamp((v - min) / (double)(max - min), 0, 1) : 0;

    private Device? GetDevice(IntPtr hDevice)
    {
        if (_devices.TryGetValue(hDevice, out var cached))
            return cached;
        Device? dev = null;
        try { dev = Describe(hDevice); }
        catch (Exception e) { Log.Write("device caps error: " + e.Message); }
        _devices[hDevice] = dev;
        DeviceSummary = dev?.Describe() ?? "unsupported device";
        Log.Write("touchpad device: " + DeviceSummary);
        return dev;
    }

    private static Device? Describe(IntPtr hDevice)
    {
        uint size = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
        if (size == 0)
            return null;
        IntPtr pre = Marshal.AllocHGlobal((int)size);
        if (GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, pre, ref size) == unchecked((uint)-1)) {
            Marshal.FreeHGlobal(pre);
            return null;
        }
        HidP_GetCaps(pre, out var caps);
        ushort n = caps.NumberInputValueCaps;
        var values = new HIDP_VALUE_CAPS[n];
        HidP_GetValueCaps(HidP_Input, values, ref n, pre);

        var xs = values.Where(v => v.UsagePage == UsagePage_Generic && v.Usage == Usage_X && v.IsRange == 0).ToDictionary(v => v.LinkCollection, v => v);
        var ys = values.Where(v => v.UsagePage == UsagePage_Generic && v.Usage == Usage_Y && v.IsRange == 0).ToDictionary(v => v.LinkCollection, v => v);
        var fingers = xs.Keys.Where(ys.ContainsKey).OrderBy(lc => lc)
            .Select(lc => new Finger(lc, xs[lc].LogicalMin, xs[lc].LogicalMax, ys[lc].LogicalMin, ys[lc].LogicalMax))
            .ToArray();
        if (fingers.Length == 0) {
            Marshal.FreeHGlobal(pre);
            return null;
        }
        var count = values.FirstOrDefault(v => v.UsagePage == UsagePage_Digitizer && v.Usage == Usage_ContactCount && v.IsRange == 0);
        return new Device {
            Preparsed = pre,
            Fingers = fingers,
            HasContactCount = count.Usage == Usage_ContactCount,
            ContactCountCollection = count.LinkCollection,
        };
    }

    public void Dispose()
    {
        foreach (var d in _devices.Values)
            if (d != null)
                Marshal.FreeHGlobal(d.Preparsed);
        _devices.Clear();
        DestroyHandle();
    }
}
