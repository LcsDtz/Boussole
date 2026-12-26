using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Boussole.Core;
using Boussole.Native;
using Boussole.Setup;
using Microsoft.Win32;
using static Boussole.Native.NativeMethods;

namespace Boussole.UI;

/// <summary>La fenêtre de la carte, et le chef d'orchestre : raccourcis, défilement, scènes, sauvegarde.</summary>
public partial class MainWindow : Window
{
    private readonly string _configPath;
    private readonly AppConfig _config;
    private readonly IDesktop _windows;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _edgeTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DispatcherTimer _motionTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
    private readonly DispatcherTimer _launchTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _closeTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _motionClock = new();
    private readonly EdgeDetector _edges = new();
    private readonly HudWindow _hud = new();
    private readonly SceneBar _scenes = new();
    private HotkeyManager? _hotkeys;
    private ForegroundWatcher? _watcher;
    private nint _handle;
    private double _lastStep;
    private int _heldKey;
    private Direction? _heldEdge;
    private bool _released;
    private bool _asking;
    private readonly BrowserTabs _tabs;
    private readonly WindowMuter _muter;
    private Task _muting = Task.CompletedTask;
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private Release? _update;
    private CancellationTokenSource? _download;

    internal Updater Updates { get; set; } = new();

    /// <summary>Le canal du Stream Deck. Un autre nom dans les essais, pour ne pas répondre au vrai.</summary>
    internal string LinkName { get; set; } = SceneLink.UsualName;
    private SceneLink? _link;

    internal Board Board { get; }
    internal MapEditor Editor { get; }
    internal LaunchQueue Launches { get; }
    internal CloseQueue Closings { get; }

    /// <summary>Comment poser une question, demander un nom et lancer une application : remplacés dans les tests.</summary>
    internal Func<Question, bool> Ask { get; set; }
    internal Func<string, string, string?> AskName { get; set; }
    internal Func<AppLaunch, bool> Start { get; set; } = AppLauncher.Start;

    internal bool Welcomed => _config.Welcomed;

    public MainWindow(string configPath) : this(configPath, null) { }

    internal MainWindow(string configPath, IDesktop? desktop)
    {
        _configPath = configPath;
        _config = ConfigStore.Load(configPath);
        _windows = desktop ?? new Win32WindowSystem(() => _config.ScreenName);
        ThemeManager.Apply(_config.Appearance);
        InitializeComponent();
        ThemeManager.Dress(this);

        Ask = question => Dialogs.Ask(this, question);
        AskName = (title, initial) => Dialogs.Name(this, title, initial);
        Board = new Board(_windows, _config);
        _tabs = new BrowserTabs(_windows.Focus);
        _muter = new WindowMuter(_tabs);
        Editor = new MapEditor(_windows, Board, Surface, Map, Overlay, new AudioMixer(), _muter, ScreenAspect());
        Launches = new LaunchQueue(Board, launch => Start(launch));
        Closings = new CloseQueue(Board, _windows, MayQuit);
        Closings.StillOpen += entry =>
        {
            // La carte s'efface : la question que pose l'application doit être visible.
            HideMap();
            Board.Reveal(entry);
        };

        Logo.Source = new DrawingImage(AppIcon.Draw(detailed: true));
        Decorate();
        ScenesHost.Children.Add(_scenes);
        WireEditor();
        WireScenes();
        BuildSettings();
        RefreshScenes();
        Board.Changed += OnBoardChanged;
        _refreshTimer.Tick += (_, _) => OnRefreshTick();
        _edgeTimer.Tick += (_, _) => OnEdgeTick();
        _motionTimer.Tick += (_, _) => OnMotionTick();
        _launchTimer.Tick += (_, _) => OnLaunchTick();
        _closeTimer.Tick += (_, _) => OnCloseTick();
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
        _launchTimer.Stop();
        _closeTimer.Stop();
        _updateTimer.Stop();
        _link?.Dispose();
        _download?.Cancel();
        Launches.Cancel();
        _watcher?.Dispose();
        _hotkeys?.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        Board.RestoreAll();
        Save();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        // Sur un faux bureau, on ne touche à rien du vrai.
        if (_windows is not Win32WindowSystem) return;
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
        if (_windows is Win32WindowSystem)
        {
            _watcher = new ForegroundWatcher(OnActivated);
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            _refreshTimer.Start();
            StartUpdates();
            // Une touche peut arriver pendant une question : elle est alors ignorée, comme un raccourci.
            _link = new SceneLink(LinkName, scene => Dispatcher.BeginInvoke(() => OnHotkey(ShortcutAction.Scene1 + scene)));
            _link.Publish(_config);
            _edgeTimer.IsEnabled = _config.EdgeNavigation;
        }
        Editor.SetNeighbours(Neighbours());
        Editor.Rebuild();
        if (WindowState != WindowState.Minimized) ShowMap();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        Board.Reapply();
        FillScreens();
        Editor.SetAspect(ScreenAspect());
        Editor.SetNeighbours(Neighbours());
        Editor.Rebuild();
    });

    // Windows passe en sombre ou en clair : on suit, si l'utilisateur n'a rien imposé.
    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _config.Appearance == Appearance.Auto)
            Dispatcher.BeginInvoke(() => ThemeManager.Apply(_config.Appearance));
    }

    // Les côtés de l'écran du plan derrière lesquels se trouve un autre écran.
    private IReadOnlyCollection<Zone> Neighbours()
    {
        var plan = _windows.Screen;
        return ZoneMap.Neighbours(plan.Bounds, _windows.AllScreens.Where(s => s.Name != plan.Name).Select(s => s.Bounds));
    }

    private void OnActivated(nint window)
    {
        if (_tabs.Caused(window)) return;
        Board.HandleActivated(window);
        // Activer une fenêtre rangée lance un glissement vers son écran.
        if (Board.Camera.Moving) StartMotion();
    }

    // ----- Défilement -----

    private void OnHotkey(ShortcutAction action)
    {
        if (_asking) return;
        switch (action)
        {
            case ShortcutAction.Up: Scroll(Direction.Up, action); break;
            case ShortcutAction.Down: Scroll(Direction.Down, action); break;
            case ShortcutAction.Left: Scroll(Direction.Left, action); break;
            case ShortcutAction.Right: Scroll(Direction.Right, action); break;
            case ShortcutAction.JumpUp: Jump(Direction.Up); break;
            case ShortcutAction.JumpDown: Jump(Direction.Down); break;
            case ShortcutAction.JumpLeft: Jump(Direction.Left); break;
            case ShortcutAction.JumpRight: Jump(Direction.Right); break;
            case ShortcutAction.Home: GoTo(Zone.Center); break;
            case ShortcutAction.Map: ToggleMap(); break;
            case ShortcutAction.Lock: ToggleLock(); break;
            case >= ShortcutAction.Scene1 and <= ShortcutAction.Scene5: LoadScene(action - ShortcutAction.Scene1); break;
        }
    }

    private void Scroll(Direction direction, ShortcutAction action)
    {
        HideMap();
        _heldKey = _config.ShortcutFor(action).Key;
        Board.Press(direction);
        StartMotion();
    }

    private void Jump(Direction direction)
    {
        HideMap();
        _heldKey = 0;
        Board.Jump(direction);
        StartMotion();
    }

    private void ToggleLock()
    {
        Board.SetLock(!_config.LockCenter);
        // Rien ne bouge forcément à l'écran : on dit ce qui vient de changer.
        if (WindowState == WindowState.Minimized) Flash();
    }

    private void Flash(string? message = null)
    {
        // Sur un faux bureau, rien ne doit s'afficher sur le vrai écran.
        if (_windows is Win32WindowSystem) _hud.Flash(Board.Camera, _config, _windows.WorkArea, message);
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
        Flash();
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

    // ----- Scènes -----

    private void WireScenes()
    {
        _scenes.LoadRequested += LoadScene;
        _scenes.SaveRequested += SaveScene;
        _scenes.RenameRequested += RenameScene;
        _scenes.DeleteRequested += DeleteScene;
        BannerButton.Click += (_, _) =>
        {
            Launches.Cancel();
            _launchTimer.Stop();
            Banner.Visibility = Visibility.Collapsed;
        };
    }

    // La barre des scènes et, s'il y en a un, le Stream Deck.
    private void RefreshScenes()
    {
        _scenes.Refresh(_config);
        _link?.Publish(_config);
    }

    private void OfferStreamDeck()
    {
        if (!StreamDeck.IsPresent)
        {
            if (Question(new Question("Installe d'abord le logiciel Stream Deck",
                    "Boussole ajoute ses touches au logiciel d'Elgato, qui n'est pas sur ce PC. Installe-le (version 7.1 ou plus), puis reviens ici.",
                    "Ouvrir le site d'Elgato", "Plus tard")))
                Process.Start(new ProcessStartInfo(StreamDeck.Download) { UseShellExecute = true })?.Dispose();
            return;
        }
        if (!Question(new Question("Tes scènes sur le Stream Deck",
                "1. Le logiciel Stream Deck va s'ouvrir et demander s'il faut installer « Boussole » : accepte.\n" +
                "2. Dans sa liste de droite, fais glisser « Boussole > Scène » sur une touche. Une touche par scène.\n\n" +
                "Chaque touche porte le nom de sa scène, et celle en place est allumée. Boussole doit être lancée.",
                "Ajouter au Stream Deck", "Plus tard"))) return;
        try
        {
            StreamDeck.Install();
        }
        catch (Exception e) when (e is Win32Exception or System.IO.IOException or UnauthorizedAccessException)
        {
            Question(new Question("Le module n'a pas pu s'ouvrir", e.Message, "D'accord", null));
        }
    }

    internal void LoadScene(int index)
    {
        if (_config.Scenes[index] is not { } scene)
        {
            Flash($"Scène {index + 1} vide");
            return;
        }

        Launches.Cancel();
        _launchTimer.Stop();
        Banner.Visibility = Visibility.Collapsed;
        Editor.Sound.Close();
        _motionTimer.Stop();
        _heldKey = 0;
        HideMap();
        var missing = Board.LoadScene(index);
        Flash(scene.Name);
        if (missing.Count > 0) OfferToOpen(scene, missing);
    }

    private void OfferToOpen(Scene scene, IReadOnlyList<WindowEntry> missing)
    {
        var openable = missing.Where(entry => entry.Launch is not null).ToList();
        if (openable.Count == 0) return;
        var lines = openable.Select(Line).ToList();
        var message = openable.Count == 1
            ? $"La scène « {scene.Name} » utilise une application qui n'est pas ouverte."
            : $"La scène « {scene.Name} » utilise {openable.Count} applications qui ne sont pas ouvertes.";

        if (!Question(new Question("Ouvrir les applications ?", message, "Oui, les ouvrir", "Non", lines))) return;
        Launches.Start(openable);
        ShowProgress();
        _launchTimer.Start();
    }

    private AppLine Line(WindowEntry entry)
    {
        var launch = entry.Launch!;
        var icon = _windows.IconOfFile(launch.Path);
        var app = _windows.AppNameOfFile(launch.Path, entry.ProcessName);
        var name = app;
        if (launch.ProfileName is { Length: > 0 } profile) name += $", profil « {profile} »";
        return new AppLine(icon, name, launch.Url ?? AppNames.ShortTitle(entry.Title, app));
    }

    private void OnLaunchTick()
    {
        if (_motionTimer.IsEnabled) return;
        Launches.Tick();
        if (Launches.Busy)
        {
            ShowProgress();
            return;
        }

        _launchTimer.Stop();
        Banner.Visibility = Visibility.Collapsed;
        if (Launches.Failed.Count == 0) return;
        var lines = Launches.Failed.Select(Line).ToList();
        Question(new Question("Certaines applications ne se sont pas ouvertes",
            "Ouvre-les toi-même : elles iront à leur place dès qu'elles apparaîtront.", "D'accord", null, lines));
    }

    private void ShowProgress()
    {
        var names = Launches.Waiting.Select(entry => _windows.AppNameOfFile(entry.Launch!.Path, entry.ProcessName)).Distinct().ToList();
        var text = names.Count == 0 ? "Mise en place…" : $"Ouverture de {string.Join(", ", names)}…";
        BannerText.Text = text;
        Banner.Visibility = Visibility.Visible;
        if (WindowState == WindowState.Minimized) Flash(text);
    }

    // Pendant qu'une question est posée, les raccourcis n'agissent pas.
    private bool Question(Question question)
    {
        _asking = true;
        try
        {
            return Ask(question);
        }
        finally
        {
            _asking = false;
        }
    }

    internal void SaveScene(int index)
    {
        if (!MouseButtonDown) Board.Capture();
        if (_config.Windows.Count == 0)
        {
            Question(new Question("Rien à enregistrer", "Ajoute d'abord des fenêtres sur la carte, puis enregistre la scène.", "D'accord", null));
            return;
        }

        string? name;
        if (_config.Scenes[index] is { } existing)
        {
            if (!Question(new Question("Remplacer la scène ?",
                    $"« {existing.Name} » sera remplacée par la disposition actuelle.", "Remplacer"))) return;
            name = existing.Name;
        }
        else name = AskName("Nom de la scène", $"Scène {index + 1}");

        if (name is null) return;
        Board.SaveScene(index, name);
        ShowMap();
    }

    private void RenameScene(int index)
    {
        if (_config.Scenes[index] is not { } scene || AskName("Renommer la scène", scene.Name) is not { } name) return;
        scene.Name = name;
        Save();
        RefreshScenes();
    }

    private void DeleteScene(int index)
    {
        if (_config.Scenes[index] is not { } scene ||
            !Question(new Question("Vider la scène ?",
                $"« {scene.Name} » sera oubliée. Tes fenêtres ne bougent pas.", "Vider"))) return;
        _config.Scenes[index] = null;
        if (_config.ActiveScene == index) _config.ActiveScene = -1;
        Save();
        RefreshScenes();
    }

    // ----- Carte -----

    internal void ShowMap()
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
        _ = ApplyMutes();

        ElevateButton.Visibility = !AppLauncher.IsElevated && _config.Windows.Any(Board.IsBlocked)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void WireEditor()
    {
        Editor.AddRequested += AddWindow;
        Editor.GoRequested += GoTo;
        Editor.MoveRequested += (entry, zone, rect) => Change(() => Board.Move(entry, zone, rect));
        Editor.RemoveRequested += entry => Change(() => Board.Remove(entry));
        Editor.CloseRequested += CloseApp;
        Editor.WindowMuteRequested += MuteWindow;
        Editor.LockRequested += () => Change(() => Board.SetLock(!_config.LockCenter));
        Editor.SideRequested += side => Change(() => Board.SetSide(side, !_config.IsOpen(side)));
    }

    // ----- Son d'une seule fenêtre de navigateur -----

    private async void MuteWindow(WindowEntry entry, bool muted)
    {
        var window = Board.HandleOf(entry);
        if (window == 0) return;
        _muter.SetMuted(window, muted);
        await _muting;
        await ApplyMutes();
        if (_released || !muted || _muter.StatusOf(window) != MuteStatus.Locked) return;

        _muter.SetMuted(window, false);
        Editor.Sound.Close();
        Editor.UpdateStates();
        var name = _windows.AppNameOf(window, entry.ProcessName);
        if (!Question(new Question($"{name} doit d'abord l'autoriser",
                $"Pour couper une seule fenêtre, {name} a une option à activer une fois, pour tous tes profils :\n\n" +
                $"1. Colle cette adresse dans la barre d'adresse de {name} :\n    {BrowserTabs.ChromeOption}\n" +
                "2. À côté de « Tab audio muting UI control », choisis « Enabled » (Activé).\n" +
                "3. Clique sur « Relaunch » (Relancer) en bas : tes onglets reviennent.\n\n" +
                "En attendant, « Couper toutes ses fenêtres » marche toujours.",
                "Copier l'adresse", "Plus tard"))) return;
        try
        {
            Clipboard.SetText(BrowserTabs.ChromeOption);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Le presse-papiers est tenu par un autre programme : l'adresse était écrite dans la question.
        }
    }

    // À part : un navigateur lent à répondre ne doit pas figer Boussole.
    private async Task ApplyMutes()
    {
        if (!_muter.Busy || !_muting.IsCompleted) return;
        _muting = Task.Run(_muter.Apply);
        await _muting;
        if (!_released) Editor.UpdateStates();
    }

    // ----- Fermeture des applications -----

    private void CloseApp(WindowEntry entry)
    {
        Launches.Forget(entry);
        var name = _windows.AppNameOf(Board.HandleOf(entry), entry.ProcessName);
        switch (Closings.Close(entry))
        {
            case CloseResult.Refused:
                Question(new Question($"{name} est lancée en administrateur",
                    "Windows interdit à Boussole de la fermer. Ferme-la toi-même, ou utilise « Relancer en administrateur » en haut à droite de la carte.",
                    "D'accord", null));
                break;
            case CloseResult.Stubborn when Question(new Question($"Forcer la fermeture de {name} ?",
                "Elle ne se ferme pas. En forçant, ce qui n'est pas enregistré est perdu.", "Forcer", "Attendre")):
                if (!Closings.Force(entry))
                    Question(new Question($"Boussole ne force pas {name}", "Ferme cette fenêtre toi-même, par sa croix.", "D'accord", null));
                break;
        }
        Editor.UpdateStates();
        if (Closings.Busy) _closeTimer.Start();
    }

    private void OnCloseTick()
    {
        if (_asking || _motionTimer.IsEnabled || Editor.IsDragging) return;
        Closings.Tick();
        if (!Closings.Busy) _closeTimer.Stop();
    }

    // L'application a caché sa fenêtre et tourne toujours. La réponse « oui » vaut pour les fois suivantes.
    private bool MayQuit(RunningApp app)
    {
        if (_config.QuitFully.Contains(app.Key)) return true;
        if (!Question(new Question($"Quitter complètement {app.Name} ?",
                $"Sa fenêtre est fermée, mais {app.Name} continue de tourner près de l'horloge. La quitter arrête aussi ce qu'elle fait : appel, téléchargement, musique.\n\n" +
                "Si tu choisis de la quitter, Boussole le fera sans demander les prochaines fois.",
                "Quitter complètement", "Laisser tourner"))) return false;
        _config.QuitFully.Add(app.Key);
        Save();
        return true;
    }

    private void BuildSettings()
    {
        ShortcutsButton.Click += (_, _) => EditShortcuts();
        StreamDeckButton.Click += (_, _) => OfferStreamDeck();
        HelpButton.Click += (_, _) => ShowWelcome();
        InstallButton.Click += (_, _) => ShowWelcome();
        RefreshInstallButton();
        WireUpdates();

        foreach (var label in new[] { "comme Windows", "claire", "sombre" }) AppearanceBox.Items.Add($"Apparence : {label}");
        System.Windows.Automation.AutomationProperties.SetName(AppearanceBox, "Apparence");
        AppearanceBox.SelectedIndex = (int)_config.Appearance;
        AppearanceBox.SelectionChanged += (_, _) =>
        {
            _config.Appearance = (Appearance)AppearanceBox.SelectedIndex;
            ThemeManager.Apply(_config.Appearance);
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
            Editor.SetNeighbours(Neighbours());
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

    // Les fleurs autour de la carte : un rameau en haut, des lys dans les coins du bas, quelques pétales.
    private void Decorate()
    {
        var branch = Flowers.Branch();
        branch.Opacity = 0.9;
        branch.RenderTransform = new ScaleTransform(0.56, 0.56);
        Flowers.Add(Decor, branch, 232, 2);

        foreach (var (x, fromBottom, size, turn) in new[]
                 {
                     (14.0, 30.0, 128.0, 10.0), (92.0, 12.0, 78.0, 45.0), (1304.0, 30.0, 120.0, -14.0), (1228.0, 8.0, 70.0, 30.0),
                 })
        {
            var lily = Flowers.Lily(size, turn);
            lily.Opacity = 0.85;
            Canvas.SetLeft(lily, x);
            Canvas.SetBottom(lily, fromBottom);
            Decor.Children.Add(lily);
        }

        foreach (var (x, y, size, turn) in new[]
                 {
                     // Dans les vides entre les cartes, jamais sur du texte.
                     (470.0, 34.0, 16.0, 40.0), (548.0, 52.0, 12.0, -70.0), (640.0, 26.0, 14.0, 130.0),
                     (262.0, 402.0, 14.0, 200.0), (398.0, 384.0, 11.0, 75.0), (1232.0, 392.0, 13.0, -30.0),
                     (330.0, 952.0, 14.0, 110.0), (1010.0, 964.0, 16.0, 250.0),
                 })
            Flowers.Add(Decor, Flowers.Loose(size, turn), x, y);
    }

    private double ScreenAspect()
    {
        var area = _windows.WorkArea;
        return area.Width / (double)area.Height;
    }

    private void FillScreens()
    {
        var screens = _windows.AllScreens;
        var selected = _windows.Screen.Name;
        ScreenBox.Items.Clear();
        for (var i = 0; i < screens.Count; i++)
        {
            var screen = screens[i];
            var item = new ComboBoxItem
            {
                Content = $"Écran {i + 1} : {screen.Bounds.Width}×{screen.Bounds.Height}{(screen.Primary ? " (principal)" : "")}",
                Tag = screen.Name,
            };
            ScreenBox.Items.Add(item);
            if (screen.Name == selected) ScreenBox.SelectedItem = item;
        }
    }

    internal void ApplyShortcuts()
    {
        Func<ShortcutAction, Shortcut> of = _config.ShortcutFor;
        HelpText.Text =
            $"{ShortcutText.Directions(of, ShortcutAction.Up)} : un appui bref avance d'un cran, maintenir fait défiler.\n" +
            $"{ShortcutText.Directions(of, ShortcutAction.JumpUp)} : un écran entier d'un coup.\n" +
            $"{ShortcutText.Of(of(ShortcutAction.Home))} : revenir au milieu.\n" +
            $"{ShortcutText.Of(of(ShortcutAction.Lock))} : verrouiller ou libérer le milieu.\n" +
            $"{ShortcutText.Of(of(ShortcutAction.Map))} : afficher ou cacher cette carte.";

        var taken = _hotkeys?.Register(of) ?? [];
        WarningText.Text = taken.Count == 0
            ? ""
            : "Déjà pris par un autre programme : " +
              string.Join(", ", taken.Select(a => $"{ShortcutText.Of(of(a))} ({ShortcutText.Action(a)})")) +
              ". Change le raccourci.";
    }

    private void EditShortcuts()
    {
        // Relâchés le temps du choix : sinon la combinaison tapée lancerait son action au lieu d'arriver ici.
        _hotkeys?.Unregister();
        Dialogs.Show(new ShortcutsWindow(_config), this);
        ApplyShortcuts();
        RefreshScenes();
        Save();
    }

    private void AddWindow(Zone zone)
    {
        var open = _windows.ListWindows().Where(w => Board.EntryFor(w.Handle) is null).ToList();
        var candidates = open.Select(window =>
        {
            var app = _windows.AppNameOf(window.Handle, window.ProcessName);
            if (WindowMatcher.Browsers.Contains(window.ProcessName) &&
                _windows.DescribeLaunch(window.Handle, withPage: false)?.ProfileName is { Length: > 0 } profile)
                app += $", profil « {profile} »";
            return new Candidate(window, _windows.IconOf(window.Handle), app);
        }).ToList();
        var picker = new PickerWindow(candidates, ZoneMap.Label(zone));
        if (!Dialogs.Show(picker, this) || picker.Selected is not { } chosen) return;
        Change(() => Board.Add(chosen, zone));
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
        if (Question(new Question("Tout remettre comme avant ?",
                "Les fenêtres reprennent leur place et les cinq écrans sont vidés. Les applications restent ouvertes.",
                "Remettre comme avant"))) ClearAll();
    }

    internal void ClearAll()
    {
        _motionTimer.Stop();
        _launchTimer.Stop();
        Launches.Cancel();
        Banner.Visibility = Visibility.Collapsed;
        _heldKey = 0;
        Editor.Sound.Close();
        Change(Board.Clear);
    }

    // ----- Présentation et installation -----

    private static InstallOffer Offer()
    {
        var places = InstallPlaces.Usual;
        if (!Installer.CanInstall || Installer.IsInstalledCopy(places, Environment.ProcessPath)) return InstallOffer.None;
        return Installer.Exists(places) ? InstallOffer.Update : InstallOffer.Install;
    }

    private void RefreshInstallButton()
    {
        var offer = Offer();
        InstallButton.Visibility = offer == InstallOffer.None ? Visibility.Collapsed : Visibility.Visible;
        InstallButton.Content = offer == InstallOffer.Update ? "Mettre à jour" : "Installer sur ce PC";
    }

    internal void ShowWelcome()
    {
        var welcome = new WelcomeWindow(_config.ShortcutFor, Offer());
        Dialogs.Show(welcome, this);
        _config.Welcomed = true;
        Save();
        if (welcome.InstallRequested) Install(welcome.DesktopShortcut, welcome.StartWithWindows);
    }

    private void Install(bool desktop, bool startWithWindows)
    {
        var places = InstallPlaces.Usual;
        try
        {
            Installer.Install(places, Environment.ProcessPath!, desktop, startWithWindows, Updater.Current.ToString());
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException or
                                      System.Runtime.InteropServices.COMException)
        {
            Question(new Question("Installation impossible",
                $"{e.Message}\n\nSi Boussole est déjà installée, ferme-la puis recommence.", "D'accord", null));
            return;
        }

        // La copie installée prend le relais, avec les mêmes réglages.
        Restart(places.Program, runAs: false);
    }

    private void RestartElevated() => Restart(Environment.ProcessPath!, runAs: true);

    private bool Restart(string program, bool runAs)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = true };
        if (runAs) start.Verb = "runas";
        start.ArgumentList.Add("--config");
        start.ArgumentList.Add(_configPath);
        start.ArgumentList.Add("--replace");
        try
        {
            Process.Start(start);
        }
        catch (Win32Exception)
        {
            return false; // demande d'autorisation refusée : on continue comme avant
        }
        Close();
        return true;
    }

    // ----- Mise à jour -----

    private void WireUpdates()
    {
        VersionText.Text = $"Version {Updater.Current}";
        UpdateBox.IsChecked = _config.CheckUpdates;
        UpdateBox.Click += (_, _) =>
        {
            _config.CheckUpdates = UpdateBox.IsChecked == true;
            Save();
        };
        CheckButton.Click += (_, _) => _ = LookForUpdate(asked: true);
        UpdateButton.Click += (_, _) => _ = InstallUpdate();
        _updateTimer.Tick += (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(24);
            if (_config.CheckUpdates) _ = LookForUpdate(asked: false);
        };
    }

    // Seul le programme publié, d'un seul fichier, sait se remplacer : pas une version en cours de développement.
    private void StartUpdates()
    {
        if (!Installer.CanInstall || _windows is not Win32WindowSystem) return;
        _ = Updater.CleanUpAsync(Environment.ProcessPath!);
        if (Installer.IsInstalledCopy(InstallPlaces.Usual, Environment.ProcessPath))
            Installer.RefreshVersion(InstallPlaces.Usual, Updater.Current.ToString());
        _updateTimer.Start();
    }

    /// <summary>« asked » : l'utilisateur attend une réponse, même pour apprendre qu'il n'y a rien.</summary>
    internal async Task LookForUpdate(bool asked)
    {
        if (_download is not null || !CheckButton.IsEnabled) return;
        CheckButton.IsEnabled = false;
        string? answer = null;
        try
        {
            _update = await Updates.FindNewerAsync(Updater.Current);
            if (_update is null) answer = $"Tu as la dernière version : {Updater.Current}.";
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            answer = "GitHub ne répond pas. Vérifie ta connexion, puis recommence.";
        }
        CheckButton.IsEnabled = true;
        if (_released) return;
        ShowUpdate();
        if (!asked) return;
        if (answer is not null) Question(new Question("Mise à jour", answer, "D'accord", null));
        else await InstallUpdate();
    }

    private void ShowUpdate()
    {
        UpdateButton.Visibility = _update is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateButton.Content = $"Mise à jour {_update?.Version}";
    }

    internal async Task InstallUpdate()
    {
        if (_download is not null)
        {
            _download.Cancel();
            return;
        }
        if (_update is not { } update || _asking) return;

        var program = Environment.ProcessPath!;
        if (!Installer.CanInstall || !Updater.CanReplace(program))
        {
            if (Question(new Question($"Boussole {update.Version} est disponible",
                    "Boussole ne peut pas se remplacer toute seule dans ce dossier. Télécharge la nouvelle version sur sa page.", "Ouvrir la page", "Plus tard")))
                Process.Start(new ProcessStartInfo(update.Page) { UseShellExecute = true })?.Dispose();
            return;
        }
        if (!Question(new Question($"Installer Boussole {update.Version} ?",
                $"Le téléchargement fait {update.Size / 1_000_000} Mo. Boussole se relance ensuite toute seule, avec tes scènes et tes réglages. Tes applications restent ouvertes.",
                "Installer", "Plus tard"))) return;

        _download = new CancellationTokenSource();
        string? failure = null;
        try
        {
            var progress = new Progress<double>(done =>
            {
                if (_download is not null) UpdateButton.Content = $"Téléchargement {done:0%} (annuler)";
            });
            await Updates.DownloadAsync(update, Updater.FreshFor(program), progress, _download.Token);
            if (_released) return;
            Updater.Replace(program);
            if (Restart(program, runAs: false)) return;
            Updater.Undo(program);
            failure = "La nouvelle version n'a pas démarré. L'ancienne est toujours là.";
        }
        catch (OperationCanceledException)
        {
            // Annulé par l'utilisateur : le bouton permet de recommencer.
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or System.IO.IOException or
                                      System.IO.InvalidDataException or UnauthorizedAccessException)
        {
            failure = $"{e.Message}\n\nRien n'a changé : tu peux recommencer plus tard.";
        }
        finally
        {
            _download?.Dispose();
            _download = null;
        }
        ShowUpdate();
        if (failure is not null) Question(new Question("Mise à jour impossible", failure, "D'accord", null));
    }

    private void OnBoardChanged()
    {
        Save();
        // Différé : la mini-fenêtre qui a provoqué le changement est peut-être encore en train de traiter son clic.
        Dispatcher.BeginInvoke(() =>
        {
            Editor.Rebuild();
            RefreshScenes();
        });
    }

    private void Save() => ConfigStore.Save(_configPath, _config);
}
