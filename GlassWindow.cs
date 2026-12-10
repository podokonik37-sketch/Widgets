using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Widgets;

// Основа любого виджета: безрамочное прозрачное окно. Стекло рисуется внутри него:
// размытый снимок экрана под виджетом + цветной или белый оттенок + тонкая светлая кромка.
public abstract class GlassWindow : Window
{
    protected readonly AppSettings Settings;
    protected readonly WidgetConfig Cfg;
    static int _slot;

    readonly Grid _root = new();
    readonly Border _bg = new();
    readonly Border _tint = new() { BorderBrush = Ui.Edge, BorderThickness = new Thickness(1) };
    readonly ImageBrush _brush = new() { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox };
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _lastMoved;
    volatile bool _hasBackdrop;
    Rect _cap; // участок экрана (в пикселях), снимок которого сейчас лежит в фоне
    public ulong CaptureHash;
    public bool Excluded;                      // скрыт ли виджет от захвата экрана (читает и пишет только поток фона)
    WriteableBitmap? _wb;
    BackdropFrame? _pending;
    public bool HasBackdrop => _hasBackdrop;
    UIElement? _body;
    double _baseW, _baseH;                     // размер виджета при масштабе 100 %

    // Менеджер просит обновить фон, когда виджет двигают.
    public event Action<GlassWindow>? Moved;

    public IntPtr Hwnd { get; private set; }   // запоминаем при создании окна, чтобы читать из любого потока
    public volatile bool Dirty;                // фон надо обновить

    protected UIElement Body
    {
        set
        {
            if (_body != null) _root.Children.Remove(_body);
            _body = value;
            _root.Children.Add(value);
        }
    }

    protected GlassWindow(string id, AppSettings settings, double width, double height)
    {
        Settings = settings;
        Cfg = settings.Get(id);
        _baseW = width;
        _baseH = height;

        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        Width = width;
        Height = height;
        WindowStartupLocation = WindowStartupLocation.Manual;

        double left = Cfg.Left ?? 80;
        double top = Cfg.Top ?? (80 + 150 * (_slot++ % 5));
        // не даём окну оказаться за пределами экрана (например, после отключения монитора)
        Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60);
        Top = Math.Clamp(top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60);

        RenderOptions.SetBitmapScalingMode(_brush, BitmapScalingMode.HighQuality);
        _root.Children.Add(_bg);
        _root.Children.Add(_tint);
        Content = _root;

        LocationChanged += (_, _) =>
        {
            UpdateView(); // фон сразу едет вместе с виджетом, без задержки
            if (_clock.ElapsedMilliseconds - _lastMoved < 50) return;
            _lastMoved = _clock.ElapsedMilliseconds;
            Moved?.Invoke(this);
        };

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            DragMove(); // возвращается, когда кнопку отпустили
            Cfg.Left = Left;
            Cfg.Top = Top;
            Settings.Save();
            Moved?.Invoke(this); // финальное обновление фона на новом месте
        };

        SourceInitialized += (_, _) => Hwnd = new WindowInteropHelper(this).Handle;

        var remove = new MenuItem { Header = "Убрать виджет" };
        remove.Click += (_, _) => { Cfg.Enabled = false; Settings.Save(); Close(); };
        ContextMenu = new ContextMenu { Items = { remove } };

        ApplyStyle();
    }

    // Виджет может сам стать больше или меньше (например, плеер с текстом песни).
    protected void SetBaseSize(double w, double h)
    {
        _baseW = w;
        _baseH = h;
        ApplyStyle();
    }

    // Свои данные виджета (текст заметок, список задач и т.п.), хранятся в настройках.
    protected string GetData(string key, string def = "") => Cfg.Data.TryGetValue(key, out var v) ? v : def;

    protected void SetData(string key, string value)
    {
        Cfg.Data[key] = value;
        Settings.Save();
    }

    // Новый кадр фона от потока снимков. Если интерфейс не успевает, лишние кадры отбрасываются.
    internal void PostFrame(BackdropFrame f)
    {
        if (Interlocked.Exchange(ref _pending, f) == null)
            Dispatcher.BeginInvoke(new Action(ApplyFrame));
    }

    void ApplyFrame()
    {
        var f = Interlocked.Exchange(ref _pending, null);
        if (f == null) return;
        if (_wb == null || _wb.PixelWidth != f.W || _wb.PixelHeight != f.H)
        {
            _wb = new WriteableBitmap(f.W, f.H, 96, 96, PixelFormats.Bgr32, null);
            _brush.ImageSource = _wb;
        }
        _wb.WritePixels(new Int32Rect(0, 0, f.W, f.H), f.Px, f.W * 4, 0);
        _cap = f.Cap;
        _bg.Background = _brush;
        _hasBackdrop = true;
        UpdateView();
    }

    // Показываем ту часть снимка, что сейчас под виджетом. Пока виджет двигают, фон скользит вместе с ним.
    void UpdateView()
    {
        if (!_hasBackdrop || _cap.Width <= 0 || _cap.Height <= 0) return;
        var wr = Backdrop.WindowRect(Hwnd);
        if (wr == null) return;
        var r = wr.Value;
        _brush.Viewbox = new Rect((r.X - _cap.X) / _cap.Width, (r.Y - _cap.Y) / _cap.Height,
                                  r.Width / _cap.Width, r.Height / _cap.Height);
    }

    // Применяет скругление и цвет из настроек. Можно вызывать в любой момент.
    public void ApplyStyle()
    {
        ApplyStyleCore();
        OnStyled();
    }

    // Виджет может подхватить свои настройки (например, плеер: размер и цвет текста песни).
    protected virtual void OnStyled() { }

    void ApplyStyleCore()
    {
        // размер: окно и всё его содержимое растягиваются вместе
        double k = Math.Clamp((Settings.Scale <= 0 ? 1 : Settings.Scale) * (Cfg.Scale <= 0 ? 1 : Cfg.Scale), 0.5, 3.0);
        bool resized = Math.Abs(Width - _baseW * k) > 0.5 || Math.Abs(Height - _baseH * k) > 0.5;
        Width = _baseW * k;
        Height = _baseH * k;
        _root.LayoutTransform = Math.Abs(k - 1) < 0.001 ? Transform.Identity : new ScaleTransform(k, k);

        // шрифт наследуют все тексты внутри окна
        if (!string.IsNullOrWhiteSpace(Settings.Font))
        {
            try { FontFamily = new FontFamily(Settings.Font); } catch { }
        }

        // рамка
        _tint.BorderThickness = new Thickness(Math.Clamp(Settings.BorderWidth, 0, 6));
        _tint.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(Settings.BorderAlpha * 255, 0, 255), 255, 255, 255));

        if (resized) Moved?.Invoke(this); // размер изменился, фон надо снять заново

        var radius = new CornerRadius(Settings.Corner);
        _bg.CornerRadius = radius;
        _tint.CornerRadius = radius;

        if (!_hasBackdrop)
            _bg.Background = new SolidColorBrush(Color.FromArgb(0x55, 0x20, 0x26, 0x38)); // пока нет снимка

        if (Cfg.UseColor)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(Cfg.Color);
                _tint.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(Cfg.Strength * 255, 0, 255), c.R, c.G, c.B));
                return;
            }
            catch { }
        }
        // без цвета стекло полностью прозрачное; "тёмное стекло" лишь слегка затемняет его
        _tint.Background = Settings.Dark ? new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)) : Brushes.Transparent;
    }
}
