using Roshiq.Core.Layout;
using Roshiq.GSI;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.36: оверлей учитывает настройки интерфейса Dota — сторону и размер миникарты.</summary>
public class HudLayoutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "roshiq-hud-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Parse_ReadsFlipAndLargeMinimap()
    {
        var text = "\"config\"\n{\n\t\"convars\"\n\t{\n\t\t\"dota_hud_flip\"\t\t\"1\"\n\t\t\"dota_hud_extra_large_minimap\"\t\"1\"\n\t}\n}";
        Assert.Equal(new HudLayout(true, true), DotaHudSettings.Parse(text));
    }

    [Fact]
    public void Parse_MissingValuesAreDefault_UnrelatedFileIsNull()
    {
        Assert.Equal(HudLayout.Default, DotaHudSettings.Parse("\"convars\" { \"dota_minimap_hero_size\" \"1100\" }"));
        Assert.Equal(new HudLayout(false, false), DotaHudSettings.Parse("dota_hud_flip \"0\""));
        Assert.Null(DotaHudSettings.Parse(""));
        Assert.Null(DotaHudSettings.Parse("\"something\" \"else\""));
    }

    [Fact]
    public void Read_TakesFreshestSettingsFileOfAccount()
    {
        var cfg = Path.Combine(_dir, "userdata", "123", "570", "remote", "cfg");
        Directory.CreateDirectory(cfg);
        File.WriteAllText(Path.Combine(cfg, "user_convars.vcfg"), "\"dota_hud_flip\" \"1\"");
        Assert.Equal(new HudLayout(true, false), DotaHudSettings.Read(123, _dir));
        // аккаунт неизвестен — самый свежий файл среди всех аккаунтов
        Assert.Equal(new HudLayout(true, false), DotaHudSettings.Read(null, _dir));
        // нет Steam — нет и настроек
        Assert.Null(DotaHudSettings.Read(123, Path.Combine(_dir, "nope")));
    }

    [Fact]
    public void Zones_MirrorWhenFlipped_GrowWhenLarge()
    {
        var left = SafeZone.MinimapFor(HudLayout.Default);
        var right = SafeZone.MinimapFor(new HudLayout(Flipped: true));
        Assert.Equal(0.0, left.X, 3);
        Assert.Equal(1.0, right.Right, 3);
        var large = SafeZone.MinimapFor(new HudLayout(LargeMinimap: true));
        Assert.True(large.W > left.W && large.H > left.H);
    }

    [Theory]
    [InlineData(0.85, 0.70, 0.14, 0.25)]   // прямо на миникарте справа
    [InlineData(0.80, 0.60, 0.19, 0.30)]
    [InlineData(0.30, 0.82, 0.20, 0.15)]   // на панели героя
    public void Clamp_KeepsPanelOffFlippedLargeMinimap(double x, double y, double w, double h)
    {
        var hud = new HudLayout(Flipped: true, LargeMinimap: true);
        var r = SafeZone.Clamp(new RelRect(x, y, w, h), hud);
        foreach (var zone in SafeZone.ForbiddenFor(hud)) Assert.False(r.Intersects(zone), $"{r} пересекает {zone}");
    }

    [Fact]
    public void Clamp_DefaultPanelStaysPutForEveryHud()
    {
        var panel = new RelRect(0.78, 0.22, 0.19, 0.30);
        foreach (var hud in new[] { HudLayout.Default, new HudLayout(true, false), new HudLayout(false, true), new HudLayout(true, true) })
            Assert.Equal(panel, SafeZone.Clamp(panel, hud));
    }
}
