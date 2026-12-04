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
