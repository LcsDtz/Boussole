using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Boussole.Core;
using Boussole.Native;
using Boussole.UI;
using static Boussole.Tests.Dummies;

namespace Boussole.Tests;

/// <summary>
/// La carte elle-même, avec de vraies fenêtres d'essai. Les gestes sont simulés en levant les événements
/// des commandes : la souris de l'utilisateur n'est pas touchée.
/// </summary>
internal static class UiTests
{
    public static void Run(string? capture)
    {
        Console.WriteLine("La carte");
        var path = Path.Combine(Path.GetTempPath(), $"boussole-ui-{Guid.NewGuid():N}.json");
        using var dummies = new Dummies();
        var system = new Win32WindowSystem();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow(path) { LinkName = "Boussole.Essai." + Guid.NewGuid() };
        try
        {
            var a = dummies.Open("Essai A", "--sound");
            var b = dummies.Open("Essai B");
            var originals = new[] { a, b }.ToDictionary(w => w.Handle, w => system.GetBounds(w.Handle));
            window.Show();
            Pump(1500);
            var board = window.Board;
            var map = window.Editor;
            var handle = new WindowInteropHelper(window).Handle;
            var area = system.WorkArea;
            WindowEntry first = null!, second = null!;

            double MiniWidth() => Find<Canvas>(window, c => c.Children.OfType<WindowTile>().Any())!.Width;
            double MiniHeight() => Find<Canvas>(window, c => c.Children.OfType<WindowTile>().Any())!.Height;
            WindowTile Tile(WindowEntry entry) => map.Tiles[entry.Id];
            Button HeaderButton(string name) => Find<Button>(window, x => AutomationProperties.GetName(x) == name)!;
            void Hotkey(ShortcutAction action)
            {
                PostMessage(handle, 0x0312, (nint)(int)action, 0);
                Pump(1200);
            }

            Check.Run("chaque application ajoutée a sa mini-fenêtre, à ses proportions", () =>
            {
                first = board.Add(a, Zone.Center);
                second = board.Add(b, Zone.Center);
                Pump(500);
                Check.Equal(2, map.Tiles.Count, "mini-fenêtres");
                Check.True(Math.Abs(Tile(first).Width - first.Area.Width * MiniWidth()) < 1, "largeur");
                Check.True(first.Area.Width < 0.6 && first.Area != second.Area, $"{first.Area} {second.Area}");
            });

            Check.Run("glisser une mini-fenêtre la place où on la lâche", () =>
            {
                board.Move(first, Zone.Center, new RelativeRect(0, 0, 0.5, 0.5));
                Pump(300);
                Drag(Tile(first).Body, 0.5 * MiniWidth() + 3, 0.5 * MiniHeight() - 2);
                Pump(300);
                Check.Equal(new RelativeRect(0.5, 0.5, 0.5, 0.5), first.Rect, "place (aimantée)");
                Pump(300);
                Near(first.Rect.ToPixels(area), system.GetBounds(a.Handle), "fenêtre");
            });

            Check.Run("elle passe d'un écran à l'autre, même par-dessus les autres", () =>
            {
                var from = OriginOf(window, Zone.Center);
                var to = OriginOf(window, Zone.Right);
                var thumb = Tile(first).Body;
                thumb.RaiseEvent(new DragStartedEventArgs(0, 0));
                thumb.RaiseEvent(new DragDeltaEventArgs(to.X - from.X, to.Y - from.Y));
                Pump(300);
                if (capture is not null) Save(window, Path.ChangeExtension(capture, ".glisser.png"));
                thumb.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                Pump(500);
                Check.Equal(Zone.Right, first.Zone, "écran");
                Check.Equal(new RelativeRect(0.5, 0.5, 0.5, 0.5), first.Rect, "place");
                Hidden(system, a, "A");
            });

            Check.Run("lâcher en dehors des écrans ne change rien", () =>
            {
                var before = (first.Zone, first.Rect);
                Drag(Tile(first).Body, -3000, -2000);
                Pump(300);
                Check.Equal(before, (first.Zone, first.Rect), "case");
            });

            Check.Run("tirer un bord redimensionne la fenêtre", () =>
            {
                Drag(Tile(first).Handles[Grip.Left], -0.25 * MiniWidth(), 40);
                Pump(300);
                Check.Equal(new RelativeRect(0.25, 0.5, 0.75, 0.5), first.Rect, "élargie à gauche seulement");
                Drag(Tile(first).Handles[Grip.Left | Grip.Top], 0.25 * MiniWidth(), -0.5 * MiniHeight());
                Pump(300);
                Check.Equal(new RelativeRect(0.5, 0, 0.5, 1), first.Rect, "par le coin");
                HeaderButton("Aller à Droite").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(1500);
                Near(first.Rect.ToPixels(area), system.GetBounds(a.Handle), "fenêtre");
                Check.True(window.WindowState == WindowState.Minimized, "la carte aurait dû s'effacer");
            });

            Check.Run("les flèches avancent d'un demi-écran, Origine revient au centre", () =>
            {
                board.Move(first, Zone.Right, new RelativeRect(0, 0, 0.5, 1));
                board.Move(second, Zone.Center, new RelativeRect(0.5, 0, 0.5, 1));
                Pump(300);
                Hotkey(ShortcutAction.Left);
                Check.True(Math.Abs(board.Camera.X - 0.5) < 0.01, $"position {board.Camera.X}");
                Check.True(system.IsShowing(a.Handle) && system.IsShowing(b.Handle), "les deux écrans à moitié");
                Hotkey(ShortcutAction.Home);
                Check.Equal(0.0, board.Camera.X, "centre");
                Hidden(system, a, "A");
                Hotkey(ShortcutAction.Right);
                Hotkey(ShortcutAction.Map);
                Check.True(window.WindowState == WindowState.Normal, "carte fermée");
                if (capture is not null) Save(window, capture);
            });

            Check.Run("maintenir Ctrl+Alt+flèche fait défiler jusqu'au relâchement", () =>
            {
                Hotkey(ShortcutAction.Home);
                // Si un autre programme tient le raccourci, on ne simule pas de frappe : elle lui reviendrait.
                var warning = ((TextBlock)window.FindName("WarningText")).Text;
                Check.True(warning.Length == 0, warning);
                var seen = new List<double>();
                try
                {
                    Stroke(0x11, down: true);
                    Stroke(0x12, down: true);
                    Stroke(0x27, down: true);
                    for (var i = 0; i < 7; i++)
                    {
                        Pump(100);
                        seen.Add(board.Camera.X);
                    }
                }
                finally
                {
                    Stroke(0x27, down: false);
                    Stroke(0x12, down: false);
                    Stroke(0x11, down: false);
                }
                Pump(800);
                var stopped = board.Camera.X;
                var trace = string.Join(" ", seen.Select(x => x.ToString("0.00")));
                Check.True(seen.Distinct().Count() >= 5 && seen.Zip(seen.Skip(1)).All(p => p.Second >= p.First), $"trace {trace}");
                Check.True(stopped >= seen[^1] - 0.001 && stopped is > 0.4 and <= 1, $"arrêt à {stopped:0.00} après {trace}");
                Pump(500);
                Check.Equal(stopped, board.Camera.X, "immobile ensuite");

                // Avec Maj en plus : un écran entier, même après un appui très court.
                Hotkey(ShortcutAction.Home);
                try
                {
                    Stroke(0x11, down: true);
                    Stroke(0x12, down: true);
                    Stroke(0x10, down: true);
                    Stroke(0x27, down: true);
                }
                finally
                {
                    Stroke(0x27, down: false);
                    Stroke(0x10, down: false);
                    Stroke(0x12, down: false);
                    Stroke(0x11, down: false);
                }
                Pump(1200);
                Check.Equal(1.0, board.Camera.X, "saut");
                Hotkey(ShortcutAction.Map);
            });

            Check.Run("le bouton du milieu le verrouille : un saut fait alors glisser par-dessus", () =>
            {
                Button Lock() => HeaderButton("Verrouiller le milieu");
                Hotkey(ShortcutAction.Home);
                board.Move(first, Zone.Right, new RelativeRect(0, 0, 0.8, 1));
                board.Move(second, Zone.Center, new RelativeRect(0.25, 0, 0.5, 1));
                Pump(300);
                Lock().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(500);
                Check.True(board.Config.LockCenter, "pas verrouillé");
                Check.Equal("Verrouillé", Label(Lock()), "bouton");
                var home = system.GetBounds(b.Handle);
                Hotkey(ShortcutAction.JumpRight);
                Check.Equal(1.0, board.Camera.X, "à droite");
                Near(home, system.GetBounds(b.Handle), "le milieu n'a pas bougé");
                Near(first.Rect.ToPixels(area), system.GetBounds(a.Handle), "la droite est là");
                Hotkey(ShortcutAction.Lock);
                Check.True(!board.Config.LockCenter, "le raccourci ne l'a pas libéré");
                Check.True(!system.IsShowing(b.Handle), "le milieu aurait dû partir");
                Hotkey(ShortcutAction.JumpLeft);
                Near(home, system.GetBounds(b.Handle), "retour");
                Hotkey(ShortcutAction.Map);
            });

            Check.Run("désactiver un côté le grise et empêche d'y aller", () =>
            {
                Button Side() => HeaderButton("Activer ou désactiver Droite");
                Side().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(500);
                Check.True(!board.Config.IsOpen(Zone.Right), "toujours actif");
                Check.Equal("Réactiver", Label(Side()), "bouton");
                Check.Equal(Visibility.Collapsed, HeaderButton("Ajouter à Droite").Visibility, "ajout");
                Near(originals[a.Handle], system.GetBounds(a.Handle), "fenêtre de droite rendue");
                Check.Equal(2, map.Tiles.Count, "les cases sont gardées");
                Hotkey(ShortcutAction.Right);
                Check.Equal(0.0, board.Camera.X, "parti à droite");
                if (capture is not null) Save(window, Path.ChangeExtension(capture, ".desactive.png"));
                Hotkey(ShortcutAction.Map);
                Side().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(500);
                Check.True(board.Config.IsOpen(Zone.Right) && !system.IsShowing(a.Handle), "pas repris");
            });

            Check.Run("on change un raccourci en tapant la nouvelle combinaison", () =>
            {
                var config = board.Config;
                var dialog = new ShortcutsWindow(config) { Owner = window };
                dialog.Show();
                try
                {
                    Pump(400);
                    var chosen = new Shortcut(KeyModifiers.Ctrl | KeyModifiers.Alt, 'J');
                    dialog.Wait(ShortcutAction.JumpRight);
                    dialog.Take(Key.LeftCtrl, ModifierKeys.Control);
                    dialog.Take(Key.J, ModifierKeys.Control | ModifierKeys.Alt);
                    Check.Equal(chosen, config.ShortcutFor(ShortcutAction.JumpRight), "nouveau");

                    dialog.Wait(ShortcutAction.Home);
                    dialog.Take(Key.K, ModifierKeys.None);
                    Check.True(dialog.Message.Contains("Ctrl, Alt ou Win"), dialog.Message);
                    dialog.Take(Key.J, ModifierKeys.Control | ModifierKeys.Alt);
                    Check.Equal(chosen, config.ShortcutFor(ShortcutAction.Home), "repris");
                    Check.True(config.ShortcutFor(ShortcutAction.JumpRight).IsNone, "en double");
                    Check.True(dialog.Message.Contains("n'a plus de raccourci"), dialog.Message);

                    if (capture is not null) Picture((FrameworkElement)dialog.Content, dialog.Background, Path.ChangeExtension(capture, ".raccourcis.png"));
                    config.Shortcuts.Clear();
                }
                finally
                {
                    dialog.Close();
                }
            });

            Check.Run("le bouton son ouvre un volet qui règle le volume de l'application", () =>
            {
                var mixer = new AudioMixer();
                var initial = mixer.Read([a.ProcessId])[a.ProcessId];
                try
                {
                    Tile(first).SoundButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Pump(400);
                    Check.True(map.Sound.Volume.IsEnabled, "volume grisé");
                    map.Sound.Volume.Value = 30;
                    map.Sound.Mute.IsChecked = true;
                    Pump(300);
                    var now = mixer.Read([a.ProcessId])[a.ProcessId];
                    Check.True(Math.Abs(now.Volume - 0.3f) < 0.01f, $"volume {now.Volume}");
                    Check.True(now.Muted, "pas coupé");
                    Check.Equal("\uE74F", (string)Tile(first).SoundButton.Content, "icône");
                }
                finally
                {
                    mixer.SetVolume(a.ProcessId, initial.Volume);
                    mixer.SetMuted(a.ProcessId, initial.Muted);
                    map.Sound.Close();
                }
            });

            Check.Run("le clic droit propose des tailles et le retrait sans fermer", () =>
            {
                var menu = Tile(second).Body.ContextMenu!;
                var sizes = menu.Items.OfType<MenuItem>().First(i => (string)i.Header == "Taille");
                Click(sizes.Items.OfType<MenuItem>().First(i => (string)i.Header == "Moitié gauche"));
                Pump(400);
                Check.Equal(new RelativeRect(0, 0, 0.5, 1), second.Rect, "taille");
                Click(Tile(second).Body.ContextMenu!.Items.OfType<MenuItem>().First(i => ((string)i.Header).StartsWith("Retirer")));
                Pump(500);
                Check.Equal(1, map.Tiles.Count, "mini-fenêtres");
                Near(originals[b.Handle], system.GetBounds(b.Handle), "B rendue");
            });

            Check.Run("Clear vide les cinq écrans et remet tout comme avant", () =>
            {
                second = board.Add(b, Zone.Down);
                Pump(300);
                window.ClearAll();
                Pump(700);
                Check.Equal(0, map.Tiles.Count, "mini-fenêtres");
                Near(originals[a.Handle], system.GetBounds(a.Handle), "A");
                Near(originals[b.Handle], system.GetBounds(b.Handle), "B");
            });

            Check.Run("un emplacement libre enregistre la scène, un clic la remet en place", () =>
            {
                first = board.Add(a, Zone.Center);
                second = board.Add(b, Zone.Right);
                board.Move(first, Zone.Center, new RelativeRect(0, 0, 0.5, 1));
                board.Move(second, Zone.Right, new RelativeRect(0.5, 0, 0.5, 1));
                Pump(300);
                window.AskName = (_, _) => "Essai";
                Press(HeaderButton("Scène 1"));
                Pump(500);
                Check.Equal("Essai", board.Config.Scenes[0]?.Name, "nom");

                board.Move(first, Zone.Up, new RelativeRect(0, 0, 1, 1));
                board.Move(second, Zone.Center, new RelativeRect(0, 0, 1, 1));
                Pump(300);
                Press(HeaderButton("Scène 1"));
                Pump(700);
                Check.Equal(Zone.Center, board.EntryFor(a.Handle)!.Zone, "A");
                Check.Equal(Zone.Right, board.EntryFor(b.Handle)!.Zone, "B");
                Near(new RelativeRect(0, 0, 0.5, 1).ToPixels(area), system.GetBounds(a.Handle), "A");
                Hidden(system, b, "B");
                if (capture is not null)
                {
                    window.ShowMap();
                    Pump(400);
                    Save(window, Path.ChangeExtension(capture, ".scenes.png"));
                }
            });

            Check.Run("une application fermée est proposée, puis rouverte à sa place si l'on dit oui", () =>
            {
                system.Close(b.Handle);
                Check.True(dummies.Exited(b), "B toujours ouverte");
                Pump(500);

                var asked = new List<Question>();
                var launched = 0;
                window.Start = _ =>
                {
                    launched++;
                    dummies.Open("Essai B");
                    return true;
                };
                window.Ask = question =>
                {
                    asked.Add(question);
                    return false;
                };
                Press(HeaderButton("Scène 1"));
                Pump(700);
                Check.Equal("Ouvrir les applications ?", asked.Single().Title, "question");
                Check.Equal(1, asked[0].Apps!.Count, "applications citées");
                Check.Equal(0, launched, "lancées malgré « Non »");

                window.Ask = question =>
                {
                    asked.Add(question);
                    return true;
                };
                Press(HeaderButton("Scène 1"));
                for (var i = 0; i < 30 && window.Launches.Busy; i++) Pump(500);
                Check.Equal(1, launched, "lancées");
                Check.True(!window.Launches.Busy && window.Launches.Failed.Count == 0, "attente non terminée");
                var entry = board.Config.Windows.Single(e => e.Zone == Zone.Right);
                var reopened = board.HandleOf(entry);
                Check.True(reopened != 0 && reopened != b.Handle, "pas rattachée");
                Check.True(!system.IsShowing(reopened), "elle devrait attendre sur l'écran de droite");
                window.ClearAll();
                Pump(700);
            });

            Check.Run("le mode sombre s'applique à toute la carte", () =>
            {
                var appearance = (ComboBox)window.FindName("AppearanceBox");
                first = board.Add(a, Zone.Center);
                Pump(400);
                appearance.SelectedIndex = (int)Appearance.Dark;
                Pump(600);
                var background = ((SolidColorBrush)window.Background).Color;
                Check.True(background.R < 0x40 && background.B < 0x50, $"fond {background}");
                if (capture is not null)
                {
                    window.ShowMap();
                    Pump(400);
                    Save(window, Path.ChangeExtension(capture, ".sombre.png"));
                    Windows(board.Config, capture);
                }
                appearance.SelectedIndex = (int)Appearance.Light;
                Pump(400);
                Check.True(((SolidColorBrush)window.Background).Color.R > 0xE0, "retour au clair");
                if (capture is not null) Windows(board.Config, capture);
                window.ClearAll();
                Pump(500);
            });

            Check.Run("une fenêtre réduite est signalée sur sa mini-fenêtre", () =>
            {
                b = system.ListWindows().First(w => w.Title == "Essai B"); // relancée entre-temps
                first = board.Add(a, Zone.Up);
                second = board.Add(b, Zone.Up);
                window.ShowMap();
                Pump(500);
                system.Minimize(a.Handle);
                Pump(2500);
                Check.True($"{Tile(first).Body.ToolTip}".Contains("réduite"), $"{Tile(first).Body.ToolTip}");
            });

            Check.Run("la croix ferme l'application et enlève sa case", () =>
            {
                Press(Tile(first).CloseButton);
                Pump(1500);
                Check.True(dummies.Exited(a), "toujours ouverte");
                Check.True(!board.Config.Windows.Contains(first), "case restée");
            });

            Check.Run("fermée après l'arrivée d'une scène, elle se ferme aussi", () =>
            {
                board.SaveScene(0, "Essai");
                window.ClearAll();
                Pump(500);
                window.LoadScene(0);
                Pump(1500);
                var entry = board.EntryFor(b.Handle)!;
                window.ShowMap();
                Pump(500);
                Press(Tile(entry).CloseButton);
                Pump(1500);
                Check.True(dummies.Exited(b), "toujours ouverte");
                Check.Equal(0, map.Tiles.Count, "case restée");
                Check.Equal(1, board.Config.Scenes[0]!.Windows.Count, "la scène, elle, la garde");
            });
        }
        finally
        {
            window.Close();
            app.Shutdown();
            File.Delete(path);
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static string Label(Button button) => ((Panel)button.Content).Children.OfType<TextBlock>().Last().Text;

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // Les fenêtres annexes, photographiées pour les relire.
    private static void Windows(AppConfig config, string capture)
    {
        var theme = ThemeManager.Dark ? "sombre" : "clair";
        var apps = new[]
        {
            new AppLine(null, "Google Chrome, profil « Travail »", "https://exemple.fr/tableau-de-bord"),
            new AppLine(null, "Spotify", "Spotify Premium"),
        };
        foreach (var (name, dialog) in new (string, Window)[]
                 {
                     ("bienvenue", new WelcomeWindow(config.ShortcutFor, InstallOffer.Install)),
                     ("question", new DialogWindow(new Question("Ouvrir les applications ?",
                         "La scène « Stream » utilise 2 applications qui ne sont pas ouvertes.", "Oui, les ouvrir", "Non", apps))),
                     ("nom", new NameWindow("Nom de la scène", "Scène 2")),
                 })
        {
            dialog.ShowActivated = false;
            dialog.Show();
            Pump(500);
            var content = (FrameworkElement)dialog.Content;
            var margin = content.Margin;
            var frame = new Size(content.ActualWidth + margin.Left + margin.Right, content.ActualHeight + margin.Top + margin.Bottom);
            Picture(content, dialog.Background, Path.ChangeExtension(capture, $".{name}.{theme}.png"), frame);
            dialog.Close();
        }
    }

    private static void Drag(Thumb thumb, double dx, double dy)
    {
        thumb.RaiseEvent(new DragStartedEventArgs(0, 0));
        thumb.RaiseEvent(new DragDeltaEventArgs(dx, dy));
        thumb.RaiseEvent(new DragCompletedEventArgs(dx, dy, false));
    }

    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    // La miniature d'un écran, repérée par la position de sa carte dans la grille.
    private static Point OriginOf(MainWindow window, Zone zone)
    {
        var (x, y) = ZoneMap.Offset(zone);
        var card = Find<Border>(window, b => b.GetType().Name == "ZoneCard" &&
                                              Grid.GetColumn(b) == x + 1 && Grid.GetRow(b) == y + 1)!;
        var mini = Find<Canvas>(card, _ => true)!;
        return mini.TransformToAncestor((Visual)window.FindName("Surface")).Transform(new Point());
    }

    private static T? Find<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found && match(found)) return found;
            if (Find(child, match) is { } deeper) return deeper;
        }
        return null;
    }

    private static void Save(MainWindow window, string file) =>
        Picture((FrameworkElement)window.FindName("Page"), window.Background, file);

    private static void Picture(FrameworkElement surface, Brush background, string file, Size? frame = null)
    {
        var bounds = new Rect(frame ?? new Size(surface.ActualWidth, surface.ActualHeight));
        var picture = new DrawingVisual();
        using (var drawing = picture.RenderOpen())
        {
            drawing.DrawRectangle(background, null, bounds);
            // La zone de l'image compte depuis le coin du parent : la marge de l'élément y est déjà.
            drawing.DrawRectangle(new VisualBrush(surface) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds }, null, bounds);
        }
        var bitmap = new RenderTargetBitmap((int)bounds.Width, (int)bounds.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    // La flèche est une touche « étendue » (1) ; 2 = relâchement.
    private static void Stroke(byte key, bool down) => keybd_event(key, 0, (down ? 0u : 2u) | (key == 0x27 ? 1u : 0u), 0);

    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
}
