using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Boussole.Core;
using Boussole.UI;

namespace Atelier;

/// <summary>
/// La démonstration, image par image. La carte, la logique de défilement et les questions sont celles de Boussole ;
/// seuls le bureau et les applications sont inventés. Rien n'est filmé sur le vrai écran.
/// </summary>
internal sealed class Film
{
    public const int Fps = 12;
    private const int Width = 1200, Height = 750;
    private static readonly Rect Monitor = new(240, 165, 720, 405);
    private static readonly double Zoom = Monitor.Width / FakeDesktop.Width;

    private static readonly Color Night = Color.FromRgb(0x17, 0x0F, 0x27);
    private static readonly Color Violet = Color.FromRgb(0x8B, 0x5C, 0xE0);
    private static readonly Color Pink = Color.FromRgb(0xF5, 0x90, 0xB4);

    private readonly string _frames;
    private readonly string _pictures;
    private readonly FakeDesktop _desktop = new();
    private readonly MainWindow _map;
    private readonly Border _host = new();
    private readonly FrameworkElement _page;
    private readonly HudWindow _hud = new();
    private readonly FrameworkElement _hudCard;
    private readonly List<App> _toOpen = [];
    private Question? _question;
    private int _frame;

    private string _caption = "";
    private string[] _keys = [];
    private Point? _cursor;
    private int _click = -100;
    private int _hudUntil;

    private Board Board => _map.Board;

    public Film(string frames, string pictures)
    {
        (_frames, _pictures) = (frames, pictures);
        Directory.CreateDirectory(frames);
        Directory.CreateDirectory(pictures);

        var settings = Path.Combine(Path.GetTempPath(), $"boussole-film-{Guid.NewGuid():N}.json");
        ConfigStore.Save(settings, new AppConfig { Welcomed = true, Appearance = Appearance.Light });
        _map = new MainWindow(settings, _desktop);
        _map.ApplyShortcuts();
        _map.Ask = question =>
        {
            _question = question;
            return true;
        };
        _map.Start = launch =>
        {
            _toOpen.Add(App.All.First(app => app.Path == launch.Path));
            return true;
        };

        // La carte est dessinée sans jamais ouvrir sa fenêtre.
        var viewbox = (Viewbox)_map.Content;
        _page = (FrameworkElement)viewbox.Child;
        viewbox.Child = null;
        _host.Child = _page;
        // Rattachée à la fenêtre (jamais ouverte), la carte suit les changements de thème.
        _map.Content = _host;
        _host.SetResourceReference(Border.BackgroundProperty, "Bg");
        _host.SetResourceReference(TextElement.ForegroundProperty, "Text");
        TextElement.SetFontFamily(_host, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        TextElement.SetFontSize(_host, 13);

        _hudCard = _hud.Card;
        _hud.Content = null;
        _hudCard.Width = 220;
        _hudCard.Height = 164;
        TextElement.SetFontFamily(_hudCard, new FontFamily("Segoe UI Variable Text, Segoe UI"));

        Prepare();
        File.Delete(settings);
    }

    // Deux scènes enregistrées ; le navigateur et le carnet sont ensuite fermés.
    private void Prepare()
    {
        var stage = _desktop.Open(App.Stage);
        var chat = _desktop.Open(App.Chat);
        var music = _desktop.Open(App.Music);
        var notes = _desktop.Open(App.Notes);
        var browser = _desktop.Open(App.Browser);
        var gallery = _desktop.Open(App.Gallery);

        void Put(FakeDesktop.Window window, Zone zone, double x, double y, double width, double height) =>
            Board.Move(Board.Add(_desktop.Info(window), zone), zone, new RelativeRect(x, y, width, height));

        Put(browser, Zone.Center, 0, 0, 0.6, 1);
        Put(notes, Zone.Center, 0.6, 0, 0.4, 1);
        Put(chat, Zone.Right, 0, 0, 0.5, 1);
        Board.SaveScene(1, "Travail");
        Board.Clear();

        Put(stage, Zone.Center, 0, 0, 0.66, 1);
        Put(chat, Zone.Center, 0.66, 0, 0.34, 1);
        Put(music, Zone.Right, 0, 0.08, 0.62, 0.84);
        Put(gallery, Zone.Left, 0.38, 0.08, 0.62, 0.84);
        Board.SaveScene(0, "Stream");
        _desktop.Close(notes.Handle);
        _desktop.Close(browser.Handle);
        Board.Refresh();
        Settle();
    }

    public int Make()
    {
        Pictures();
        Title();
        Scroll();
        Locked();
        Map();
        Scenes();
        Night_();
        End();
        return _frame;
    }

    // ----- Les séquences -----

    private void Title()
    {
        for (var i = 0; i < Fps * 2; i++) Write(p => Card(p, "Boussole", "Un bureau plus grand que ton écran"));
    }

    private void Scroll()
    {
        _caption = "Tes fenêtres sont rangées tout autour de ton écran";
        Screen(1.6);
        _caption = "Maintiens la flèche : l'écran voisin arrive petit à petit";
        _keys = ["Ctrl", "Alt", "→"];
        Screen(0.3);
        Board.Press(Direction.Right);
        Screen(1.5);
        Board.Release();
        Screen(1.1);
        _keys = ["Ctrl", "Alt", "Origine"];
        Board.GlideTo(Zone.Center);
        Screen(1.1);
        _keys = ["Ctrl", "Alt", "Maj", "←"];
        _caption = "Ou saute d'un écran entier";
        Board.Jump(Direction.Left);
        Screen(1.5);
        _keys = ["Ctrl", "Alt", "Origine"];
        Board.GlideTo(Zone.Center);
        Screen(1.0);
    }

    private void Locked()
    {
        _caption = "Verrouille le milieu : les côtés glissent par-dessus";
        _keys = ["Ctrl", "Alt", "L"];
        Board.SetLock(true);
        _hudUntil = _frame + Fps;
        Screen(0.9);
        _keys = ["Ctrl", "Alt", "Maj", "→"];
        Board.Jump(Direction.Right);
        Screen(1.8);
        _keys = ["Ctrl", "Alt", "Maj", "←"];
        Board.Jump(Direction.Left);
        Screen(1.0);
        _keys = ["Ctrl", "Alt", "L"];
        Board.SetLock(false);
        _hudUntil = _frame + 6;
        Screen(0.6);
        _keys = [];
    }

    private void Map()
    {
        _caption = "Sur la carte, glisse une fenêtre d'un écran à l'autre";
        Settle();
        var full = Full();
        Hold(1.0, full);

        var music = Board.Config.Windows.First(entry => entry.ProcessName == App.Music.Process);
        var tile = _map.Editor.Tiles[music.Id];
        var from = Centre(tile);
        var shift = Origin(Zone.Up) - Origin(music.Zone);
        Glide(new Point(from.X + 260, from.Y + 190), from, 0.6, full);
        _click = _frame;
        tile.Body.RaiseEvent(new DragStartedEventArgs(0, 0));
        var steps = (int)(Fps * 1.2);
        for (var i = 1; i <= steps; i++)
        {
            var t = Ease(i / (double)steps);
            tile.Body.RaiseEvent(new DragDeltaEventArgs(shift.X * t, shift.Y * t));
            _cursor = from + shift * t;
            Write(p => MapFrame(p, full));
        }
        tile.Body.RaiseEvent(new DragCompletedEventArgs(shift.X, shift.Y, false));
        Settle();
        _click = _frame;
        Hold(1.2, full);
    }

    private void Scenes()
    {
        _caption = "Cinq scènes : un clic et tout change de place";
        var full = Full();
        var close = new Rect(0, 0, 900, 540);
        var card = Named<Button>(_host, "Scène 2");
        var target = Centre(card);
        Move(full, close, 0.8);
        Glide(_cursor ?? new Point(500, 400), target, 0.8, close);
        _click = _frame;
        Hold(0.6, close);

        _cursor = null;
        _map.LoadScene(1);
        Settle();
        _caption = "Une application est fermée ? Boussole propose de la rouvrir";
        var dialog = Dialog(_question!);
        var place = new Rect((Width - dialog.Image.Width) / 2, (Height - dialog.Image.Height) / 2, dialog.Image.Width, dialog.Image.Height);
        for (var i = 0; i < Fps * 1.6; i++) Write(p => { Desktop(p); Popup(p, dialog.Image, place); });

        var yes = new Point(place.X + dialog.Yes.X, place.Y + dialog.Yes.Y);
        var start = new Point(place.Right - 40, place.Bottom + 90);
        for (var i = 1; i <= Fps; i++)
        {
            _cursor = start + (yes - start) * Ease(i / (double)Fps);
            Write(p => { Desktop(p); Popup(p, dialog.Image, place); });
        }
        _click = _frame;
        for (var i = 0; i < 6; i++) Write(p => { Desktop(p); Popup(p, dialog.Image, place); });
        _cursor = null;

        foreach (var app in _toOpen.ToList())
        {
            Screen(0.5);
            _desktop.Open(app).Born = _frame;
            _map.Launches.Tick();
            Settle();
        }
        _map.Launches.Cancel();
        ((Border)_map.FindName("Banner")).Visibility = Visibility.Collapsed;
        Screen(1.4);
        _caption = "Le reste t'attend toujours à côté";
        _keys = ["Ctrl", "Alt", "Maj", "→"];
        Board.Jump(Direction.Right);
        Screen(1.3);
        _keys = ["Ctrl", "Alt", "Origine"];
        Board.GlideTo(Zone.Center);
        Screen(0.9);
        _keys = [];
    }

    private void Night_()
    {
        _caption = "En clair ou en sombre, comme Windows ou à ton goût";
        Settle();
        var full = Full();
        var light = Page(1.0);
        Hold(0.8, full);
        ((ComboBox)_map.FindName("AppearanceBox")).SelectedIndex = (int)Appearance.Dark;
        Settle();
        var dark = Page(1.0);
        for (var i = 1; i <= 8; i++)
        {
            var share = i / 8.0;
            Write(p =>
            {
                Show(p, light, full, 1.0);
                p.Context.PushOpacity(share);
                Show(p, dark, full, 1.0);
                p.Context.Pop();
                Overlay(p);
            });
        }
        Hold(1.6, full);
    }

    private void End()
    {
        _caption = "";
        for (var i = 0; i < Fps * 2; i++) Write(p => Card(p, "Boussole", "Ctrl + Alt + Fin ouvre la carte. Ctrl + Alt + F1 à F5, les scènes."));
    }

    // ----- Les images fixes du README -----

    private void Pictures()
    {
        Settle();
        Save(Page(1.0), Path.Combine(_pictures, "carte-claire.png"));
        var appearance = (ComboBox)_map.FindName("AppearanceBox");
        appearance.SelectedIndex = (int)Appearance.Dark;
        Settle();
        Save(Page(1.0), Path.Combine(_pictures, "carte-sombre.png"));
        var question = new Question("Ouvrir les applications ?",
            "La scène « Travail » utilise 2 applications qui ne sont pas ouvertes.", "Oui, les ouvrir", "Non",
            [new AppLine(App.Browser.Icon, "Navigateur, profil « Travail »", "https://exemple.fr/recettes"),
             new AppLine(App.Notes.Icon, "Carnet", "Pense-bête du direct")]);
        Save(Dialog(question).Image, Path.Combine(_pictures, "ouvrir-les-applications.png"));
        appearance.SelectedIndex = (int)Appearance.Light;
        Settle();

        var welcome = new WelcomeWindow(Board.Config.ShortcutFor, InstallOffer.Install);
        var content = (FrameworkElement)welcome.Content;
        welcome.Content = null;
        Save(Framed(content, 560, "Bienvenue dans Boussole"), Path.Combine(_pictures, "bienvenue.png"));
    }

    // ----- La carte -----

    private void Settle()
    {
        // Les mises à jour différées de la carte, puis sa mise en page.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        _host.Measure(new Size(1320, double.PositiveInfinity));
        _host.Arrange(new Rect(_host.DesiredSize));
        _host.UpdateLayout();
        _map.Editor.ShowView();
        _host.UpdateLayout();
    }

    private Rect Full() => new(0, 0, _host.ActualWidth, _host.ActualHeight);

    private BitmapSource Page(double sharpness)
    {
        _host.UpdateLayout();
        return Snapshot(_host, sharpness);
    }

    private static BitmapSource Snapshot(FrameworkElement element, double sharpness)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * sharpness),
            (int)Math.Ceiling(element.ActualHeight * sharpness), 96 * sharpness, 96 * sharpness, PixelFormats.Pbgra32);
        bitmap.Render(element);
        return bitmap;
    }

    // La zone « view » de la page, ajustée sous la légende.
    private static (double Scale, Point Offset) Fit(Rect view)
    {
        const double top = 62;
        var scale = Math.Min(Width / view.Width, (Height - top - 6) / view.Height);
        return (scale, new Point((Width - view.Width * scale) / 2 - view.X * scale, top - view.Y * scale));
    }

    private static void Show(Painter p, BitmapSource page, Rect view, double sharpness)
    {
        var (scale, offset) = Fit(view);
        p.Context.PushClip(new RectangleGeometry(new Rect(offset.X + view.X * scale, offset.Y + view.Y * scale, view.Width * scale, view.Height * scale), 10, 10));
        p.Context.DrawImage(page, new Rect(offset.X, offset.Y, page.PixelWidth / sharpness * scale, page.PixelHeight / sharpness * scale));
        p.Context.Pop();
    }

    private void MapFrame(Painter p, Rect view)
    {
        Show(p, Page(1.4), view, 1.4);
        Overlay(p, Fit(view));
    }

    private void Hold(double seconds, Rect view)
    {
        var page = Page(1.4);
        for (var i = 0; i < Fps * seconds; i++) Write(p => { Show(p, page, view, 1.4); Overlay(p, Fit(view)); });
    }

    private void Move(Rect from, Rect to, double seconds)
    {
        var page = Page(1.4);
        var steps = (int)(Fps * seconds);
        for (var i = 1; i <= steps; i++)
        {
            var t = Ease(i / (double)steps);
            var view = new Rect(Mix(from.X, to.X, t), Mix(from.Y, to.Y, t), Mix(from.Width, to.Width, t), Mix(from.Height, to.Height, t));
            Write(p => { Show(p, page, view, 1.4); Overlay(p, Fit(view)); });
        }
    }

    // Le pointeur va d'un point de la page à un autre.
    private void Glide(Point from, Point to, double seconds, Rect view)
    {
        var page = Page(1.4);
        var steps = (int)(Fps * seconds);
        for (var i = 1; i <= steps; i++)
        {
            _cursor = from + (to - from) * Ease(i / (double)steps);
            Write(p => { Show(p, page, view, 1.4); Overlay(p, Fit(view)); });
        }
    }

    private Point Origin(Zone zone)
    {
        var (x, y) = ZoneMap.Offset(zone);
        var card = All<Border>(_host).First(b => b.GetType().Name == "ZoneCard" && Grid.GetColumn(b) == x + 1 && Grid.GetRow(b) == y + 1);
        return All<Canvas>(card).Last(c => c.Width > 100).TransformToAncestor(_host).Transform(new Point());
    }

    private Point Centre(FrameworkElement element) =>
        element.TransformToAncestor(_host).Transform(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

    private static T Named<T>(DependencyObject root, string name) where T : DependencyObject =>
        All<T>(root).First(element => AutomationProperties.GetName(element) == name);

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    // ----- Les boîtes de dialogue -----

    private static (BitmapSource Image, Point Yes) Dialog(Question question)
    {
        var window = new DialogWindow(question);
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var image = Framed(content, 470, "Boussole");
        var yes = All<Button>(content).First(b => b.IsDefault);
        var frame = (FrameworkElement)VisualTreeHelper.GetParent(content);
        return (image, yes.TransformToAncestor(frame).Transform(new Point(yes.ActualWidth / 2, yes.ActualHeight / 2)));
    }

    // Une fenêtre de Windows autour d'un contenu : sa barre de titre et son cadre.
    private static BitmapSource Framed(FrameworkElement content, double width, string title)
    {
        var bar = new DockPanel { Height = 34, Margin = new Thickness(14, 0, 14, 0) };
        var cross = new TextBlock { Text = "✕", VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(cross, Dock.Right);
        bar.Children.Add(cross);
        bar.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
        var stack = new StackPanel();
        stack.Children.Add(bar);
        stack.Children.Add(content);

        var frame = new Border { Child = stack, Width = width, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BackgroundProperty, "Bg");
        frame.SetResourceReference(Border.BorderBrushProperty, "Primary");
        frame.SetResourceReference(TextElement.ForegroundProperty, "Text");
        TextElement.SetFontFamily(frame, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        TextElement.SetFontSize(frame, 13);
        frame.Measure(new Size(width, double.PositiveInfinity));
        frame.Arrange(new Rect(frame.DesiredSize));
        frame.UpdateLayout();
        return Snapshot(frame, 1.25);
    }

    private void Popup(Painter p, BitmapSource image, Rect place)
    {
        p.Box(new Rect(place.X + 8, place.Y + 12, place.Width, place.Height), Color.FromArgb(0x60, 0, 0, 0), 12);
        p.Context.DrawImage(image, place);
        Cursor(p, _cursor);
    }

    // ----- Le faux écran -----

    private void Screen(double seconds)
    {
        for (var i = 0; i < Fps * seconds; i++)
        {
            Write(Desktop);
            if (Board.Advance(1.0 / Fps) || Board.Camera.Moving) _hudUntil = _frame + 8;
        }
        Settle();
    }

    private void Desktop(Painter p)
    {
        Plan(p);
        p.Box(new Rect(Monitor.X - 12, Monitor.Y - 12, Monitor.Width + 24, Monitor.Height + 24), Color.FromRgb(0x08, 0x05, 0x10), 16);

        var context = p.Context;
        context.PushClip(new RectangleGeometry(Monitor, 6, 6));
        context.PushTransform(new TranslateTransform(Monitor.X, Monitor.Y));
        context.PushTransform(new ScaleTransform(Zoom, Zoom));

        var screen = new Rect(0, 0, FakeDesktop.Width, FakeDesktop.Height);
        p.Gradient(screen, Color.FromRgb(0x3D, 0x26, 0x6E), Color.FromRgb(0x8A, 0x52, 0xAE));
        foreach (var (x, y, size, turn) in new[] { (1150.0, 110.0, 80.0, 10.0), (1060.0, 190.0, 46.0, 40.0), (110.0, 600.0, 62.0, -15.0), (640.0, 90.0, 30.0, 70.0) })
            Sakura(p, new Point(x, y), size, turn, 0.55);

        foreach (var window in _desktop.Stack.Where(w => !w.Minimized))
        {
            var age = Math.Min(1, (_frame - window.Born) / 5.0);
            var r = new Rect(window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height);
            var grown = 0.88 + 0.12 * Ease(age);
            context.PushOpacity(age);
            context.PushTransform(new ScaleTransform(grown, grown, r.X + r.Width / 2, r.Y + r.Height / 2));
            DrawWindow(p, window.App, r);
            context.Pop();
            context.Pop();
        }
        TaskBar(p);

        if (_frame < _hudUntil)
        {
            _hud.Set(Board.Camera, Board.Config);
            _hudCard.Measure(new Size(220, 164));
            _hudCard.Arrange(new Rect(0, 0, 220, 164));
            _hudCard.UpdateLayout();
            context.DrawRectangle(new VisualBrush(_hudCard), null, new Rect(FakeDesktop.Width / 2.0 - 143, FakeDesktop.Height - 270, 286, 213));
        }

        context.Pop();
        context.Pop();
        context.Pop();
        Overlay(p);
    }

    // Ce qui attend hors de l'écran, en transparence : la place de chaque fenêtre sur le plan.
    private void Plan(Painter p)
    {
        var area = _desktop.WorkArea;
        var context = p.Context;
        context.PushTransform(new TranslateTransform(Monitor.X, Monitor.Y));
        context.PushTransform(new ScaleTransform(Zoom, Zoom));
        foreach (var zone in Enum.GetValues<Zone>())
        {
            var (x, y) = ZoneMap.Offset(zone);
            var (cx, cy) = zone == Zone.Center && Board.Config.LockCenter ? (0.0, 0.0) : (Board.Camera.X, Board.Camera.Y);
            var place = new Rect((x - cx) * area.Width + 10, (y - cy) * FakeDesktop.Height + 10, area.Width - 20, FakeDesktop.Height - 20);
            context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xA9, 0x7F, 0xF0)), 3) { DashStyle = DashStyles.Dash }, place, 18, 18);
            context.PushOpacity(0.34);
            foreach (var entry in Board.Config.Windows.Where(entry => entry.Zone == zone && Board.HandleOf(entry) != 0))
            {
                var app = App.ByProcess(entry.ProcessName);
                DrawWindow(p, app, new Rect((x - cx + entry.Area.X) * area.Width, (y - cy + entry.Area.Y) * area.Height,
                    entry.Area.Width * area.Width, entry.Area.Height * area.Height));
            }
            context.Pop();
        }
        context.Pop();
        context.Pop();
    }

    private static void DrawWindow(Painter p, App app, Rect r)
    {
        if (r.Width < 80 || r.Height < 80) return;
        p.Box(new Rect(r.X + 4, r.Y + 8, r.Width, r.Height), Color.FromArgb(0x50, 0, 0, 0), 10);
        p.Context.PushClip(new RectangleGeometry(r, 10, 10));
        p.Box(new Rect(r.X, r.Y, r.Width, 40), Color.FromRgb(0xF7, 0xF5, 0xFB));
        app.DrawIcon(p, new Rect(r.X + 12, r.Y + 9, 22, 22));
        p.Text(app.Title, r.X + 44, r.Y + 9, 17, Color.FromRgb(0x2B, 0x1B, 0x45), width: Math.Max(20, r.Width - 150));
        p.Text("—   ▢   ✕", r.Right - 98, r.Y + 9, 15, Color.FromRgb(0x6B, 0x58, 0x89));
        var body = new Rect(r.X, r.Y + 40, r.Width, r.Height - 40);
        p.Context.PushClip(new RectangleGeometry(body));
        app.Content(p, body);
        p.Context.Pop();
        p.Context.Pop();
    }

    private void TaskBar(Painter p)
    {
        var bar = new Rect(0, FakeDesktop.Height - FakeDesktop.TaskBar, FakeDesktop.Width, FakeDesktop.TaskBar);
        p.Box(bar, Color.FromRgb(0x24, 0x18, 0x3C));
        var x = FakeDesktop.Width / 2.0 - _desktop.Stack.Count * 22;
        foreach (var window in _desktop.Stack.OrderBy(w => w.Handle))
        {
            window.App.DrawIcon(p, new Rect(x + 8, bar.Y + 5, 26, 26));
            p.Box(new Rect(x + 15, bar.Bottom - 4, 12, 3), window.Minimized ? Color.FromRgb(0x6B, 0x58, 0x89) : Pink, 1.5);
            x += 44;
        }
    }

    // ----- Habillage -----

    private void Overlay(Painter p, (double Scale, Point Offset)? map = null)
    {
        if (_caption.Length > 0)
        {
            var width = Painter.Format(_caption, 23, Colors.White, true).Width + 52;
            var pill = new Rect((Width - width) / 2, 12, width, 42);
            p.Box(pill, Color.FromArgb(0xF2, 0x4A, 0x23, 0x86), 21);
            p.Outline(pill, Color.FromArgb(0xB0, 0xF5, 0x90, 0xB4), 1.5, 21);
            p.Text(_caption, Width / 2.0, 17, 23, Colors.White, bold: true, centered: true);
        }

        if (_keys.Length > 0 && map is null)
        {
            var widths = _keys.Select(key => Math.Max(58, Painter.Format(key, 22, Colors.White, true).Width + 34)).ToList();
            var x = (Width - widths.Sum() - 12 * (_keys.Length - 1)) / 2;
            for (var i = 0; i < _keys.Length; i++)
            {
                var key = new Rect(x, 612, widths[i], 54);
                p.Box(new Rect(key.X, key.Y + 5, key.Width, key.Height), Color.FromRgb(0x8E, 0x6B, 0xC4), 12);
                p.Box(key, Color.FromRgb(0xF6, 0xF1, 0xFD), 12);
                p.Text(_keys[i], key.X + key.Width / 2, key.Y + 12, 22, Color.FromRgb(0x3A, 0x1D, 0x6E), bold: true, centered: true);
                x += widths[i] + 12;
            }
        }

        if (map is var (scale, offset) && _cursor is { } point)
            Cursor(p, new Point(offset.X + point.X * scale, offset.Y + point.Y * scale));
    }

    private void Cursor(Painter p, Point? at)
    {
        if (at is not { } c) return;
        var since = _frame - _click;
        if (since is >= 0 and < 6)
            p.Context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 - since * 40), Pink.R, Pink.G, Pink.B)), 4), c, 10 + since * 5, 10 + since * 5);
        var arrow = Geometry.Parse("M 0,0 L 0,27 L 7,21 L 12,32 L 17,30 L 12,19 L 21,19 Z");
        p.Context.PushTransform(new TranslateTransform(c.X, c.Y));
        p.Context.DrawGeometry(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0x2B, 0x1B, 0x45)), 2), arrow);
        p.Context.Pop();
    }

    private static void Card(Painter p, string title, string subtitle)
    {
        p.Gradient(new Rect(0, 0, Width, Height), Color.FromRgb(0x2A, 0x16, 0x4F), Color.FromRgb(0x17, 0x0F, 0x27));
        foreach (var (x, y, size, turn) in new[]
                 {
                     (110.0, 96.0, 130.0, 12.0), (228.0, 66.0, 74.0, 40.0), (70.0, 226.0, 62.0, -20.0), (1096.0, 640.0, 140.0, -8.0),
                     (976.0, 690.0, 76.0, 30.0), (1136.0, 500.0, 58.0, 55.0), (330.0, 640.0, 30.0, 20.0), (880.0, 120.0, 34.0, -35.0),
                 })
            Sakura(p, new Point(x, y), size, turn, 0.9);

        p.Context.PushTransform(new TranslateTransform(Width / 2.0 - 88, 168));
        p.Context.PushTransform(new ScaleTransform(176 / 256.0, 176 / 256.0));
        p.Context.DrawDrawing(AppIcon.Draw(detailed: true));
        p.Context.Pop();
        p.Context.Pop();
        p.Text(title, Width / 2.0, 376, 76, Colors.White, bold: true, centered: true);
        p.Text(subtitle, Width / 2.0, 490, 27, Color.FromRgb(0xD9, 0xC9, 0xF5), centered: true);
    }

    private static void Sakura(Painter p, Point at, double size, double turn, double opacity)
    {
        var petal = Geometry.Parse("M 0,0 C -6,-10 -24,-22 -20,-40 C -18,-48 -10,-53 -5,-49 L 0,-42 L 5,-49 C 10,-53 18,-48 20,-40 C 24,-22 6,-10 0,0 Z");
        var context = p.Context;
        context.PushOpacity(opacity);
        for (var i = 0; i < 5; i++)
        {
            var transform = new TransformGroup();
            transform.Children.Add(new ScaleTransform(size / 100, size / 100));
            transform.Children.Add(new RotateTransform(turn + 72 * i));
            transform.Children.Add(new TranslateTransform(at.X, at.Y));
            context.PushTransform(transform);
            context.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xF2, 0xA7, 0xC3)), null, petal);
            context.Pop();
        }
        p.Circle(at.X, at.Y, size * 0.07, Color.FromRgb(0xC2, 0x3A, 0x69));
        context.Pop();
    }

    // ----- Écriture -----

    private void Write(Action<Painter> draw)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            var p = new Painter(context);
            p.Box(new Rect(0, 0, Width, Height), Night);
            draw(p);
        }
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Save(bitmap, Path.Combine(_frames, $"{_frame++:0000}.png"));
    }

    private static void Save(BitmapSource bitmap, string file)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    private static double Ease(double t) => t * t * (3 - 2 * t);
    private static double Mix(double a, double b, double t) => a + (b - a) * t;
}
