using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

/// <summary>Petite croix affichée un instant pour dire où l'on est. Elle ne prend ni le clavier ni les clics.</summary>
internal sealed class HudWindow : Window
{
    private readonly Dictionary<Zone, Border> _cells = [];
    private readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center };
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
        Height = 170;

        var grid = new Grid { Width = 120, Height = 108 };
        for (var i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
        }
        foreach (var (zone, row, column) in new[] { (Zone.Up, 0, 1), (Zone.Left, 1, 0), (Zone.Center, 1, 1), (Zone.Right, 1, 2), (Zone.Down, 2, 1) })
        {
            var cell = new Border { Margin = new Thickness(3), CornerRadius = new CornerRadius(4) };
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
            _cells[zone] = cell;
        }

        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(grid);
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

    public void Flash(Zone current, PixelRect area)
    {
        foreach (var (zone, cell) in _cells)
            cell.Background = zone == current ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        _label.Text = ZoneMap.Label(current);

        Show();
        var handle = new WindowInteropHelper(this).Handle;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var x = area.X + (area.Width - (int)(Width * scale)) / 2;
        var y = area.Bottom - (int)((Height + 40) * scale);
        SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);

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
