using ImageProjector.Core;

namespace ImageProjector.Tests;

public class ShowSettingsTests
{
    [Fact]
    public void ShowSettings_RoundTrip_WithTheTray()
    {
        using var temp = new TempFolder();
        var a = temp.File("a.jpg");
        var tray = Path.Combine(temp.Path, "show.iptl");
        TrayFile.Save(tray, [new SlideEntry { Path = a }], new ShowSettings
        {
            Transition = "Fade", TransitionMs = 1200, AutoAdvance = true, IntervalSeconds = 5, Loop = true,
            Sound = "Silent", Volume = 0.4, ShowNotes = true, ShowDate = true, ShowRunTime = false,
            RetroMode = false, WhiteBackground = true,
        });

        var show = TrayFile.Read(tray).Show;
        Assert.NotNull(show);
        Assert.Equal("Fade", show.Transition);
        Assert.Equal(1200, show.TransitionMs);
        Assert.True(show.AutoAdvance);
        Assert.Equal(5, show.IntervalSeconds);
        Assert.True(show.Loop);
        Assert.Equal("Silent", show.Sound);
        Assert.Equal(0.4, show.Volume);
        Assert.True(show.ShowNotes);
        Assert.True(show.ShowDate);
        Assert.False(show.ShowRunTime);
        Assert.False(show.RetroMode);
        Assert.True(show.WhiteBackground);
        Assert.Null(show.SoundFile);
    }

    [Fact]
    public void OlderTray_HasNoShowSettings()
    {
        using var temp = new TempFolder();
        var tray = Path.Combine(temp.Path, "old.iptl");
        TrayFile.Save(tray, [new SlideEntry { Path = temp.File("a.jpg") }]);
        Assert.DoesNotContain("\"show\"", File.ReadAllText(tray));
        Assert.Null(TrayFile.Read(tray).Show);
    }

    [Fact]
    public void SoundFile_FollowsTheTray_WhenMovedTogether()
    {
        using var temp = new TempFolder();
        var sound = temp.File("old/sounds/clack.wav");
        var tray = Path.Combine(temp.Path, "old", "show.iptl");
        TrayFile.Save(tray, [], new ShowSettings { Sound = "Custom", SoundFile = sound });

        Directory.Move(Path.Combine(temp.Path, "old"), Path.Combine(temp.Path, "new"));
        var show = TrayFile.Read(Path.Combine(temp.Path, "new", "show.iptl")).Show;

        Assert.Equal(Path.Combine(temp.Path, "new", "sounds", "clack.wav"), show!.SoundFile);
    }
}
