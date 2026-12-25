using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Atelier;

/// <summary>Une application inventée : son nom, son icône et le dessin de sa fenêtre.</summary>
internal sealed class App
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public required string Process { get; init; }
    public required Color Accent { get; init; }
    public required string Letter { get; init; }
    public required Action<Painter, Rect> Content { get; init; }
    public string? Url { get; init; }
    public string Path => $@"C:\Demo\{Process}.exe";

    private ImageSource? _icon;

    public ImageSource Icon
    {
        get
        {
            if (_icon is not null) return _icon;
            var drawing = new DrawingGroup();
            using (var context = drawing.Open()) DrawIcon(new Painter(context), new Rect(0, 0, 32, 32));
            var image = new DrawingImage(drawing);
            image.Freeze();
            return _icon = image;
        }
    }

    public void DrawIcon(Painter p, Rect at)
    {
        p.Box(at, Accent, at.Width * 0.28);
        p.Text(Letter, at.X + at.Width / 2, at.Y + at.Height * 0.08, at.Width * 0.6, Colors.White, bold: true, centered: true);
    }

    private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static readonly App Stage = new()
    {
        Name = "Régie", Title = "Direct du soir - Régie", Process = "regie", Letter = "R", Accent = C(0x2F3142),
        Content = (p, r) =>
        {
            p.Box(r, C(0x1E1F2B));
            var preview = new Rect(r.X + 20, r.Y + 18, r.Width - 40, r.Height * 0.62);
            p.Gradient(preview, C(0x3B2A6B), C(0xC65D8E), 10);
            p.Box(new Rect(preview.X + 16, preview.Y + 14, 118, 30), C(0xE0414F), 6);
            p.Text("EN DIRECT", preview.X + 75, preview.Y + 18, 16, Colors.White, bold: true, centered: true);
            p.Text("Atelier origami", preview.X + preview.Width / 2, preview.Y + preview.Height / 2 - 24, 34, Colors.White, bold: true, centered: true);
            var y = preview.Bottom + 18;
            foreach (var (label, level) in new[] { ("Micro", 0.72), ("Musique", 0.38), ("Jeu", 0.55) })
            {
                p.Text(label, r.X + 24, y - 3, 15, C(0xC8C9D8));
                var track = new Rect(r.X + 120, y + 4, r.Width - 160, 8);
                p.Box(track, C(0x34364A), 4);
                p.Box(track with { Width = track.Width * level }, C(0x6FD39A), 4);
                y += 32;
            }
        },
    };

    public static readonly App Chat = new()
    {
        Name = "Discussion", Title = "# salon-du-direct - Discussion", Process = "discussion", Letter = "D", Accent = C(0x5661D6),
        Content = (p, r) =>
        {
            p.Box(r, C(0xF4F5FB));
            var y = r.Y + 18;
            foreach (var (who, text, colour) in new[]
                     {
                         ("Camille", "Le direct est à 20 h ?", 0xD96C8Fu), ("Sacha", "Oui, je prépare la régie", 0x4FA58Au),
                         ("Camille", "Super, j'arrive", 0xD96C8Fu), ("Noa", "Pensez à la musique !", 0xC98A35u),
                     })
            {
                p.Circle(r.X + 34, y + 20, 18, C(colour));
                p.Text(who, r.X + 64, y, 16, C(0x2B2D42), bold: true);
                p.Text(text, r.X + 64, y + 24, 16, C(0x4A4D68), width: r.Width - 80);
                y += 70;
            }
            p.Box(new Rect(r.X + 16, r.Bottom - 52, r.Width - 32, 36), Colors.White, 10);
            p.Text("Écrire un message…", r.X + 32, r.Bottom - 45, 15, C(0x9A9DB5));
        },
    };

    public static readonly App Music = new()
    {
        Name = "Musique", Title = "Jardin de nuit - Musique", Process = "musique", Letter = "M", Accent = C(0x1F9D6B),
        Content = (p, r) =>
        {
            p.Box(r, C(0x14241F));
            var side = Math.Min(r.Height - 110, r.Width * 0.42);
            var cover = new Rect(r.X + 28, r.Y + 26, side, side);
            p.Gradient(cover, C(0x57C79B), C(0x2B4C8C), 14);
            p.Circle(cover.X + side / 2, cover.Y + side / 2, side * 0.2, C(0xF4E7C5));
            var x = cover.Right + 28;
            var y = r.Y + 34;
            foreach (var (track, i) in new[] { "Jardin de nuit", "Pluie sur le toit", "Petit matin", "Les lanternes", "Au fil de l'eau", "Retour" }.Select((t, i) => (t, i)))
            {
                p.Text(track, x, y, 18, i == 0 ? C(0x7BE3B4) : C(0xD5E4DD), bold: i == 0, width: r.Right - x - 16);
                y += 38;
            }
            var bar = new Rect(r.X + 28, r.Bottom - 44, r.Width - 56, 6);
            p.Box(bar, C(0x2C4038), 3);
            p.Box(bar with { Width = bar.Width * 0.4 }, C(0x7BE3B4), 3);
            p.Circle(bar.X + bar.Width * 0.4, bar.Y + 3, 9, Colors.White);
        },
    };

    public static readonly App Notes = new()
    {
        Name = "Carnet", Title = "Pense-bête du direct - Carnet", Process = "carnet", Letter = "C", Accent = C(0xE0A126),
        Content = (p, r) =>
        {
            p.Box(r, C(0xFFF9E8));
            for (var line = r.Y + 92; line < r.Bottom - 12; line += 44) p.Box(new Rect(r.X + 20, line, r.Width - 40, 1.5), C(0xEADFBA));
            p.Text("Pense-bête", r.X + 28, r.Y + 20, 28, C(0x5A4310), bold: true);
            var y = r.Y + 66;
            foreach (var (done, text) in new[] { (true, "Tester le micro"), (true, "Choisir la musique"), (false, "Annoncer le direct"), (false, "Préparer le papier") })
            {
                p.Box(new Rect(r.X + 30, y + 4, 18, 18), done ? C(0xE0A126) : C(0xF1E6C2), 5);
                p.Text(text, r.X + 62, y, 19, C(0x5A4310), width: r.Width - 90);
                y += 44;
            }
        },
    };

    public static readonly App Browser = new()
    {
        Name = "Navigateur", Title = "Tarte aux pommes - Navigateur", Process = "navigateur", Letter = "N", Accent = C(0x2C86C9),
        Url = "https://exemple.fr/recettes",
        Content = (p, r) =>
        {
            p.Box(r, Colors.White);
            p.Box(new Rect(r.X, r.Y, r.Width, 46), C(0xEDF1F7));
            p.Box(new Rect(r.X + 60, r.Y + 9, r.Width - 90, 28), Colors.White, 14);
            p.Circle(r.X + 30, r.Y + 23, 9, C(0xB7C0D0));
            p.Text("exemple.fr/recettes", r.X + 76, r.Y + 13, 14, C(0x5B6478));
            p.Text("Tarte aux pommes", r.X + 32, r.Y + 68, 30, C(0x222838), bold: true, width: r.Width - 60);
            var image = new Rect(r.X + 32, r.Y + 120, r.Width - 64, Math.Max(40, r.Height * 0.38));
            p.Gradient(image, C(0xF2B66D), C(0xC9584B), 12);
            var y = image.Bottom + 22;
            foreach (var share in new[] { 0.94, 0.86, 0.9, 0.62 })
            {
                if (y > r.Bottom - 20) break;
                p.Box(new Rect(r.X + 32, y, (r.Width - 64) * share, 10), C(0xD9DEE8), 5);
                y += 24;
            }
        },
    };

    public static readonly App Gallery = new()
    {
        Name = "Galerie", Title = "Visuels du direct - Galerie", Process = "galerie", Letter = "G", Accent = C(0xB4579E),
        Content = (p, r) =>
        {
            p.Box(r, C(0x241A30));
            (uint, uint)[] colours =
                [(0xF6A5C0, 0x8E5BC9), (0x9AD6E8, 0x3B5FA8), (0xF7D08A, 0xD0607A), (0xA8E0B4, 0x2E7D74), (0xC9B2F5, 0x5C3C99), (0xF49B8B, 0x7B2F6B)];
            double cell = (r.Width - 64) / 3, height = (r.Height - 48) / 2;
            for (var i = 0; i < colours.Length; i++)
            {
                var box = new Rect(r.X + 16 + (cell + 16) * (i % 3), r.Y + 16 + (height + 16) * (i / 3), cell, height);
                p.Gradient(box, C(colours[i].Item1), C(colours[i].Item2), 12);
                p.Circle(box.X + box.Width * 0.7, box.Y + box.Height * 0.3, Math.Min(box.Width, box.Height) * 0.13, C(0xFFF3D6));
            }
        },
    };

    public static readonly IReadOnlyList<App> All = [Stage, Chat, Music, Notes, Browser, Gallery];

    public static App ByProcess(string process) => All.First(a => a.Process == process);
}

/// <summary>Quelques raccourcis de dessin.</summary>
internal sealed class Painter(DrawingContext context)
{
    public DrawingContext Context => context;

    public void Box(Rect r, Color colour, double radius = 0) =>
        context.DrawRoundedRectangle(new SolidColorBrush(colour), null, r, radius, radius);

    public void Gradient(Rect r, Color from, Color to, double radius = 0) =>
        context.DrawRoundedRectangle(new LinearGradientBrush(from, to, 35), null, r, radius, radius);

    public void Outline(Rect r, Color colour, double thickness, double radius) =>
        context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(colour), thickness), r, radius, radius);

    public void Circle(double x, double y, double radius, Color colour) =>
        context.DrawEllipse(new SolidColorBrush(colour), null, new Point(x, y), radius, radius);

    public double Text(string text, double x, double y, double size, Color colour, bool bold = false, bool centered = false, double width = 0)
    {
        var formatted = Format(text, size, colour, bold);
        if (width > 0)
        {
            formatted.MaxTextWidth = width;
            formatted.MaxLineCount = 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
        }
        context.DrawText(formatted, new Point(centered ? x - formatted.Width / 2 : x, y));
        return formatted.Width;
    }

    public static FormattedText Format(string text, double size, Color colour, bool bold) => new(
        text, CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal,
            bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
        size, new SolidColorBrush(colour), 1.0);
}
