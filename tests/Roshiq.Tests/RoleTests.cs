using Roshiq.Core.Models;
using Roshiq.Data;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

public class RoleTests
{
    [Fact]
    public void UserConfirmedPosition_Wins()
    {
        var r = RoleDetector.Detect(Position.Mid, true, TestData.Hero("crystal_maiden"), null);
        Assert.Equal(Position.Mid, r.Position);
        Assert.Equal(Confidence.High, r.Confidence);
    }

    [Fact]
    public void WardsInInventory_SuggestSupport()
    {
        var r = RoleDetector.Detect(Position.Carry, false, TestData.Hero("lion"), new[] { "item_ward_observer", "item_tango" });
        Assert.True(r.Position is Position.HardSupport or Position.SoftSupport);
    }

    [Fact]
    public void UnusualPosition_FallsBackToPrimary()
    {
        var r = RoleDetector.Detect(Position.HardSupport, false, TestData.Hero("antimage"), Array.Empty<string>());
        Assert.Equal(Position.Carry, r.Position);
        Assert.Equal(Confidence.Low, r.Confidence);
    }

    [Fact]
    public void NoHero_UsesSelection()
    {
        var r = RoleDetector.Detect(Position.Offlane, false, null, null);
        Assert.Equal(Position.Offlane, r.Position);
    }

    [Fact]
    public void RoleTips_ExistForAllFivePositions()
    {
        var advisor = new RoleAdvisor(TestData.Db);
        foreach (var p in Enum.GetValues<Position>()) Assert.NotEmpty(advisor.TipsFor(p));
        Assert.Contains(advisor.HeroTips(TestData.Hero("antimage"), Position.HardSupport), t => t.Kind == ReasonKind.Risk);
    }

    [Fact]
    public void RoleTips_HaveStage_AndOverlayTipDependsOnStageAndRotates()
    {
        var advisor = new RoleAdvisor(TestData.Db);
        Assert.All(TestData.Db.RoleTips, t => Assert.Contains(t.Stage, RoleTip.Stages));
        Assert.Equal("lane", RoleAdvisor.StageForClock(null));
        Assert.Equal("lane", RoleAdvisor.StageForClock(599));
        Assert.Equal("mid", RoleAdvisor.StageForClock(600));
        Assert.Equal("late", RoleAdvisor.StageForClock(1800));
        foreach (var p in Enum.GetValues<Position>())
            foreach (var clock in new[] { -60, 300, 1200, 2400 })
            {
                var tip = advisor.TipFor(p, clock);
                Assert.NotNull(tip);
                Assert.True(tip!.Stage == "any" || tip.Stage == RoleAdvisor.StageForClock(clock), $"{p} {clock}: {tip.Stage}");
            }
        // керри на 40-й минуте не видит «до 10-й минуты главное — добивать крипов»
        Assert.DoesNotContain(advisor.TipsFor(Position.Carry, 2400), t => t.Ru.StartsWith("До 10-й минуты"));
        Assert.Contains(advisor.TipsFor(Position.Carry, 120), t => t.Ru.StartsWith("До 10-й минуты"));
        // смена раз в 3 минуты внутри одной стадии
        var mid = advisor.TipsFor(Position.Carry, 900);
        Assert.True(mid.Count >= 2);
        Assert.NotEqual(advisor.TipFor(Position.Carry, 900)!.Ru, advisor.TipFor(Position.Carry, 900 + RoleAdvisor.RotateSec)!.Ru);
        Assert.Equal(advisor.TipFor(Position.Carry, 900)!.Ru, advisor.TipFor(Position.Carry, 901)!.Ru);
    }

    [Fact]
    public void RoleTips_OldFormatWithoutStage_StillLoads()
    {
        var dir = Path.Combine(Path.GetTempPath(), "roshiq_roletips_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "role_tips.txt"),
                "# позиция|категория|RU|EN\n1|farm|Старый совет|Old tip\n2|items|any|Новый совет|New tip\n");
            File.WriteAllText(Path.Combine(dir, "traits.txt"), "# key|ru|en\nright_click|зависит от атак|relies on attacks\n");
            var db = GameDatabase.Load(dir);
            var old = Assert.Single(db.RoleTips, t => t.Position == Position.Carry);
            Assert.Equal("any", old.Stage);
            Assert.Equal("Старый совет", old.Ru);
            var fresh = Assert.Single(db.RoleTips, t => t.Position == Position.Mid);
            Assert.Equal("Новый совет", fresh.Ru);
            Assert.Equal("New tip", fresh.En);
            // traits.txt без колонок «для врагов» и «про героя» — прежние подписи
            Assert.Equal("зависит от атак", db.TraitEnemyText("right_click", Language.Russian));
            Assert.Null(db.TraitHeroText("right_click", Language.Russian));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Traits_EnemyAndHeroCaptions()
    {
        Assert.Equal("герои, бьющие с руки", TestData.Db.TraitEnemyText("right_click", Language.Russian));
        Assert.Equal("right-click heroes", TestData.Db.TraitEnemyText("right_click", Language.English));
        Assert.Equal("который бьёт с руки", TestData.Db.TraitHeroText("right_click", Language.Russian));
        Assert.Equal("урон по площади", TestData.Db.TraitEnemyText("aoe", Language.Russian));   // нет колонки — краткая подпись
    }

    [Fact]
    public void HeroTips_EarlyGameCarry_DoesNotContradictFarmTip()
    {
        var advisor = new RoleAdvisor(TestData.Db);
        var early = new Hero(9001, "test_early", "Test", "Тест", PrimaryAttribute.Agility, new[] { Position.Carry, Position.Offlane }, new[] { "early_game" });
        var carry = advisor.HeroTips(early, Position.Carry);
        Assert.DoesNotContain(carry, t => t.Ru.StartsWith("Сильная ранняя игра"));
        Assert.Contains(carry, t => t.Ru.Contains("не бросая фарм"));
        Assert.Contains(advisor.HeroTips(early, Position.Offlane), t => t.Ru.StartsWith("Сильная ранняя игра"));
    }
}
