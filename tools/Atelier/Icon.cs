using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Boussole.UI;

namespace Atelier;

/// <summary>Écrit le dessin de l'icône dans un fichier .ico, à toutes les tailles que Windows demande.</summary>
internal static class Icon
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    public static BitmapSource Render(int size)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            context.DrawDrawing(AppIcon.Draw(detailed: size > 32));
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    public static void Write(string file)
    {
        var images = Sizes.Select(size => size >= 256 ? Png(Render(size)) : Bitmap(Render(size))).ToList();
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write((short)0);
        writer.Write((short)1); // 1 : une icône
        writer.Write((short)Sizes.Length);
        var offset = 6 + 16 * Sizes.Length;
        for (var i = 0; i < Sizes.Length; i++)
        {
            writer.Write((byte)(Sizes[i] % 256)); // 0 veut dire 256
            writer.Write((byte)(Sizes[i] % 256));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) writer.Write(image);
    }

    private static byte[] Png(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // Le format ancien, que tout Windows sait lire : des pixels de bas en haut, suivis d'un masque vide.
    private static byte[] Bitmap(BitmapSource image)
    {
        var size = image.PixelWidth;
        var pixels = new byte[size * size * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);
        writer.Write(size);
        writer.Write(size * 2); // image et masque
        writer.Write((short)1);
        writer.Write((short)32);
        for (var i = 0; i < 6; i++) writer.Write(0);
        for (var row = size - 1; row >= 0; row--) writer.Write(pixels, row * size * 4, size * 4);
        writer.Write(new byte[(size + 31) / 32 * 4 * size]);
        writer.Flush();
        return stream.ToArray();
    }
}
