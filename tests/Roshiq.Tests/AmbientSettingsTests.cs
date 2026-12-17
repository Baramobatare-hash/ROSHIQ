using Roshiq.Core.Settings;
using Xunit;

namespace Roshiq.Tests;

public class AmbientSettingsTests
{
    [Fact]
    public void NewSettings_UseSiteBackdrop()
    {
        var s = new AppSettings().Normalize();
        Assert.Equal("site", s.AmbientFx);
        Assert.True(s.AmbientSiteApplied);
    }

    [Fact]
    public void OldDefault_SwitchesToSiteOnce()
    {
        var s = new AppSettings { AmbientFx = "both", AmbientSiteApplied = false }.Normalize();
        Assert.Equal("site", s.AmbientFx);
        // после этого пользователь сам выбрал «Сетка и искры» — больше не трогаем
        s.AmbientFx = "both";
        s.Normalize();
        Assert.Equal("both", s.AmbientFx);
    }

    [Theory]
    [InlineData("particles")]
    [InlineData("grid")]
    [InlineData("off")]
    public void ExplicitChoice_IsKept(string fx)
    {
        var s = new AppSettings { AmbientFx = fx, AmbientSiteApplied = false }.Normalize();
        Assert.Equal(fx, s.AmbientFx);
    }

    [Fact]
    public void UnknownValue_FallsBackToSite()
    {
        var s = new AppSettings { AmbientFx = "???", AmbientSiteApplied = true }.Normalize();
        Assert.Equal("site", s.AmbientFx);
    }
}
