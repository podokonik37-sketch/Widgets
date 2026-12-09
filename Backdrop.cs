using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Widgets;

// Готовый кадр размытого фона: пиксели (BGRX), размер и участок экрана, который он показывает.
sealed record BackdropFrame(byte[] Px, int W, int H, Rect Cap);

// Фон стекла = обои (в том числе живые, Wallpaper Engine) под виджетом.
// Снимок и размытие делаются в отдельном потоке: снимок уменьшается в 4 раза, размывается (это быстро),
// потом плавно увеличивается обратно до полного размера, поэтому фон гладкий и кадры считаются быстро.
// Пока поверх виджета лежит окно другой программы, снимок не делается: чужое окно не "застрянет" в стекле.
// Все виджеты на время снимка скрыты от захвата, поэтому они не попадают в фон друг другу.
static class Backdrop
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    const uint ExcludeFromCapture = 0x11; // Windows 10 версии 2004 и новее
    const int SrcCopy = 0x00CC0020;
    const int CaptureBlt = 0x40000000;    // захватывать и полупрозрачные окна
    const int Down = 4;                   // во сколько раз уменьшаем снимок перед размытием

    public static volatile int Blur = 6;          // сила размытия из настроек, 0..12
    public static volatile int IntervalMs = 66;   // как часто обновлять фон, 0 = не обновлять
    public static volatile bool Screenshots;      // true: виджеты видны на скриншотах (медленнее, прячем их только на момент снимка)

    static readonly object Lock = new();
    static readonly List<GlassWindow> Wins = new();
    static readonly AutoResetEvent Signal = new(false);
    static bool _loggedOk;

    static Backdrop()
    {
        var t = new Thread(Loop) { IsBackground = true, Name = "Backdrop", Priority = ThreadPriority.BelowNormal };
        t.Start();
    }

    public static void Add(GlassWindow w) { lock (Lock) Wins.Add(w); }
    public static void Remove(GlassWindow w) { lock (Lock) Wins.Remove(w); }

    // Попросить обновить фон одного виджета (например, его двигают).
    public static void Request(GlassWindow w) { w.Dirty = true; Signal.Set(); }

    // Попросить обновить фон всех виджетов. Без force пропускаем, если идёт полноэкранная игра.
    public static void RequestAll(bool force)
    {
        if (!force && Busy()) return;
        MarkAll();
        Signal.Set();
    }

    static void MarkAll() { lock (Lock) foreach (var w in Wins) w.Dirty = true; }

    // Положение окна на экране в пикселях.
    public static Rect? WindowRect(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return null;
        return new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    static bool Busy()
    {
        try { return SHQueryUserNotificationState(out int s) == 0 && (s == 2 || s == 3 || s == 4); }
        catch { return false; }
    }

    static void Loop()
    {
        int wait = 1;
        while (true)
        {
            int iv = IntervalMs;
            bool signaled = iv <= 0 ? Signal.WaitOne() : Signal.WaitOne(Math.Max(1, wait));
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                if (!signaled && iv > 0)
                {
                    if (Busy()) { wait = 500; continue; } // полноэкранная игра: не тратим ресурсы
                    MarkAll();
                }
                List<GlassWindow> todo;
                lock (Lock) todo = Wins.Where(w => w.Dirty).ToList();
                foreach (var w in todo) w.Dirty = false;
                if (todo.Count > 0) Process(todo, Blur);
            }
            catch (Exception e) { Log.Once("ошибка снимка: " + e); }
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            wait = (int)Math.Max(1, iv - ms); // стараемся выдерживать нужную частоту кадров
        }
    }

    // На старых версиях Windows 10 скрыть виджет от захвата нельзя. Тогда он попадал бы в собственный снимок
    // вместе со своим цветом, и цвет накладывался бы заново на каждом кадре. В этом случае снимаем экран
    // без флага CAPTUREBLT: полупрозрачные (слоистые) окна, в том числе наши виджеты, в снимок не попадают.
    static volatile bool _cantExclude;

    static void Exclude(GlassWindow w, bool on)
    {
        if (on == w.Excluded) return;
        if (_cantExclude) return;
        if (SetWindowDisplayAffinity(w.Hwnd, on ? ExcludeFromCapture : 0u)) w.Excluded = on;
        else
        {
            int err = Marshal.GetLastWin32Error();
            if (on)
            {
                _cantExclude = true;
                Log.Once("SetWindowDisplayAffinity не сработал (ошибка " + err + "), снимаю фон без полупрозрачных окон");
            }
            else Log.Once("SetWindowDisplayAffinity (снятие) не сработал, ошибка " + err);
        }
    }

    static void Process(List<GlassWindow> todo, int blur)
    {
        GlassWindow[] all;
        lock (Lock) all = Wins.Where(w => w.Hwnd != IntPtr.Zero).ToArray();
        if (all.Length == 0) return;
        var mine = new HashSet<IntPtr>(all.Select(w => w.Hwnd));

        // окно другой программы лежит поверх виджета: оставляем прежний чистый фон
        var jobs = todo.Where(w => mine.Contains(w.Hwnd) && !(w.HasBackdrop && CoveredByWindow(w.Hwnd, mine))).ToList();
        if (jobs.Count == 0) return;

        bool toggle = Screenshots;
        foreach (var w in all) Exclude(w, true); // все виджеты скрыты от захвата, чтобы не попадать в фон друг другу
        try
        {
            if (toggle) DwmFlush(); // ждём, пока система применит скрытие
            foreach (var w in jobs)
            {
                var f = Grab(w, blur);
                if (f == null) continue;
                w.PostFrame(f);
                if (!_loggedOk) { _loggedOk = true; Log.Once("снимок фона сделан"); }
            }
        }
        finally
        {
            if (toggle) foreach (var w in all) Exclude(w, false);
        }
    }

    // Есть ли над виджетом (выше по порядку окон) видимое окно, которое его перекрывает.
    // Свои виджеты не считаются, а остальные окна приложения (например, каталог) считаются.
    static bool CoveredByWindow(IntPtr hwnd, HashSet<IntPtr> mine)
    {
        if (!GetWindowRect(hwnd, out var me)) return false;
        var sb = new StringBuilder(64);

        for (IntPtr w = GetWindow(hwnd, 3); w != IntPtr.Zero; w = GetWindow(w, 3)) // 3 = окно выше
        {
            if (mine.Contains(w)) continue;
            if (!IsWindowVisible(w) || IsIconic(w)) continue;
            if (DwmGetWindowAttribute(w, 14, out int cloaked, 4) == 0 && cloaked != 0) continue; // скрытые окна
            if ((GetWindowLong(w, -20) & 0x20) != 0) continue; // сквозные для мыши (оверлеи)

            sb.Clear();
            GetClassName(w, sb, 64);
            var cls = sb.ToString();
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "SysShadow") continue;

            if (!GetWindowRect(w, out var o) || o.Right <= o.Left || o.Bottom <= o.Top) continue;
            if (o.Left < me.Right && o.Right > me.Left && o.Top < me.Bottom && o.Bottom > me.Top)
                return true;
        }
        return false;
    }

    static BackdropFrame? Grab(GlassWindow win, int blurSetting)
    {
        var wr = WindowRect(win.Hwnd);
        if (wr == null || wr.Value.Width <= 0 || wr.Value.Height <= 0) return null;
        var r = wr.Value;

        double scale = 1;
        try { scale = GetDpiForWindow(win.Hwnd) / 96.0; } catch { }
        if (scale < 1) scale = 1;
        int radiusFull = (int)Math.Round(blurSetting * 4 * scale);   // радиус размытия в пикселях экрана
        int radius = (int)Math.Round(blurSetting * scale);           // он же на уменьшенном снимке
        int pad = Math.Max(48, radiusFull + 8);                      // запас вокруг виджета

        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        int x0 = Math.Max((int)r.Left - pad, vs.Left), y0 = Math.Max((int)r.Top - pad, vs.Top);
        int x1 = Math.Min((int)r.Right + pad, vs.Right), y1 = Math.Min((int)r.Bottom + pad, vs.Bottom);
        int cw = x1 - x0, ch = y1 - y0;
        int sw = cw / Down, sh = ch / Down;
        if (sw < 2 || sh < 2) { Log.Once("снимок фона не получился (пустая область)"); return null; }

        var fmt = System.Drawing.Imaging.PixelFormat.Format32bppRgb;
        using var bmp = new System.Drawing.Bitmap(cw, ch, fmt);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            IntPtr dst = g.GetHdc();
            IntPtr scr = GetDC(IntPtr.Zero);
            try { BitBlt(dst, 0, 0, cw, ch, scr, x0, y0, _cantExclude ? SrcCopy : SrcCopy | CaptureBlt); }
            finally { ReleaseDC(IntPtr.Zero, scr); g.ReleaseHdc(dst); }
        }

        int stride = cw * 4;
        var px = new byte[stride * ch];
        var bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, cw, ch),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, fmt);
        try
        {
            for (int y = 0; y < ch; y++)
                Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), px, y * stride, stride);
        }
        finally { bmp.UnlockBits(bd); }

        // уменьшаем усреднением блоков Down x Down
        var small = new byte[sw * sh * 4];
        int area = Down * Down;
        for (int y = 0; y < sh; y++)
        {
            for (int x = 0; x < sw; x++)
            {
                int b = 0, gg = 0, rr = 0;
                for (int fy = 0; fy < Down; fy++)
                {
                    int row = (y * Down + fy) * stride + x * Down * 4;
                    for (int fx = 0; fx < Down; fx++)
                    {
                        int i = row + fx * 4;
                        b += px[i]; gg += px[i + 1]; rr += px[i + 2];
                    }
                }
                int o = (y * sw + x) * 4;
                small[o] = (byte)(b / area);
                small[o + 1] = (byte)(gg / area);
                small[o + 2] = (byte)(rr / area);
                small[o + 3] = 255;
            }
        }

        // Если фон под виджетом не изменился (статичные обои), дальше не считаем: экономим процессор.
        ulong h = 1469598103934665603UL ^ (ulong)(radius * 31 + x0 * 7 + y0 * 13 + cw * 17 + ch * 19);
        for (int i = 0; i < small.Length; i++) h = (h ^ small[i]) * 1099511628211UL;
        if (win.HasBackdrop && h == win.CaptureHash) return null;
        win.CaptureHash = h;

        BoxBlur(small, sw, sh, radius);
        Upscale(small, sw, sh, px, cw, ch); // результат пишем в тот же массив px
        return new BackdropFrame(px, cw, ch, new Rect(x0, y0, cw, ch));
    }

    // Плавное (билинейное) увеличение размытого снимка до полного размера.
    static void Upscale(byte[] small, int sw, int sh, byte[] dst, int cw, int ch)
    {
        Parallel.For(0, ch, y =>
        {
            float fy = (y + 0.5f) / Down - 0.5f;
            int ya = (int)Math.Floor(fy);
            float ty = fy - ya;
            int yb = Math.Clamp(ya + 1, 0, sh - 1);
            ya = Math.Clamp(ya, 0, sh - 1);
            for (int x = 0; x < cw; x++)
            {
                float fx = (x + 0.5f) / Down - 0.5f;
                int xa = (int)Math.Floor(fx);
                float tx = fx - xa;
                int xb = Math.Clamp(xa + 1, 0, sw - 1);
                xa = Math.Clamp(xa, 0, sw - 1);
                int o = (y * cw + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    float top = small[(ya * sw + xa) * 4 + c] * (1 - tx) + small[(ya * sw + xb) * 4 + c] * tx;
                    float bot = small[(yb * sw + xa) * 4 + c] * (1 - tx) + small[(yb * sw + xb) * 4 + c] * tx;
                    dst[o + c] = (byte)(top * (1 - ty) + bot * ty + 0.5f);
                }
                dst[o + 3] = 255;
            }
        });
    }

    // Три прохода по горизонтали и вертикали дают мягкое размытие, близкое к гауссовому.
    static void BoxBlur(byte[] px, int w, int h, int r)
    {
        if (r <= 0) return;
        var tmp = new byte[px.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            Pass(px, tmp, w, h, r, true);
            Pass(tmp, px, w, h, r, false);
        }
    }

    static void Pass(byte[] src, byte[] dst, int w, int h, int r, bool horizontal)
    {
        int len = horizontal ? w : h;
        int lines = horizontal ? h : w;
        int along = horizontal ? 4 : w * 4;
        int perLine = horizontal ? w * 4 : 4;
        int win = 2 * r + 1;

        void Line(int line)
        {
            int b = line * perLine;
            for (int c = 0; c < 3; c++) // три цвета, прозрачность не нужна
            {
                int sum = 0;
                for (int k = -r; k <= r; k++)
                    sum += src[b + Math.Clamp(k, 0, len - 1) * along + c];
                for (int i = 0; i < len; i++)
                {
                    dst[b + i * along + c] = (byte)(sum / win);
                    int add = Math.Min(i + r + 1, len - 1);
                    int sub = Math.Max(i - r, 0);
                    sum += src[b + add * along + c] - src[b + sub * along + c];
                }
            }
        }

        // на маленьких снимках параллельность не нужна
        if (len * lines < 30000) { for (int l = 0; l < lines; l++) Line(l); }
        else Parallel.For(0, lines, Line);
    }
}
