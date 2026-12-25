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
        RadiusX = 6,
        RadiusY = 6,
        Fill = new SolidColorBrush(Color.FromArgb(0xB0, 0xF5, 0x90, 0xB4)),
        Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0xD0, 0xE0)),
        StrokeThickness = 2,
    };
    private readonly TextBlock _label = new()
    {
        Foreground = Brushes.White,
        FontSize = 15,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        MaxHeight = 42,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(10, 6, 10, 0),
    };
    private readonly Dictionary<Zone, Rectangle> _cells = [];
    private readonly TextBlock _lock = new()
    {
        Text = "\uE72E",
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = 14,
        Foreground = Brushes.White,
        Width = CellWidth,
        TextAlignment = TextAlignment.Center,
    };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(900) };

    /// <summary>Le dessin seul, pour la démonstration.</summary>
    internal FrameworkElement Card { get; }

    public HudWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Width = 220;
        Height = 164;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var map = new Canvas { Width = CellWidth * 3, Height = CellHeight * 3 };
        foreach (var zone in Enum.GetValues<Zone>())
        {
            var (x, y) = ZoneMap.Offset(zone);
            var cell = new Rectangle
            {
                Width = CellWidth - 4,
                Height = CellHeight - 4,
                RadiusX = 6,
                RadiusY = 6,
                Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xC9, 0xAE, 0xEF)),
            };
            Canvas.SetLeft(cell, (x + 1) * CellWidth + 2);
            Canvas.SetTop(cell, (y + 1) * CellHeight + 2);
            map.Children.Add(cell);
            _cells[zone] = cell;
        }
        map.Children.Add(_view);
        Canvas.SetLeft(_lock, CellWidth);
        Canvas.SetTop(_lock, CellHeight + 6);
        map.Children.Add(_lock);

        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(map);
        content.Children.Add(_label);
        Content = Card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x21, 0x12, 0x38)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xA9, 0x7F, 0xF0)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Child = content,
        };

        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Hide();
        };
    }

    /// <summary>Montre ce que l'écran regarde sur la croix, y compris à cheval entre deux écrans.</summary>
    public void Flash(Camera camera, AppConfig config, PixelRect area, string? message = null)
    {
        Set(camera, config, message);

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

    /// <summary>Met le dessin à jour sans montrer la fenêtre.</summary>
    internal void Set(Camera camera, AppConfig config, string? message = null)
    {
        // Les côtés désactivés s'effacent ; le cadenas dit que le milieu ne bouge pas.
        foreach (var (zone, cell) in _cells) cell.Opacity = config.IsOpen(zone) ? 1 : 0.2;
        _lock.Visibility = config.LockCenter ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(_view, (camera.X + 1) * CellWidth + 2);
        Canvas.SetTop(_view, (camera.Y + 1) * CellHeight + 2);
        _label.Text = message ?? ZoneMap.Label(camera.Nearest);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var style = (long)GetWindowLongPtr(handle, GWL_EXSTYLE);
        SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)(style | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW));
    }
}
