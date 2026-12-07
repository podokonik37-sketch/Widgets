using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

// Показатели читаются напрямую у Windows, без тяжёлых библиотек.
static class SysStats
{
    [StructLayout(LayoutKind.Sequential)]
    struct FILETIME { public uint Low; public uint High; }

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [StructLayout(LayoutKind.Sequential)]
    class MemStatus
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MemStatus));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx([In, Out] MemStatus buffer);

    static ulong To(FILETIME f) => ((ulong)f.High << 32) | f.Low;

    static ulong _pi, _pk, _pu;
    static bool _has;

    // Диспетчер задач берёт CPU из счётчика "% Processor Utility" (учитывает частоту процессора).
    // Счётчик создаём в фоне, потому что первое создание небыстрое. Пока он не готов
    // (или если его нет в системе), считаем по старому способу.
    static volatile PerformanceCounter? _utility;
    static bool _initStarted;

    public static void Init()
    {
        if (_initStarted) return; // виджет могут добавлять и убирать, счётчик нужен один
        _initStarted = true;
        Task.Run(() =>
        {
            try
            {
                var c = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true);
                c.NextValue(); // первое чтение только запоминает точку отсчёта
                _utility = c;
            }
            catch (Exception ex)
            {
                Log.Once("Счётчик CPU как в диспетчере недоступен, считаю по-старому: " + ex.Message);
            }
        });
    }

    public static double Cpu()
    {
        double fallback = CpuByTimes(); // держим точку отсчёта свежей, чтобы запасной способ всегда был готов
        var c = _utility;
        if (c != null)
        {
            try { return Math.Clamp(c.NextValue(), 0, 100); }
            catch (Exception ex)
            {
                _utility = null;
                Log.Once("Счётчик CPU перестал отвечать, считаю по-старому: " + ex.Message);
            }
        }
        return fallback;
    }

    static double CpuByTimes()
    {
        if (!GetSystemTimes(out var i, out var k, out var u)) return 0;
        ulong I = To(i), K = To(k), U = To(u);
        double r = 0;
        if (_has)
        {
            ulong dIdle = I - _pi;
            ulong dTotal = (K - _pk) + (U - _pu); // kernel уже включает простой
            r = dTotal == 0 ? 0 : (dTotal - dIdle) * 100.0 / dTotal;
        }
        _pi = I; _pk = K; _pu = U; _has = true;
        return Math.Clamp(r, 0, 100);
    }

    // Как в диспетчере: "Используется" = всего минус доступно (точнее целого процента из системы).
    public static double Ram()
    {
        var m = new MemStatus();
        if (!GlobalMemoryStatusEx(m) || m.ullTotalPhys == 0) return 0;
        return (m.ullTotalPhys - m.ullAvailPhys) * 100.0 / m.ullTotalPhys;
    }

    public static double Disk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var d = new DriveInfo(root);
            return (d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize;
        }
        catch { return 0; }
    }
}

public sealed class SystemMonitorWidget : GlassWindow
{
    readonly MeterRow _cpu = new("CPU");
    readonly MeterRow _ram = new("RAM");
    readonly MeterRow _disk = new("Диск");
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public SystemMonitorWidget(AppSettings settings) : base("monitor", settings, 260, 140)
    {
        _ram.Margin = new Thickness(0, 10, 0, 0);
        _disk.Margin = new Thickness(0, 10, 0, 0);
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _cpu, _ram, _disk }
        });

        SysStats.Init();
        SysStats.Cpu(); // первое чтение только запоминает точку отсчёта
        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        Update();
        _timer.Start();
    }

    void Update()
    {
        _cpu.Set(SysStats.Cpu());
        _ram.Set(SysStats.Ram());
        _disk.Set(SysStats.Disk());
    }
}
