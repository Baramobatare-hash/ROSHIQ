using Roshiq.Core.Diagnostics;
using Roshiq.Core.Settings;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.45: настройки клипов — неверные значения из файла приводятся к допустимым.</summary>
public class ClipSettingsTests
{
    [Fact]
    public void Defaults_AreOffWithHotkey()
    {
        var s = new AppSettings().Normalize();
        Assert.False(s.Clips.Enabled);
        Assert.Equal(30, s.Clips.LengthSec);
        Assert.Equal(60, s.Clips.Fps);
        Assert.Equal("Ctrl+F10", s.Overlay.ClipHotkey);
        Assert.False(HotkeyRules.ClashesWithDota(s.Overlay.ClipHotkey));
    }

    [Fact]
    public void Normalize_FixesBadValues()
    {
        var c = new ClipSettings { LengthSec = 37, Fps = 144, Quality = 9, Folder = "  ", Encoder = "libx264" };
        c.Normalize();
        Assert.Equal(30, c.LengthSec);
        Assert.Equal(60, c.Fps);
        Assert.Equal(2, c.Quality);
        Assert.Null(c.Folder);
        Assert.Null(c.Encoder);
    }

    [Fact]
    public void Normalize_KeepsGoodValues()
    {
        var c = new ClipSettings { LengthSec = 90, Fps = 30, Quality = 0, Folder = @"D:\Clips", Encoder = "h264_nvenc" };
        c.Normalize();
        Assert.Equal(90, c.LengthSec);
        Assert.Equal(30, c.Fps);
        Assert.Equal(0, c.Quality);
        Assert.Equal(@"D:\Clips", c.Folder);
        Assert.Equal("h264_nvenc", c.Encoder);
    }

    [Fact]
    public void ClipHotkey_DoesNotDuplicateDefaults()
    {
        var o = new OverlaySettings();
        var all = new Dictionary<string, string>
        {
            ["toggle"] = o.ToggleHotkey, ["details"] = o.DetailsHotkey, ["edit"] = o.EditHotkey,
            ["skip"] = o.SkipItemHotkey, ["undo"] = o.UndoSkipHotkey, ["roshan"] = o.RoshanHotkey,
            ["glyph"] = o.GlyphHotkey, ["clip"] = o.ClipHotkey,
        };
        Assert.Empty(HotkeyRules.Duplicates(all));
    }
}
