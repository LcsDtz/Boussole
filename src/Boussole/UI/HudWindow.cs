using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

/// <summary>Petite croix affichée un instant pour dire où l'on est. Elle ne prend ni le clavier ni les clics.</summary>
internal sealed class HudWindow : Window
{
    private const double CellWidth = 40;
    private const double CellHeight = 30;

    private readonly Rectangle _view = new()
    {
        Width = CellWidth - 4,
        Height = CellHeight - 4,
        RadiusX = 4,
        RadiusY = 4,
        Fill = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
        Stroke = Brushes.White,
        StrokeThickness = 2,
    };
    private readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Dictionary<Zone, Rectangle> _cells = [];
    private readonly TextBlock _lock = new() { Text = "🔒", FontSize = 14, Foreground = Brushes.White, Width = CellWidth, TextAlignment = TextAlignment.Center };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(900) };

    public HudWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Width = 160;
        Height = 150;

        var map = new Canvas { Width = CellWidth * 3, Height = CellHeight * 3 };
        foreach (var zone in Enum.GetValues<Zone>())
        {
            var (x, y) = ZoneMap.Offset(zone);
            var cell = new Rectangle
            {
                Width = CellWidth - 4,
                Height = CellHeight - 4,
                RadiusX = 4,
                RadiusY = 4,
                Fill = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            };
            Canvas.SetLeft(cell, (x + 1) * CellWidth + 2);
            Canvas.SetTop(cell, (y + 1) * CellHeight + 2);
            map.Children.Add(cell);
            _cells[zone] = cell;
        }
        map.Children.Add(_view);
        Canvas.SetLeft(_lock, CellWidth);
        Canvas.SetTop(_lock, CellHeight + 5);
        map.Children.Add(_lock);

        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(map);
        content.Children.Add(_label);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x11, 0x18, 0x27)),
            CornerRadius = new CornerRadius(12),
            Child = content,
        };

        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Hide();
        };
    }

    /// <summary>Montre ce que l'écran regarde sur la croix, y compris à cheval entre deux écrans.</summary>
    public void Flash(Camera camera, AppConfig config, PixelRect area)
    {
        // Les côtés désactivés s'effacent ; le cadenas dit que le milieu ne bouge pas.
        foreach (var (zone, cell) in _cells) cell.Opacity = config.IsOpen(zone) ? 1 : 0.2;
        _lock.Visibility = config.LockCenter ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(_view, (camera.X + 1) * CellWidth + 2);
        Canvas.SetTop(_view, (camera.Y + 1) * CellHeight + 2);
        _label.Text = ZoneMap.Label(camera.Nearest);

        if (!IsVisible)
        {
            Show();
            var handle = new WindowInteropHelper(this).Handle;
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var x = area.X + (area.Width - (int)(Width * scale)) / 2;
            var y = area.Bottom - (int)((Height + 40) * scale);
            SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }

        _timer.Stop();
        _timer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var style = (long)GetWindowLongPtr(handle, GWL_EXSTYLE);
        SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)(style | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW));
    }
}
