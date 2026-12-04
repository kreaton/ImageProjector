using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImageProjector.Wpf;

/// <summary>Decodes images off the UI thread, scaled down to what's needed and turned upright from the EXIF orientation.</summary>
internal static class ImageLoader
{
    /// <summary>Loads the image to fit in maxWidth × maxHeight pixels (never scaled up), or null if it can't be read.</summary>
    public static Task<BitmapSource?> LoadAsync(string path, int maxWidth, int maxHeight) =>
        Task.Run(() => Load(path, maxWidth, maxHeight));

    public static BitmapSource? Load(string path, int maxWidth, int maxHeight)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            var orientation = ReadOrientation(frame);
            bool sideways = orientation is >= 5 and <= 8;

            // The box in the file's own orientation.
            int boxW = sideways ? maxHeight : maxWidth;
            int boxH = sideways ? maxWidth : maxHeight;
            double scale = Math.Min(1.0, Math.Min((double)boxW / frame.PixelWidth, (double)boxH / frame.PixelHeight));

            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (scale < 1.0)
                bitmap.DecodePixelWidth = Math.Max(1, (int)Math.Round(frame.PixelWidth * scale));
            bitmap.EndInit();
            bitmap.Freeze();

            var upright = Orient(bitmap, orientation);
            upright.Freeze();
            return upright;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or ArgumentException or InvalidOperationException or FileFormatException
                                       or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata && metadata.ContainsQuery("System.Photo.Orientation"))
                return Convert.ToInt32(metadata.GetQuery("System.Photo.Orientation"));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException
                                       or FormatException or InvalidCastException or System.Runtime.InteropServices.COMException)
        {
        }
        return 1;
    }

    private static BitmapSource Orient(BitmapSource source, int orientation)
    {
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new RotateTransform(90), new ScaleTransform(-1, 1) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new RotateTransform(270), new ScaleTransform(-1, 1) } },
            8 => new RotateTransform(270),
            _ => null,
        };
        return transform is null ? source : new TransformedBitmap(source, transform);
    }
}
