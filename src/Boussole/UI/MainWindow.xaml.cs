using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Boussole.Core;
using Boussole.Native;
using Microsoft.Win32;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

/// <summary>La carte du plan, et le chef d'orchestre : raccourcis, souris, son, sauvegarde.</summary>
public partial class MainWindow : Window
{
    private readonly string _configPath;
    private readonly AppConfig _config;
    private readonly Win32WindowSystem _windows;
    private readonly Board _board;
    private readonly AudioMixer _mixer = new();
    private readonly Dictionary<Zone, ZoneCard> _cards = [];
    private readonly List<WindowRow> _rows = [];
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _edgeTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly EdgeDetector _edges = new();
    private readonly HudWindow _hud = new();
    private HotkeyManager? _hotkeys;
    private ForegroundWatcher? _watcher;
    private nint _handle;
    private string _signature = "";
    private bool _released;

    public MainWindow(string configPath)
    {
        InitializeComponent();
        _configPath = configPath;
        _config = ConfigStore.Load(configPath);
        _windows = new Win32WindowSystem(() => _config.ScreenName);
        _board = new Board(_windows, _config);

        BuildCards();
        BuildSettings();
        _board.Changed += OnBoardChanged;
        _refreshTimer.Tick += (_, _) => OnRefreshTick();
        _edgeTimer.Tick += (_, _) => OnEdgeTick();
        Loaded += OnLoaded;
    }

    /// <summary>Rend leur place aux fenêtres. Sans danger si appelé plusieurs fois.</summary>
    public void ReleaseWindows()
    {
        if (_released) return;
        _released = true;
        _refreshTimer.Stop();
        _edgeTimer.Stop();
        _watcher?.Dispose();
        _hotkeys?.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _board.RestoreAll();
        Save();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        _hotkeys = new HotkeyManager(_handle);
        _hotkeys.Pressed += OnHotkey;
        ApplyShortcuts();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        ReleaseWindows();
        _hud.Close();
        base.OnClosing(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _board.Refresh();
        _watcher = new ForegroundWatcher(window => _board.HandleActivated(window));
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _refreshTimer.Start();
        _edgeTimer.IsEnabled = _config.EdgeNavigation;
        RebuildRows();
        ShowMap();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        _board.Reapply();
        FillScreens();
    });

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Up: Navigate(Direction.Up); break;
            case HotkeyAction.Down: Navigate(Direction.Down); break;
            case HotkeyAction.Left: Navigate(Direction.Left); break;
            case HotkeyAction.Right: Navigate(Direction.Right); break;
            case HotkeyAction.Home: GoTo(Zone.Center); break;
            case HotkeyAction.Map: ToggleMap(); break;
        }
    }

    private void Navigate(Direction direction) => GoTo(ZoneMap.Move(_board.Current, direction));

    private void GoTo(Zone zone)
    {
        HideMap();
        if (zone != _board.Current) _board.GoTo(zone);
        _hud.Flash(_board.Current, _windows.WorkArea);
    }

    private void ShowMap()
    {
        WindowState = WindowState.Normal;
        _windows.Raise(_handle);
        _windows.Focus(_handle);
        UpdateRows();
    }

    private void HideMap() => WindowState = WindowState.Minimized;

    private void ToggleMap()
    {
        if (WindowState != WindowState.Minimized && _windows.Foreground == _handle) HideMap();
        else ShowMap();
    }

    private void OnRefreshTick()
    {
        _board.Refresh();
        if (WindowState != WindowState.Minimized) UpdateRows();
    }

    private void OnEdgeTick()
    {
        if (!GetCursorPos(out var cursor)) return;
        // Bouton gauche ou droit enfoncé : on est en train de faire glisser quelque chose.
        var buttonDown = GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0;
        var direction = _edges.Update(cursor.X, cursor.Y, _windows.Screen.Bounds, buttonDown,
            Environment.TickCount64, _config.EdgeDelayMs);
        if (direction is { } d) Navigate(d);
    }

    private void BuildCards()
    {
        (Zone Zone, int Row, int Column)[] places =
            [(Zone.Up, 0, 1), (Zone.Left, 1, 0), (Zone.Center, 1, 1), (Zone.Right, 1, 2), (Zone.Down, 2, 1)];
        foreach (var (zone, row, column) in places)
        {
            var card = new ZoneCard(zone, () => GoTo(zone), () => AddWindow(zone));
            Grid.SetRow(card, row);
            Grid.SetColumn(card, column);
            Map.Children.Add(card);
            _cards[zone] = card;
        }
    }

    private void BuildSettings()
    {
        foreach (var value in Enum.GetValues<HotkeyModifiers>())
            ModifiersBox.Items.Add($"{HotkeyManager.Label(value)} + flèches");
        ModifiersBox.SelectedIndex = (int)_config.Modifiers;
        ModifiersBox.SelectionChanged += (_, _) =>
        {
            _config.Modifiers = (HotkeyModifiers)ModifiersBox.SelectedIndex;
            ApplyShortcuts();
            Save();
        };

        FillScreens();
        ScreenBox.SelectionChanged += (_, _) =>
        {
            if (ScreenBox.SelectedItem is not ComboBoxItem { Tag: string name }) return;
            _config.ScreenName = name;
            _board.Reapply();
            Save();
            ShowMap();
        };

        EdgeBox.IsChecked = _config.EdgeNavigation;
        EdgeBox.Click += (_, _) =>
        {
            _config.EdgeNavigation = EdgeBox.IsChecked == true;
            _edgeTimer.IsEnabled = _config.EdgeNavigation;
            Save();
        };

        ElevateButton.Click += (_, _) => RestartElevated();
    }

    private void FillScreens()
    {
        var screens = Win32WindowSystem.Screens();
        var selected = _windows.Screen.Name;
        ScreenBox.Items.Clear();
        for (var i = 0; i < screens.Count; i++)
        {
            var screen = screens[i];
            var item = new ComboBoxItem
            {
                Content = $"Écran {i + 1} · {screen.Bounds.Width}×{screen.Bounds.Height}{(screen.Primary ? " (principal)" : "")}",
                Tag = screen.Name,
            };
            ScreenBox.Items.Add(item);
            if (screen.Name == selected) ScreenBox.SelectedItem = item;
        }
    }

    private void ApplyShortcuts()
    {
        var prefix = HotkeyManager.Label(_config.Modifiers);
        HelpText.Text =
            $"{prefix} + flèches : changer de zone\n" +
            $"{prefix} + Origine : revenir au centre\n" +
            $"{prefix} + Fin : afficher ou cacher cette carte\n\n" +
            "Déplace ou redimensionne les fenêtres à la souris : leur place est retenue.\n" +
            "Fermer Boussole remet tout à l'écran.";

        var taken = _hotkeys?.Register(_config.Modifiers) ?? [];
        WarningText.Text = taken.Count == 0
            ? ""
            : $"Déjà pris par un autre programme : {string.Join(", ", taken)}. Choisis une autre combinaison.";
    }

    private void AddWindow(Zone zone)
    {
        var open = _windows.ListWindows().Where(w => _board.EntryFor(w.Handle) is null).ToList();
        var picker = new PickerWindow(open, ZoneMap.Label(zone)) { Owner = this };
        if (picker.ShowDialog() != true || picker.Selected is not { } window) return;
        _board.Add(window, zone);
        ShowMap();
    }

    private void OnBoardChanged()
    {
        Save();
        // Différé : la ligne qui a provoqué le changement est peut-être encore en train de traiter son clic.
        Dispatcher.BeginInvoke(RebuildRows);
    }

    private void RebuildRows()
    {
        foreach (var (zone, card) in _cards) card.SetCurrent(zone == _board.Current);

        var signature = string.Join(";", _config.Windows.Select(e =>
            $"{e.Id}:{e.Zone}:{e.Slot}:{_board.HandleOf(e)}"));
        if (signature != _signature)
        {
            _signature = signature;
            _rows.Clear();
            foreach (var card in _cards.Values) card.Rows.Children.Clear();
            foreach (var entry in _config.Windows)
            {
                var row = CreateRow(entry);
                _rows.Add(row);
                _cards[entry.Zone].Rows.Children.Add(row);
            }
        }
        UpdateRows();
    }

    private WindowRow CreateRow(WindowEntry entry)
    {
        var row = new WindowRow(entry, WindowIcons.For(_board.HandleOf(entry)));
        row.SlotChosen += slot => Change(() => _board.SetSlot(entry, slot));
        row.ZoneChosen += zone => Change(() => _board.MoveTo(entry, zone));
        row.RemoveRequested += () => Change(() => _board.Remove(entry));
        row.CloseRequested += () =>
        {
            HideMap();
            _board.Close(entry);
        };
        row.VolumeChosen += level => WithProcess(entry, id => _mixer.SetVolume(id, level));
        row.MuteChosen += muted =>
        {
            WithProcess(entry, id => _mixer.SetMuted(id, muted));
            UpdateRows();
        };
        return row;
    }

    // Les fenêtres replacées passent devant la carte : on la ramène pour continuer à régler.
    private void Change(Action change)
    {
        change();
        ShowMap();
    }

    private void WithProcess(WindowEntry entry, Action<int> action)
    {
        var handle = _board.HandleOf(entry);
        if (handle != 0) action(Win32WindowSystem.ProcessIdOf(handle));
    }

    private void UpdateRows()
    {
        var processIds = _rows
            .Select(row => _board.HandleOf(row.Entry))
            .Where(handle => handle != 0)
            .Select(Win32WindowSystem.ProcessIdOf)
            .ToList();
        var audio = processIds.Count == 0 ? [] : _mixer.Read(processIds);

        foreach (var row in _rows)
        {
            var handle = _board.HandleOf(row.Entry);
            var state = handle == 0 ? null : audio.GetValueOrDefault(Win32WindowSystem.ProcessIdOf(handle));
            row.Update(handle, _board.IsBlocked(row.Entry), state);
        }

        ElevateButton.Visibility = !IsElevated && _config.Windows.Any(_board.IsBlocked)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static bool IsElevated =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private void RestartElevated()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        start.ArgumentList.Add("--config");
        start.ArgumentList.Add(_configPath);
        start.ArgumentList.Add("--replace");
        try
        {
            Process.Start(start);
        }
        catch (Win32Exception)
        {
            return; // demande d'autorisation refusée : on continue comme avant
        }
        Close();
    }

    private void Save() => ConfigStore.Save(_configPath, _config);
}
