using Roshiq.Core.Models;
using Roshiq.Data;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>Итоги линии по парам героев (lane_matchups.txt, STRATZ) в советах на линию.</summary>
public class LaneMatchupTests
{
    private static Hero H(int id, string key, params string[] traits) =>
        new(id, key, key, key, PrimaryAttribute.Strength, new[] { Position.Offlane }, traits);

    [Fact]
    public void LaneLine_ToughLane_WarnsAndCountsStomps()
    {
        var pudge = H(14, "pudge");
        var advice = LaneAdvisor.Advise(new[] { pudge }, Array.Empty<LaneTip>(),
            lane: _ => new LaneMatchup(1000, 380, 150, 470, 90, 230)).Single();
        var ru = advice.LaneLine(Language.Russian);
        Assert.Contains("выигрывают 38%", ru);
        Assert.Contains("проигрывают 47%", ru);
        Assert.Contains("линия тяжёлая", ru);
        Assert.Contains("если он на вашей линии", ru);
        Assert.Contains("всухую", ru);
        Assert.Contains("usually hard", advice.LaneLine(Language.English));
    }

    [Fact]
    public void LaneLine_HiddenWhenFewMatches_AndFavourableLaneSaysPressure()
    {
        var axe = H(2, "axe");
        Assert.Empty(LaneAdvisor.Advise(new[] { axe }, Array.Empty<LaneTip>(), lane: _ => new LaneMatchup(100, 60, 10, 30, 10, 5)));
        var good = LaneAdvisor.Advise(new[] { axe }, Array.Empty<LaneTip>(), lane: _ => new LaneMatchup(600, 300, 120, 180, 60, 20)).Single();
        Assert.Contains("в вашу пользу", good.LaneLine(Language.Russian));
        Assert.DoesNotContain("всухую", good.LaneLine(Language.Russian));
    }

    [Fact]
    public void LaneTips_DoNotContradictLaneStats()
    {
        var rules = new[]
        {
            new LaneTip("early_game", "рано", "early"), new LaneTip("stun", "оглушение", "stun"),
            new LaneTip("late_game", "поздно", "late"), new LaneTip("dot", "урон", "dot")
        };
        var hero = H(7, "earthshaker", "early_game", "stun", "late_game", "dot");
        // выгодная линия: «не ищите драки» и «не подходите к нему» не показываем
        var good = LaneAdvisor.Advise(new[] { hero }, rules, lane: _ => new LaneMatchup(600, 300, 120, 180, 60, 20)).Single();
        Assert.Equal(new[] { "late_game", "dot" }, good.Tips.Select(t => t.Trait));
        // тяжёлая линия: «давите его» не показываем
        var hard = LaneAdvisor.Advise(new[] { hero }, rules, lane: _ => new LaneMatchup(1000, 380, 150, 470, 90, 230)).Single();
        Assert.Equal(new[] { "early_game", "stun" }, hard.Tips.Select(t => t.Trait));
        Assert.DoesNotContain(hard.Tips, t => t.Trait == "late_game");
        // нет статистики — как раньше, по порядку важности
        var none = LaneAdvisor.Advise(new[] { hero }, rules).Single();
        Assert.Equal(new[] { "early_game", "stun" }, none.Tips.Select(t => t.Trait));
    }

    [Fact]
    public void Database_LoadsLaneMatchupsWithoutWarnings()
    {
        var db = GameDatabase.Load();
        Assert.DoesNotContain(db.Warnings, w => w.Contains("lane_matchups", StringComparison.Ordinal));
        Assert.Null(db.LaneVs(1, 99999));
    }
}
