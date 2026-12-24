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

/// <summary>La fenêtre de la carte, et le chef d'orchestre : raccourcis, défilement, souris, sauvegarde.</summary>
public partial class MainWindow : Window
{
    private readonly string _configPath;
    private readonly AppConfig _config;
    private readonly Win32WindowSystem _windows;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _edgeTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DispatcherTimer _motionTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
    private readonly Stopwatch _motionClock = new();
    private readonly EdgeDetector _edges = new();
    private readonly HudWindow _hud = new();
    private HotkeyManager? _hotkeys;
    private ForegroundWatcher? _watcher;
    private nint _handle;
    private double _lastStep;
    private int _heldKey;
    private Direction? _heldEdge;
    private bool _released;

    internal Board Board { get; }
    internal MapEditor Editor { get; }

    public MainWindow(string configPath)
    {
        InitializeComponent();
        _configPath = configPath;
        _config = ConfigStore.Load(configPath);
        _windows = new Win32WindowSystem(() => _config.ScreenName);
        Board = new Board(_windows, _config);
        Editor = new MapEditor(Board, Surface, Map, Overlay, new AudioMixer(), ScreenAspect());

        WireEditor();
        BuildSettings();
        Board.Changed += OnBoardChanged;
        _refreshTimer.Tick += (_, _) => OnRefreshTick();
        _edgeTimer.Tick += (_, _) => OnEdgeTick();
        _motionTimer.Tick += (_, _) => OnMotionTick();
        Loaded += OnLoaded;
    }

    /// <summary>Rend leur place aux fenêtres. Sans danger si appelé plusieurs fois.</summary>
    public void ReleaseWindows()
    {
        if (_released) return;
        _released = true;
        _refreshTimer.Stop();
        _edgeTimer.Stop();
        _motionTimer.Stop();
        _watcher?.Dispose();
        _hotkeys?.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        Board.RestoreAll();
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
        // Écrit tout de suite : si Boussole était tuée, le prochain lancement le saurait.
        Save();
        Board.Refresh();
        _watcher = new ForegroundWatcher(OnActivated);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _refreshTimer.Start();
        _edgeTimer.IsEnabled = _config.EdgeNavigation;
        Editor.Rebuild();
        ShowMap();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        Board.Reapply();
        FillScreens();
        Editor.SetAspect(ScreenAspect());
        Editor.Rebuild();
    });

    private void OnActivated(nint window)
    {
        Board.HandleActivated(window);
        // Activer une fenêtre rangée lance un glissement vers son écran.
        if (Board.Camera.Moving) StartMotion();
    }

    // ----- Défilement -----

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Up: Scroll(Direction.Up, action); break;
            case HotkeyAction.Down: Scroll(Direction.Down, action); break;
            case HotkeyAction.Left: Scroll(Direction.Left, action); break;
            case HotkeyAction.Right: Scroll(Direction.Right, action); break;
            case HotkeyAction.Home: GoTo(Zone.Center); break;
            case HotkeyAction.Map: ToggleMap(); break;
        }
    }

    private void Scroll(Direction direction, HotkeyAction action)
    {
        HideMap();
        _heldKey = HotkeyManager.KeyOf(action);
        Board.Press(direction);
        StartMotion();
    }

    private void GoTo(Zone zone, nint focus = 0)
    {
        HideMap();
        _heldKey = 0;
        Board.GlideTo(zone, focus);
        StartMotion();
    }

    private void StartMotion()
    {
        if (_motionTimer.IsEnabled) return;
        _motionClock.Restart();
        _lastStep = 0;
        _motionTimer.Start();
    }

    private void OnMotionTick()
    {
        // Le raccourci ne signale que l'appui : on guette le relâchement de la flèche.
        if (_heldKey != 0 && GetAsyncKeyState(_heldKey) >= 0)
        {
            _heldKey = 0;
            Board.Release();
        }

        var now = _motionClock.Elapsed.TotalSeconds;
        var seconds = Math.Min(now - _lastStep, 0.05);
        _lastStep = now;

        var moving = Board.Advance(seconds);
        _hud.Flash(Board.Camera, _windows.WorkArea);
        if (!moving) _motionTimer.Stop();
    }

    private void OnEdgeTick()
    {
        if (!GetCursorPos(out var cursor)) return;
        var direction = _edges.Update(cursor.X, cursor.Y, _windows.Screen.Bounds, MouseButtonDown,
            Environment.TickCount64, _config.EdgeDelayMs);
        if (direction == _heldEdge) return;

        if (_heldEdge is not null) Board.Release();
        _heldEdge = direction;
        if (direction is not { } pushed) return;
        HideMap();
        _heldKey = 0;
        Board.Press(pushed);
        StartMotion();
    }

    // Bouton gauche ou droit enfoncé : on est en train de faire glisser quelque chose.
    private static bool MouseButtonDown => GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0;

    // ----- Carte -----

    private void ShowMap()
    {
        WindowState = WindowState.Normal;
        _windows.Raise(_handle);
        _windows.Focus(_handle);
        Editor.UpdateStates();
        Editor.ShowView();
    }

    private void HideMap() => WindowState = WindowState.Minimized;

    private void ToggleMap()
    {
        if (WindowState != WindowState.Minimized && _windows.Foreground == _handle) HideMap();
        else
        {
            if (!MouseButtonDown) Board.Capture();
            ShowMap();
        }
    }

    private void OnRefreshTick()
    {
        if (_motionTimer.IsEnabled || Editor.IsDragging) return;
        Board.Refresh();
        if (Board.Camera.Moving) StartMotion();
        // Reporte sur la carte les fenêtres bougées à la main, une fois le bouton relâché.
        else if (!MouseButtonDown) Board.Capture();
        if (WindowState != WindowState.Minimized) Editor.UpdateStates();

        ElevateButton.Visibility = !IsElevated && _config.Windows.Any(Board.IsBlocked)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void WireEditor()
    {
        Editor.AddRequested += AddWindow;
        Editor.GoRequested += GoTo;
        Editor.MoveRequested += (entry, zone, rect) => Change(() => Board.Move(entry, zone, rect));
        Editor.RemoveRequested += entry => Change(() => Board.Remove(entry));
        Editor.CloseRequested += entry =>
        {
            // La carte s'efface : une éventuelle demande de confirmation doit être visible.
            if (Board.HandleOf(entry) != 0) HideMap();
            Board.Close(entry);
        };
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

        double[] steps = [0.25, 0.5, 1];
        string[] labels = ["un quart d'écran", "un demi-écran", "un écran entier"];
        foreach (var label in labels) StepBox.Items.Add(label);
        StepBox.SelectedIndex = Array.IndexOf(steps, steps.MinBy(step => Math.Abs(step - _config.ScrollStep)));
        StepBox.SelectionChanged += (_, _) =>
        {
            _config.ScrollStep = steps[StepBox.SelectedIndex];
            Save();
        };

        FillScreens();
        ScreenBox.SelectionChanged += (_, _) =>
        {
            if (ScreenBox.SelectedItem is not ComboBoxItem { Tag: string name } || name == _config.ScreenName) return;
            _config.ScreenName = name;
            Board.Reapply();
            Editor.SetAspect(ScreenAspect());
            Editor.Rebuild();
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

        ClearButton.Click += (_, _) => ConfirmClear();
        ElevateButton.Click += (_, _) => RestartElevated();
    }

    private double ScreenAspect()
    {
        var area = _windows.WorkArea;
        return area.Width / (double)area.Height;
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
            $"{prefix} + flèches : un appui bref avance d'un cran, maintenir fait défiler.\n" +
            $"{prefix} + Origine : revenir au centre.\n" +
            $"{prefix} + Fin : afficher ou cacher cette carte.\n\n" +
            "Déplacer une fenêtre à la souris met la carte à jour. Fermer Boussole remet tout à l'écran.";

        var taken = _hotkeys?.Register(_config.Modifiers) ?? [];
        WarningText.Text = taken.Count == 0
            ? ""
            : $"Déjà pris par un autre programme : {string.Join(", ", taken)}. Choisis une autre combinaison.";
    }

    private void AddWindow(Zone zone)
    {
        var open = _windows.ListWindows().Where(w => Board.EntryFor(w.Handle) is null).ToList();
        var picker = new PickerWindow(open, ZoneMap.Label(zone)) { Owner = this };
        if (picker.ShowDialog() != true || picker.Selected is not { } window) return;
        Change(() => Board.Add(window, zone));
    }

    // Les fenêtres replacées passent devant la carte : on la ramène pour continuer à régler.
    private void Change(Action change)
    {
        change();
        ShowMap();
    }

    private void ConfirmClear()
    {
        if (_config.Windows.Count == 0) return;
        var answer = MessageBox.Show(this,
            "Remettre toutes les fenêtres comme avant et vider les cinq écrans ?\n\nLes applications restent ouvertes.",
            "Boussole", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) ClearAll();
    }

    internal void ClearAll()
    {
        _motionTimer.Stop();
        _heldKey = 0;
        Editor.Sound.Close();
        Change(Board.Clear);
    }

    private void OnBoardChanged()
    {
        Save();
        // Différé : la mini-fenêtre qui a provoqué le changement est peut-être encore en train de traiter son clic.
        Dispatcher.BeginInvoke(Editor.Rebuild);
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
