namespace ImageProjector.Core;

/// <summary>Which files can go in the tray, and turning dropped files and folders into a list of images.</summary>
public static class ImageFiles
{
    /// <summary>Formats WPF decodes out of the box (WIC), plus the ones Windows adds through codecs (HEIC, WebP, AVIF).</summary>
    public static readonly IReadOnlySet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".dib", ".tif", ".tiff",
        ".ico", ".wdp", ".jxr", ".heic", ".heif", ".webp", ".avif", ".dng",
    };

    public static bool IsImage(string path) => Extensions.Contains(Path.GetExtension(path));

    public static bool IsTray(string path) =>
        string.Equals(Path.GetExtension(path), TrayFile.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The images among the given paths, in the order given. A folder adds its images, sorted by
    /// name like Explorer does, then those of its subfolders when <paramref name="recursive"/> is set.
    /// Anything that isn't an image is skipped.
    /// </summary>
    public static List<string> Expand(IEnumerable<string> paths, bool recursive = true)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
                AddFolder(path, recursive, result);
            else if (File.Exists(path) && IsImage(path))
                result.Add(Path.GetFullPath(path));
        }
        return result;
    }

    private static void AddFolder(string folder, bool recursive, List<string> result)
    {
        try
        {
            result.AddRange(Directory.EnumerateFiles(folder)
                .Where(IsImage)
                .Order(NaturalComparer.Instance));
            if (!recursive)
                return;
            foreach (var sub in Directory.EnumerateDirectories(folder).Order(NaturalComparer.Instance))
            {
                var attributes = File.GetAttributes(sub);
                if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    AddFolder(sub, recursive, result);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // A folder we can't read adds nothing.
        }
    }
}

/// <summary>Sorts "IMG_2" before "IMG_10", as Explorer does.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var a = x[si..i].TrimStart('0');
                var b = y[sj..j].TrimStart('0');
                if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
                var c = string.CompareOrdinal(a, b);
                if (c != 0) return c;
            }
            else
            {
                var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
