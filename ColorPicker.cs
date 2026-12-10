using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Widgets;

// Пипетка: на секунду "замораживает" экран, рядом с курсором показывает лупу и цвет точки.
// Клик выбирает цвет, Esc или правая кнопка отменяют.
sealed class ColorPicker : Window
{
    readonly BitmapSource _shot;
    readonly Action<Color?> _done;
    readonly Image _loupe = new() { Width = 130, Height = 130, Stretch = Stretch.Fill };
    readonly Border _swatch = new() { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 8, 0) };
    readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _box;
    readonly Canvas _canvas = new();
    Color _current = Colors.Black;
    bool _finished;

    // Снимает экран и открывает пипетку. Результат придёт в done (null, если отменили).
    public static void Pick(Action<Color?> done)
    {
        BitmapSource shot;
        System.Drawing.Rectangle vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        try
        {
            using var bmp = new System.Drawing.Bitmap(vs.Width, vs.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen(vs.X, vs.Y, 0, 0, bmp.Size);
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                shot = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgra32, null,
                    data.Scan0, data.Stride * bmp.Height, data.Stride);
            }
            finally { bmp.UnlockBits(data); }
            shot.Freeze();
        }
        catch (Exception ex)
        {
            Log.Once("пипетка: " + ex.Message);
            done(null);
            return;
        }
        new ColorPicker(shot, vs, done).Show();
    }

    ColorPicker(BitmapSource shot, System.Drawing.Rectangle vs, Action<Color?> done)
    {
        _shot = shot;
        _done = done;

        // размеры окна в единицах WPF: пикселей экрана делим на масштаб системы
        double sc = System.Windows.Forms.SystemInformation.PrimaryMonitorSize.Width / SystemParameters.PrimaryScreenWidth;
        if (sc <= 0.1) sc = 1;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = vs.X / sc;
        Top = vs.Y / sc;
        Width = vs.Width / sc;
        Height = vs.Height / sc;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;

        RenderOptions.SetBitmapScalingMode(_loupe, BitmapScalingMode.NearestNeighbor);

        var info = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        info.Children.Add(_swatch);
        info.Children.Add(_label);
        var stack = new StackPanel();
        stack.Children.Add(new Border
        {
            Width = 134,
            Height = 134,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = _loupe
        });
        stack.Children.Add(info);
        _box = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x16, 0x18, 0x22)),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = stack
        };

        // прицел в центре лупы: одна увеличенная точка
        var cross = new Border
        {
            Width = 10,
            Height = 10,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5),
            Background = Brushes.Transparent,
            IsHitTestVisible = false
        };

        var hint = new TextBlock
        {
            Text = "Нажми на нужный цвет. Esc: отмена.",
            Foreground = Brushes.White,
            FontSize = 14,
            Margin = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };
        var hintBox = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 14, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 24, 0, 0),
            IsHitTestVisible = false,
            Child = hint
        };
        hint.Margin = new Thickness(0);

        var root = new Grid();
        root.Children.Add(new Image { Source = shot, Stretch = Stretch.Fill });
        root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), IsHitTestVisible = false });
        root.Children.Add(_canvas);
        root.Children.Add(hintBox);
        _canvas.Children.Add(_box);
        Content = root;

        MouseMove += (_, e) => Track(e.GetPosition(this));
        MouseLeftButtonDown += (_, e) => { Track(e.GetPosition(this)); Finish(_current); };
        MouseRightButtonDown += (_, _) => Finish(null);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => Finish(null);   // закрыли иначе (например, Alt+F4): считаем отменой
    }

    void Track(Point pos)
    {
        int w = _shot.PixelWidth, h = _shot.PixelHeight;
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        int px = Math.Clamp((int)(pos.X / ActualWidth * w), 0, w - 1);
        int py = Math.Clamp((int)(pos.Y / ActualHeight * h), 0, h - 1);

        var buf = new byte[4];
        _shot.CopyPixels(new Int32Rect(px, py, 1, 1), buf, 4, 0);
        _current = Color.FromRgb(buf[2], buf[1], buf[0]);
        _swatch.Background = new SolidColorBrush(_current);
        _label.Text = "#" + _current.R.ToString("X2") + _current.G.ToString("X2") + _current.B.ToString("X2");

        // лупа: 13 на 13 пикселей вокруг курсора, увеличенные в десять раз
        const int N = 13;
        int x0 = Math.Clamp(px - N / 2, 0, Math.Max(0, w - N));
        int y0 = Math.Clamp(py - N / 2, 0, Math.Max(0, h - N));
        try { _loupe.Source = new CroppedBitmap(_shot, new Int32Rect(x0, y0, Math.Min(N, w), Math.Min(N, h))); } catch { }

        _box.Visibility = Visibility.Visible;
        _box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double bw = _box.DesiredSize.Width, bh = _box.DesiredSize.Height;
        double x = pos.X + 24, y = pos.Y + 24;
        if (x + bw > ActualWidth) x = pos.X - 24 - bw;
        if (y + bh > ActualHeight) y = pos.Y - 24 - bh;
        Canvas.SetLeft(_box, Math.Max(0, x));
        Canvas.SetTop(_box, Math.Max(0, y));
    }

    void Finish(Color? c)
    {
        if (_finished) return;
        _finished = true;
        try { Close(); } catch { }
        _done(c);
    }
}
