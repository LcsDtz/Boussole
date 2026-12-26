using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>La carte : les cinq miniatures, leurs mini-fenêtres et le glisser-déposer.</summary>
internal sealed class MapEditor
{
    private const double MiniWidth = 400;
    private const double DragThreshold = 4;

    private readonly IDesktop _desktop;
    private readonly Board _board;
    private readonly Grid _surface;
    private readonly AudioMixer _mixer;
    private readonly WindowMuter _muter;
    private readonly Dictionary<Zone, ZoneCard> _cards = [];
    private readonly Rectangle _view = new()
    {
        RadiusX = 6,
        RadiusY = 6,
        StrokeThickness = 3,
        StrokeDashArray = [3, 2],
        IsHitTestVisible = false,
    };
    private readonly Border _ghost = new()
    {
        BorderThickness = new Thickness(2),
        CornerRadius = new CornerRadius(8),
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
    };
    private string _signature = "";
    private IReadOnlyCollection<Zone> _neighbours = [];
    private Drag? _drag;

    public Dictionary<Guid, WindowTile> Tiles { get; } = [];
    public VolumePopup Sound { get; } = new();
    public bool IsDragging => _drag is not null;

    public event Action<Zone>? AddRequested;
    public event Action<Zone, nint>? GoRequested;
    public event Action<WindowEntry, Zone, RelativeRect>? MoveRequested;
    public event Action<WindowEntry>? RemoveRequested;
    public event Action<WindowEntry>? CloseRequested;
    public event Action? LockRequested;
    public event Action<Zone>? SideRequested;

    public MapEditor(IDesktop desktop, Board board, Grid surface, Grid map, Canvas overlay, AudioMixer mixer, WindowMuter muter, double aspect)
    {
        _desktop = desktop;
        _board = board;
        _view.SetResourceReference(Shape.StrokeProperty, "Accent");
        _surface = surface;
        _mixer = mixer;
        _muter = muter;

        (Zone Zone, int Row, int Column)[] places =
            [(Zone.Up, 0, 1), (Zone.Left, 1, 0), (Zone.Center, 1, 1), (Zone.Right, 1, 2), (Zone.Down, 2, 1)];
        foreach (var (zone, row, column) in places)
        {
            var card = new ZoneCard(zone, () => GoRequested?.Invoke(zone, 0), () => AddRequested?.Invoke(zone), () =>
            {
                if (zone == Zone.Center) LockRequested?.Invoke();
                else SideRequested?.Invoke(zone);
            });
            Grid.SetRow(card, row);
            Grid.SetColumn(card, column);
            map.Children.Add(card);
            _cards[zone] = card;
        }
        overlay.Children.Add(_view);
        overlay.Children.Add(_ghost);
        SetAspect(aspect);

        Sound.VolumeChosen += (entry, level) => WithProcess(entry, id => _mixer.SetVolume(id, level));
        Sound.MuteChosen += (entry, muted) =>
        {
            if (BrowserTabs.Supports(entry.ProcessName)) WindowMuteRequested?.Invoke(entry, muted);
            else WithProcess(entry, id => _mixer.SetMuted(id, muted));
            UpdateStates();
        };
        Sound.AllChosen += (entry, muted) =>
        {
            WithProcess(entry, id => _mixer.SetMuted(id, muted));
            UpdateStates();
        };
    }

    /// <summary>Couper ou rétablir une seule fenêtre de navigateur.</summary>
    public event Action<WindowEntry, bool>? WindowMuteRequested;

    // Rien pour les applications que Windows sait déjà distinguer.
    private MuteStatus? WindowMuteOf(WindowEntry entry) =>
        BrowserTabs.Supports(entry.ProcessName) ? _muter.StatusOf(_board.HandleOf(entry)) : null;

    /// <summary>Donne aux miniatures les proportions de l'écran utilisé.</summary>
    public void SetAspect(double aspect)
    {
        var height = Math.Round(MiniWidth / Math.Clamp(aspect, 1.0, 2.6));
        foreach (var card in _cards.Values)
        {
            card.Mini.Width = MiniWidth;
            card.Mini.Height = height;
        }
        _signature = "";
    }

    /// <summary>Les côtés de l'écran utilisé derrière lesquels se trouve un autre écran.</summary>
    public void SetNeighbours(IReadOnlyCollection<Zone> sides) => _neighbours = sides;

    /// <summary>Recrée les mini-fenêtres si le contenu du plan a changé.</summary>
    public void Rebuild()
    {
        // Reconstruire pendant un glissement ferait disparaître ce qu'on tient : ce sera fait au lâcher.
        if (IsDragging) return;

        var signature = string.Join(",", _board.Config.DisabledSides) + "|" +
            string.Join(";", _board.Config.Windows.Select(e => $"{e.Id}:{e.Zone}:{e.Area}:{_board.HandleOf(e)}"));
        if (signature != _signature)
        {
            _signature = signature;
            Tiles.Clear();
            foreach (var card in _cards.Values) card.Mini.Children.Clear();
            // L'ordre du plan est l'ordre d'empilement : la dernière touchée est dessus.
            foreach (var entry in _board.Config.Windows)
            {
                var tile = CreateTile(entry);
                Tiles[entry.Id] = tile;
                var card = _cards[entry.Zone];
                Canvas.SetLeft(tile, entry.Area.X * card.Mini.Width);
                Canvas.SetTop(tile, entry.Area.Y * card.Mini.Height);
                tile.Fit(entry.Area.Width * card.Mini.Width, entry.Area.Height * card.Mini.Height);
                card.Mini.Children.Add(tile);
            }
        }

        foreach (var (zone, card) in _cards)
        {
            card.SetState(_board.Config, _neighbours.Contains(zone));
            card.SetCurrent(zone == _board.Current);
            card.SetEmpty(card.Mini.Children.Count == 0);
        }
        UpdateStates();
        ShowView();
    }

    /// <summary>Met à jour titres, avertissements et son.</summary>
    public void UpdateStates()
    {
        var processIds = Tiles.Values
            .Select(tile => _board.HandleOf(tile.Entry))
            .Where(handle => handle != 0)
            .Select(_desktop.ProcessIdOf)
            .ToList();
        var audio = processIds.Count == 0 ? [] : _mixer.Read(processIds);

        foreach (var tile in Tiles.Values)
        {
            var entry = tile.Entry;
            var handle = _board.HandleOf(entry);
            var app = _desktop.AppNameOf(handle, entry.ProcessName);
            if (entry.Launch?.ProfileName is { Length: > 0 } profile) app += $" · {profile}";
            var title = AppNames.ShortTitle(handle != 0 ? _desktop.TitleOf(handle) : entry.Title,
                _desktop.AppNameOf(handle, entry.ProcessName));
            var blocked = _board.IsBlocked(entry);
            var problem = !_board.Config.IsOpen(entry.Zone) ? "côté désactivé"
                : handle == 0 ? "pas ouverte"
                : _board.IsClosing(entry) ? "fermeture…"
                : blocked ? "⚠ administrateur : déplacement refusé"
                : !_desktop.IsShown(handle) ? "masquée (zone de notification)"
                : _desktop.IsMinimized(handle) ? "réduite : double-clic pour la rouvrir"
                : null;
            var state = handle == 0 ? null : audio.GetValueOrDefault(_desktop.ProcessIdOf(handle));
            var alone = WindowMuteOf(entry);
            tile.Update(app, title, problem, handle != 0, state?.Muted == true || alone is not (null or MuteStatus.None), blocked);
            if (Sound.Entry?.Id == entry.Id) Sound.Update(state, alone);
        }
    }

    /// <summary>Le cadre pointillé qui montre ce que l'écran affiche en ce moment.</summary>
    public void ShowView()
    {
        if (!_surface.IsArrangeValid) _surface.UpdateLayout();
        if (!_cards[Zone.Center].Mini.IsDescendantOf(_surface)) return;

        var center = OriginOf(Zone.Center);
        var columns = OriginOf(Zone.Right).X - center.X;
        var rows = OriginOf(Zone.Down).Y - center.Y;
        _view.Width = _cards[Zone.Center].Mini.Width;
        _view.Height = _cards[Zone.Center].Mini.Height;
        Canvas.SetLeft(_view, center.X + _board.Camera.X * columns);
        Canvas.SetTop(_view, center.Y + _board.Camera.Y * rows);
    }

    private WindowTile CreateTile(WindowEntry entry)
    {
        var handle = _board.HandleOf(entry);
        var tile = new WindowTile(entry, handle != 0 ? _desktop.IconOf(handle) : _desktop.IconOfFile(entry.Launch?.Path));

        Wire(tile, tile.Body, Grip.Move);
        foreach (var (grip, thumb) in tile.Handles) Wire(tile, thumb, grip);

        tile.Body.MouseDoubleClick += (_, _) => GoRequested?.Invoke(entry.Zone, _board.HandleOf(entry));
        tile.Body.ContextMenu = MenuFor(entry);
        tile.CloseButton.Click += (_, _) => CloseRequested?.Invoke(entry);
        tile.SoundButton.Click += (_, _) =>
        {
            var window = _board.HandleOf(entry);
            var id = window == 0 ? 0 : _desktop.ProcessIdOf(window);
            var audio = window == 0 ? null : _mixer.Read([id]).GetValueOrDefault(id);
            Sound.Open(entry, _desktop.AppNameOf(window, entry.ProcessName), tile.SoundButton, audio, WindowMuteOf(entry));
        };
        return tile;
    }

    private ContextMenu MenuFor(WindowEntry entry)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Aller la voir", () => GoRequested?.Invoke(entry.Zone, _board.HandleOf(entry))));

        var sizes = new MenuItem { Header = "Taille" };
        (string Label, RelativeRect Rect)[] presets =
        [
            ("Plein écran", new(0, 0, 1, 1)),
            ("Moitié gauche", new(0, 0, 0.5, 1)),
            ("Moitié droite", new(0.5, 0, 0.5, 1)),
            ("Moitié haute", new(0, 0, 1, 0.5)),
            ("Moitié basse", new(0, 0.5, 1, 0.5)),
            ("Centrée", new(0.2, 0.15, 0.6, 0.7)),
        ];
        foreach (var (label, rect) in presets)
            sizes.Items.Add(Item(label, () => MoveRequested?.Invoke(entry, entry.Zone, rect)));
        menu.Items.Add(sizes);

        var send = new MenuItem { Header = "Envoyer vers" };
        foreach (var zone in Enum.GetValues<Zone>().Where(z => z != entry.Zone && _board.Config.IsOpen(z)))
            send.Items.Add(Item(ZoneMap.Label(zone), () => MoveRequested?.Invoke(entry, zone,
                Editing.FindSpot(entry.Area.Width, entry.Area.Height, _board.RectsIn(zone, entry)))));
        menu.Items.Add(send);

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Retirer du plan (sans fermer)", () => RemoveRequested?.Invoke(entry)));
        return menu;
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void WithProcess(WindowEntry entry, Action<int> action)
    {
        var handle = _board.HandleOf(entry);
        if (handle != 0) action(_desktop.ProcessIdOf(handle));
    }

    // ----- Glisser-déposer -----

    private sealed class Drag(WindowTile tile, Grip grip)
    {
        public WindowTile Tile => tile;
        public Grip Grip => grip;
        public bool Moved { get; set; }
        public bool Valid { get; set; }
        public Zone Zone { get; set; }
        public RelativeRect Rect { get; set; }
    }

    private void Wire(WindowTile tile, Thumb thumb, Grip grip)
    {
        thumb.DragStarted += (_, _) =>
        {
            Sound.Close();
            _drag = new Drag(tile, grip);
        };
        // La mini-fenêtre ne bouge pas pendant le geste : le décalage reçu se compte depuis le départ.
        thumb.DragDelta += (_, e) => OnDragDelta(e.HorizontalChange, e.VerticalChange);
        thumb.DragCompleted += (_, e) => OnDragCompleted(e.Canceled);
    }

    private void OnDragDelta(double dx, double dy)
    {
        if (_drag is not { } drag) return;
        if (!drag.Moved && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold) return;
        drag.Moved = true;
        drag.Tile.Opacity = 0.35;

        var entry = drag.Tile.Entry;
        var start = entry.Area;
        double width = _cards[entry.Zone].Mini.Width, height = _cards[entry.Zone].Mini.Height;

        if (drag.Grip != Grip.Move)
        {
            drag.Zone = entry.Zone;
            drag.Rect = Editing.Resize(start, drag.Grip, dx / width, dy / height, _board.RectsIn(entry.Zone, entry));
            drag.Valid = _board.Config.IsOpen(entry.Zone);
        }
        else
        {
            var origin = OriginOf(entry.Zone);
            var left = origin.X + start.X * width + dx;
            var top = origin.Y + start.Y * height + dy;
            var target = CardAt(new Point(left + start.Width * width / 2, top + start.Height * height / 2));
            drag.Valid = target is not null;
            if (target is not { } zone)
            {
                ShowGhost(left, top, start.Width * width, start.Height * height, valid: false);
                return;
            }
            var targetOrigin = OriginOf(zone);
            var moved = start with { X = (left - targetOrigin.X) / width, Y = (top - targetOrigin.Y) / height };
            drag.Zone = zone;
            drag.Rect = Editing.Place(moved, _board.RectsIn(zone, entry));
        }

        // Le fantôme montre exactement ce qu'on obtiendra en lâchant.
        var corner = OriginOf(drag.Zone);
        ShowGhost(corner.X + drag.Rect.X * width, corner.Y + drag.Rect.Y * height,
            drag.Rect.Width * width, drag.Rect.Height * height, valid: true);
    }

    private void OnDragCompleted(bool canceled)
    {
        var drag = _drag;
        _drag = null;
        _ghost.Visibility = Visibility.Collapsed;
        if (drag is null) return;
        drag.Tile.Opacity = 1;

        if (drag is { Moved: true, Valid: true } && !canceled)
            MoveRequested?.Invoke(drag.Tile.Entry, drag.Zone, drag.Rect);
        Rebuild();
    }

    private void ShowGhost(double x, double y, double width, double height, bool valid)
    {
        _ghost.SetResourceReference(Border.BackgroundProperty, valid ? "Ghost" : "SurfaceAlt");
        _ghost.SetResourceReference(Border.BorderBrushProperty, valid ? "Primary" : "Muted");
        _ghost.Width = width;
        _ghost.Height = height;
        _ghost.Child = new TextBlock
        {
            Text = valid ? _desktop.AppNameOf(_board.HandleOf(_drag!.Tile.Entry), _drag.Tile.Entry.ProcessName) : "Annuler",
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Canvas.SetLeft(_ghost, x);
        Canvas.SetTop(_ghost, y);
        _ghost.Visibility = Visibility.Visible;
    }

    private Point OriginOf(Zone zone) => _cards[zone].Mini.TransformToAncestor(_surface).Transform(new Point());

    // La marge entre deux cartes compte pour la carte : on peut passer de l'une à l'autre sans trou.
    private Zone? CardAt(Point point)
    {
        foreach (var (zone, card) in _cards)
        {
            var bounds = card.TransformToAncestor(_surface).TransformBounds(new Rect(card.RenderSize));
            bounds.Inflate(7, 7);
            // Un côté désactivé n'accueille rien.
            if (bounds.Contains(point)) return _board.Config.IsOpen(zone) ? zone : null;
        }
        return null;
    }
}
