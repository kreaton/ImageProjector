using ImageProjector.Core;

namespace ImageProjector.Tests;

public sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ImageProjectorTests_" + Guid.NewGuid().ToString("N"));
    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string relative, string content = "x")
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
    }
}

public class TrayFileTests
{
    [Fact]
    public void SaveAndLoad_KeepsOrderAndNotes()
    {
        using var temp = new TempFolder();
        var a = temp.File("pics/a.jpg");
        var b = temp.File("pics/b.png");
        var tray = System.IO.Path.Combine(temp.Path, "show.iptl");

        TrayFile.Save(tray, [new SlideEntry { Path = b, Note = "Second first" }, new SlideEntry { Path = a, Note = "  " }]);
        var loaded = TrayFile.Load(tray);

        Assert.Equal([b, a], loaded.Select(s => s.Path));
        Assert.Equal("Second first", loaded[0].Note);
        Assert.Null(loaded[1].Note);
    }

    [Fact]
    public void Load_FallsBackToRelativePath_WhenTrayAndPicturesMoved()
    {
        using var temp = new TempFolder();
        var a = temp.File("old/pics/a.jpg");
        var tray = System.IO.Path.Combine(temp.Path, "old", "show.iptl");
        TrayFile.Save(tray, [new SlideEntry { Path = a }]);

        Directory.Move(System.IO.Path.Combine(temp.Path, "old"), System.IO.Path.Combine(temp.Path, "new"));
        var loaded = TrayFile.Load(System.IO.Path.Combine(temp.Path, "new", "show.iptl"));

        Assert.Equal(System.IO.Path.Combine(temp.Path, "new", "pics", "a.jpg"), loaded[0].Path);
    }

    [Fact]
    public void Load_KeepsMissingPath_SoTheTrayShowsWhatWasLost()
    {
        using var temp = new TempFolder();
        var tray = System.IO.Path.Combine(temp.Path, "show.iptl");
        TrayFile.Save(tray, [new SlideEntry { Path = @"Q:\gone\photo.jpg" }]);

        Assert.Equal(@"Q:\gone\photo.jpg", TrayFile.Load(tray)[0].Path);
    }

    [Fact]
    public void Load_RejectsOtherJson()
    {
        using var temp = new TempFolder();
        var path = temp.File("other.iptl", """{"hello":"world"}""");
        Assert.Throws<InvalidDataException>(() => TrayFile.Load(path));
        var bad = temp.File("bad.iptl", "not json");
        Assert.Throws<InvalidDataException>(() => TrayFile.Load(bad));
    }
}

public class ImageFilesTests
{
    [Fact]
    public void Expand_FolderSortsNaturallyAndSkipsOtherFiles()
    {
        using var temp = new TempFolder();
        temp.File("IMG_10.jpg");
        temp.File("IMG_2.JPG");
        temp.File("notes.txt");
        temp.File("sub/IMG_1.png");

        var names = ImageFiles.Expand([temp.Path]).Select(System.IO.Path.GetFileName);

        Assert.Equal(["IMG_2.JPG", "IMG_10.jpg", "IMG_1.png"], names);
    }

    [Fact]
    public void Expand_NotRecursive_SkipsSubfolders()
    {
        using var temp = new TempFolder();
        temp.File("a.jpg");
        temp.File("sub/b.jpg");
        Assert.Single(ImageFiles.Expand([temp.Path], recursive: false));
    }
}

public class TrayOrderTests
{
    [Theory]
    [InlineData(new[] { 0 }, 3, "BCAD", 2)]
    [InlineData(new[] { 3 }, 0, "DABC", 0)]
    [InlineData(new[] { 0, 2 }, 4, "BDAC", 2)]
    [InlineData(new[] { 1, 3 }, 0, "BDAC", 0)]
    [InlineData(new[] { 1 }, 2, "ABCD", 1)]
    public void MoveTo_MovesBlockBeforeTarget(int[] indexes, int insertAt, string expected, int firstIndex)
    {
        var list = "ABCD".ToList();
        var first = TrayOrder.MoveTo(list, indexes, insertAt);
        Assert.Equal(expected, new string(list.ToArray()));
        Assert.Equal(firstIndex, first);
    }

    [Fact]
    public void NextAndPrevious_StopOrLoopAtTheEnds()
    {
        Assert.Equal(1, TrayOrder.Next(0, 3, loop: false));
        Assert.Equal(-1, TrayOrder.Next(2, 3, loop: false));
        Assert.Equal(0, TrayOrder.Next(2, 3, loop: true));
        Assert.Equal(-1, TrayOrder.Previous(0, 3, loop: false));
        Assert.Equal(2, TrayOrder.Previous(0, 3, loop: true));
        Assert.Equal(-1, TrayOrder.Next(0, 0, loop: true));
    }

    [Fact]
    public void NaturalComparer_OrdersNumbersByValue()
    {
        var sorted = new[] { "a10", "a2", "a1", "b" }.Order(NaturalComparer.Instance);
        Assert.Equal(["a1", "a2", "a10", "b"], sorted);
    }
}

public class MapLocationTests
{
    [Fact]
    public void Create_RejectsNoFixAndImpossiblePositions()
    {
        Assert.Null(MapLocation.Create(0, 0));
        Assert.Null(MapLocation.Create(91, 10));
        Assert.Null(MapLocation.Create(10, 181));
        Assert.NotNull(MapLocation.Create(55.6761, 12.5683));
    }

    [Fact]
    public void ToString_ShowsHemispheres()
    {
        Assert.Equal("33.86882° S, 151.20929° E", MapLocation.Create(-33.86882, 151.20929)!.ToString());
        Assert.Equal("40.7128° N, 74.006° W", MapLocation.Create(40.7128, -74.006)!.ToString());
    }

    [Fact]
    public void Read_FindsExifGps()
    {
        using var temp = new TempFolder();
        var path = System.IO.Path.Combine(temp.Path, "paris.jpg");
        File.WriteAllBytes(path, [0xFF, 0xD8, .. ExifWithGps(), 0xFF, 0xD9]);

        var location = MapLocation.Read(path);

        Assert.NotNull(location);
        Assert.Equal(48.8584, location.Latitude, 4);
        Assert.Equal(-2.2945, location.Longitude, 4);
    }

    /// <summary>An APP1 segment with a little-endian TIFF block whose IFD0 points at a GPS IFD: 48.8584 N, 2.2945 W.</summary>
    internal static byte[] ExifWithGps()
    {
        const uint gpsIfd = 26;          // 8 + 2 + 12 + 4
        const uint values = gpsIfd + 2 + 4 * 12 + 4;
        using var body = new MemoryStream();
        using var writer = new BinaryWriter(body);

        void Entry(ushort tag, ushort type, uint count, uint valueOrOffset)
        {
            writer.Write(tag);
            writer.Write(type);
            writer.Write(count);
            writer.Write(valueOrOffset);
        }

        void Degrees(double degrees)
        {
            writer.Write((uint)Math.Round(degrees * 10000));
            writer.Write(10000u);
            writer.Write(0u);
            writer.Write(1u);
            writer.Write(0u);
            writer.Write(1u);
        }

        writer.Write("Exif\0\0"u8);
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(8u);
        writer.Write((ushort)1);
        Entry(0x8825, 4, 1, gpsIfd);     // GPS IFD pointer
        writer.Write(0u);
        writer.Write((ushort)4);
        Entry(1, 2, 2, 'N');             // GPSLatitudeRef, stored in the entry
        Entry(2, 5, 3, values);          // GPSLatitude
        Entry(3, 2, 2, 'W');             // GPSLongitudeRef, stored in the entry
        Entry(4, 5, 3, values + 24);     // GPSLongitude
        writer.Write(0u);
        Degrees(48.8584);
        Degrees(2.2945);
        var data = body.ToArray();
        var length = data.Length + 2;
        return [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. data];
    }

    [Fact]
    public void Read_ReturnsNullForAFileWithoutExif()
    {
        using var temp = new TempFolder();
        Assert.Null(MapLocation.Read(temp.File("plain.jpg", "not really a jpeg")));
    }
}
