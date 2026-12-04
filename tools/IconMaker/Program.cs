using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The Image Projector icon: a two-tone fifties slide projector, seen from the side, with a
// straight tray of slides on top and the lamp's beam coming out of the lens.
// Usage: dotnet run --project tools/IconMaker -- <repository root>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        var wpf = Path.Combine(root, "ImageProjector.Wpf");
        Directory.CreateDirectory(Path.Combine(wpf, "Assets"));
        Directory.CreateDirectory(Path.Combine(root, "images"));

        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
        var frames = sizes.Select(s => (Size: s, Bitmap: Render(s))).ToList();
        WriteIco(Path.Combine(wpf, "app.ico"), frames);
        WritePng(Path.Combine(wpf, "Assets", "projector.png"), Render(256));
        WritePng(Path.Combine(root, "images", "icon.png"), Render(512));
        Console.WriteLine($"Wrote app.ico ({string.Join(", ", sizes)}) and the PNGs under {root}");
        return 0;
    }

    private static BitmapSource Render(int size)
    {
        bool detailed = size >= 40;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            dc.PushTransform(new TranslateTransform(0, -14));
            Draw(dc, detailed);
            dc.Pop();
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static Brush Solid(string hex) => new SolidColorBrush(C(hex));
    private static LinearGradientBrush Vertical(params (string Color, double At)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (color, at) in stops)
            brush.GradientStops.Add(new GradientStop(C(color), at));
        return brush;
    }

    private static void Draw(DrawingContext dc, bool detailed)
    {
        // The beam, widening to the right edge, behind everything.
        var beam = new StreamGeometry();
        using (var g = beam.Open())
        {
            g.BeginFigure(new Point(226, 150), true, true);
            g.LineTo(new Point(256, 96), true, false);
            g.LineTo(new Point(256, 224), true, false);
            g.LineTo(new Point(226, 170), true, false);
        }
        var beamBrush = new LinearGradientBrush(C("#FFFFE2A0"), C("#30FFE7A6"), new Point(0, 0.5), new Point(1, 0.5));
        dc.DrawGeometry(beamBrush, null, beam);

        // Feet.
        var dark = Solid("#2B1E14");
        dc.DrawRoundedRectangle(dark, null, new Rect(40, 206, 26, 16), 4, 4);
        dc.DrawRoundedRectangle(dark, null, new Rect(160, 206, 26, 16), 4, 4);

        // The slide tray on top, with slides standing in it.
        if (detailed)
        {
            for (int i = 0; i < 12; i++)
            {
                var x = 50 + i * 10.5;
                var height = i == 5 ? 44 : 30; // one slide raised, about to be changed
                dc.DrawRoundedRectangle(Solid(i % 2 == 0 ? "#F3EBD6" : "#E2D6B8"), new Pen(Solid("#7A6A4E"), 1.2),
                    new Rect(x, 108 - height + 6, 8.5, height), 1.5, 1.5);
            }
        }
        else
        {
            dc.DrawRoundedRectangle(Solid("#F0E6CC"), null, new Rect(50, 76, 124, 34), 4, 4);
        }
        dc.DrawRoundedRectangle(Vertical(("#4A4038", 0), ("#24201C", 1)), null, new Rect(42, 100, 140, 22), 5, 5);

        // The body: cream top, chocolate bottom, with a chrome strip between them.
        var bodyRect = new Rect(22, 116, 190, 96);
        var body = new RectangleGeometry(bodyRect, 20, 20);
        dc.PushClip(body);
        dc.DrawRectangle(Vertical(("#F2E6C9", 0), ("#D8C49A", 1)), null, new Rect(22, 116, 190, 60));
        dc.DrawRectangle(Vertical(("#7A4F2E", 0), ("#4E301A", 1)), null, new Rect(22, 176, 190, 36));
        dc.DrawRectangle(Vertical(("#FFFFFF", 0), ("#9A9A9A", 1)), null, new Rect(22, 172, 190, 6));
        dc.Pop();
        dc.DrawGeometry(null, new Pen(Solid("#3A2717"), detailed ? 3 : 5), body);

        if (detailed)
        {
            // Cooling vents.
            for (int i = 0; i < 5; i++)
                dc.DrawRoundedRectangle(Solid("#6B5636"), null, new Rect(40 + i * 13, 130, 6, 32), 3, 3);
            // The focus knob, in brass.
            var brass = new RadialGradientBrush(C("#FFE9A8"), C("#B07F2A")) { GradientOrigin = new Point(0.35, 0.35) };
            dc.DrawEllipse(brass, new Pen(Solid("#5C3F14"), 2), new Point(150, 146), 14, 14);
            dc.DrawLine(new Pen(Solid("#5C3F14"), 3), new Point(150, 136), new Point(150, 156));
        }

        // The lens barrel and its front glass.
        var barrel = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        barrel.GradientStops.Add(new GradientStop(C("#5A5A5E"), 0));
        barrel.GradientStops.Add(new GradientStop(C("#D8D8DC"), 0.3));
        barrel.GradientStops.Add(new GradientStop(C("#3A3A3E"), 0.75));
        barrel.GradientStops.Add(new GradientStop(C("#1E1E20"), 1));
        dc.DrawRoundedRectangle(barrel, new Pen(Solid("#1A1A1C"), detailed ? 2.5 : 4), new Rect(196, 134, 34, 52), 6, 6);
        if (detailed)
        {
            dc.DrawRectangle(Solid("#1E1E20"), null, new Rect(206, 134, 3, 52));
            dc.DrawRectangle(Solid("#1E1E20"), null, new Rect(216, 134, 3, 52));
        }
        var glass = new RadialGradientBrush(C("#FFFDF2C8"), C("#FF8A6A2A")) { GradientOrigin = new Point(0.4, 0.35) };
        dc.DrawEllipse(glass, new Pen(Solid("#C8C8CC"), detailed ? 3 : 4), new Point(230, 160), 9, 26);
    }

    private static byte[] Png(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void WritePng(string path, BitmapSource bitmap) => File.WriteAllBytes(path, Png(bitmap));

    /// <summary>An .ico with a PNG frame at 256 and classic 32-bit DIB frames below it, which every reader of icons understands.</summary>
    private static void WriteIco(string path, List<(int Size, BitmapSource Bitmap)> frames)
    {
        var images = frames.Select(f => f.Size >= 256 ? Png(f.Bitmap) : Dib(f.Bitmap)).ToList();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)frames.Count);
        int offset = 6 + 16 * frames.Count;
        for (int i = 0; i < frames.Count; i++)
        {
            var size = frames[i].Size;
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images)
            writer.Write(image);
    }

    private static byte[] Dib(BitmapSource bitmap)
    {
        int size = bitmap.PixelWidth;
        // Straight (not premultiplied) alpha, as icons expect.
        var straight = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[size * size * 4];
        straight.CopyPixels(pixels, size * 4, 0);
        int maskStride = ((size + 31) / 32) * 4;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);
        writer.Write(size);
        writer.Write(size * 2); // colour rows plus mask rows
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(0);
        writer.Write(size * size * 4 + maskStride * size);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        for (int y = size - 1; y >= 0; y--)
            writer.Write(pixels, y * size * 4, size * 4);
        writer.Write(new byte[maskStride * size]);
        return stream.ToArray();
    }
}
