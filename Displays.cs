using System.Management;
using System.Runtime.InteropServices;

namespace Parlaklik;

/// <summary>Parlaklığı ayarlanabilen bir ekran.</summary>
internal abstract class DisplayDevice : IDisposable
{
    private readonly object _gate = new();
    private int _pending = -1;
    private bool _busy;

    public string Name { get; protected init; } = "";

    /// <summary>En son okunan / istenen değer (0-100).</summary>
    public int LastKnown { get; set; }

    protected abstract int ReadCore();
    protected abstract void WriteCore(int value);

    public int Read()
    {
        try { LastKnown = ReadCore(); } catch { /* son değeri koru */ }
        return LastKnown;
    }

    /// <summary>
    /// Değeri arka planda uygular. Slider sürüklenirken gelen ara değerler birleştirilir;
    /// donanıma yalnızca en güncel değer gider (DDC/CI yavaştır).
    /// </summary>
    public void Write(int value)
    {
        value = Math.Clamp(value, 0, 100);
        lock (_gate)
        {
            LastKnown = value;
            _pending = value;
            if (_busy) return;
            _busy = true;
        }

        Task.Run(() =>
        {
            while (true)
            {
                int v;
                lock (_gate)
                {
                    if (_pending < 0) { _busy = false; return; }
                    v = _pending;
                    _pending = -1;
                }
                try { WriteCore(v); } catch { /* bir sonraki denemede tekrar */ }
            }
        });
    }

    public virtual void Dispose() { }
}

/// <summary>Dizüstü dahili paneli (WMI üzerinden).</summary>
internal sealed class WmiDisplay : DisplayDevice
{
    private readonly string _instance;

    public WmiDisplay(string instance, string name)
    {
        _instance = instance;
        Name = name;
    }

    protected override int ReadCore()
    {
        using var searcher = new ManagementObjectSearcher(@"root\WMI",
            "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                if ((string)mo["InstanceName"] == _instance)
                    return Convert.ToInt32(mo["CurrentBrightness"]);
            }
        }
        return LastKnown;
    }

    protected override void WriteCore(int value)
    {
        using var cls = new ManagementClass(@"root\WMI", "WmiMonitorBrightnessMethods", null);
        foreach (ManagementObject mo in cls.GetInstances())
        {
            using (mo)
            {
                if ((string)mo["InstanceName"] == _instance)
                    mo.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)value });
            }
        }
    }
}

/// <summary>Harici monitör (DDC/CI üzerinden).</summary>
internal sealed class DdcDisplay : DisplayDevice
{
    private readonly object _io = new();
    private IntPtr _handle;
    private uint _min, _max;

    public DdcDisplay(IntPtr handle, uint min, uint max, string name)
    {
        _handle = handle;
        _min = min;
        _max = max <= min ? min + 100 : max;
        Name = name;
    }

    protected override int ReadCore()
    {
        lock (_io)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (Native.GetMonitorBrightness(_handle, out uint min, out uint cur, out uint max))
                {
                    _min = min;
                    _max = max <= min ? min + 100 : max;
                    return (int)Math.Round((cur - _min) * 100.0 / (_max - _min));
                }
                Thread.Sleep(40);
            }
        }
        return LastKnown;
    }

    protected override void WriteCore(int value)
    {
        lock (_io)
        {
            uint raw = (uint)Math.Round(_min + (_max - _min) * value / 100.0);
            if (!Native.SetMonitorBrightness(_handle, raw))
            {
                Thread.Sleep(40);
                Native.SetMonitorBrightness(_handle, raw);
            }
        }
    }

    public override void Dispose()
    {
        lock (_io)
        {
            if (_handle != IntPtr.Zero)
            {
                Native.DestroyPhysicalMonitor(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}

internal static class DisplayEnumerator
{
    public static List<DisplayDevice> Enumerate()
    {
        var list = new List<DisplayDevice>();

        // 1) Dahili panel(ler) — WMI
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI",
                "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
            int i = 0;
            foreach (ManagementObject mo in searcher.Get())
            {
                using (mo)
                {
                    i++;
                    var d = new WmiDisplay((string)mo["InstanceName"], i == 1 ? "Dahili ekran" : $"Dahili ekran {i}")
                    {
                        LastKnown = Convert.ToInt32(mo["CurrentBrightness"])
                    };
                    list.Add(d);
                }
            }
        }
        catch { /* WMI sınıfı yoksa (masaüstü PC) sorun değil */ }

        // 2) Harici monitörler — DDC/CI
        int ext = 0;
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref Native.RECT r, IntPtr data) =>
        {
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) || count == 0)
                return true;

            var arr = new Native.PHYSICAL_MONITOR[count];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(hMon, count, arr))
                return true;

            foreach (var pm in arr)
            {
                if (Native.GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out uint cur, out uint max))
                {
                    ext++;
                    string desc = pm.szPhysicalMonitorDescription?.Trim() ?? "";
                    string name = $"Harici ekran {ext}";
                    if (desc.Length > 0 && !desc.Contains("Generic", StringComparison.OrdinalIgnoreCase)
                        && !desc.Contains("Genel", StringComparison.OrdinalIgnoreCase))
                        name += $" ({desc})";

                    var d = new DdcDisplay(pm.hPhysicalMonitor, min, max, name);
                    d.LastKnown = max > min ? (int)Math.Round((cur - min) * 100.0 / (max - min)) : (int)cur;
                    list.Add(d);
                }
                else
                {
                    // DDC/CI desteklemiyor (veya dahili panel) — tutamacı bırak.
                    Native.DestroyPhysicalMonitor(pm.hPhysicalMonitor);
                }
            }
            return true;
        }, IntPtr.Zero);

        return list;
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [DllImport("user32.dll")]
    public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint min, out uint cur, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool SetMonitorBrightness(IntPtr hMonitor, uint value);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool DestroyPhysicalMonitor(IntPtr hMonitor);

    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr hIcon);
}
