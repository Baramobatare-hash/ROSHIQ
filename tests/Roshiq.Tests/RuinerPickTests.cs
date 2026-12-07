using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.37: «руинер матча» — заметно провалившийся из пятерых (включая игрока); лучший по вкладу им не бывает.</summary>
public class RuinerPickTests
{
    private static ScoreRow P(int hero, bool radiant, int k, int d, int a, int nw, int lh, int gpm, int xpm, int dmg,
        bool you = false, string? name = null, int tower = 0, int heal = 0, int? lane = null, bool roam = false, double? stuns = null, int? wards = null) =>
        new(hero, radiant, you, name ?? "p" + hero, 20, k, d, a, nw, lh, 0, gpm, xpm, dmg, tower, heal, new List<string>(), null,
            lane, roam, stuns, wards);

    private static List<ScoreRow> Match(ScoreRow? me = null, ScoreRow? mid = null, ScoreRow? off = null) => new()
    {
        me ?? P(1, true, 10, 3, 8, 22000, 300, 650, 700, 30000, you: true, name: "Me", lane: 1),
        mid ?? P(2, true, 8, 4, 10, 18000, 240, 560, 620, 26000, name: "Mid", lane: 2),
        off ?? P(3, true, 6, 5, 12, 15000, 180, 480, 560, 20000, name: "Off", lane: 3),
        P(4, true, 2, 6, 18, 7000, 30, 260, 400, 9000, name: "Sup4", heal: 1500, lane: 3, stuns: 25, wards: 8),
        P(5, true, 1, 7, 20, 6000, 20, 240, 380, 7000, name: "Sup5", heal: 4000, lane: 1, stuns: 15, wards: 14),
        P(6, false, 7, 6, 6, 20000, 280, 600, 650, 25000, lane: 1),
        P(7, false, 6, 7, 7, 17000, 230, 540, 600, 22000, lane: 2),
        P(8, false, 4, 8, 9, 14000, 170, 460, 540, 18000, lane: 3),
        P(9, false, 2, 8, 12, 6500, 25, 250, 390, 8000, lane: 1, stuns: 20, wards: 10),
        P(10, false, 1, 9, 13, 5500, 15, 230, 370, 6000, lane: 3, stuns: 18, wards: 9),
    };

    [Fact]
    public void FeedingCore_IsTheRuiner_WithReasons()
    {
        var r = RuinerPick.Pick(Match(mid: P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder", lane: 2)), 40 * 60);
        Assert.NotNull(r);
        Assert.Equal("Feeder", r!.Ally.Name);
        Assert.True(r.Core);
        Assert.True(r.Score < RuinerPick.MaxScore);
        Assert.Contains(r.Reasons, x => x.Metric == "deaths" && x.Value == 14);
    }

    [Fact]
    public void EvenGame_NoRuiner()
    {
        Assert.Null(RuinerPick.Pick(Match(), 40 * 60));
    }

    [Fact]
    public void ImpactfulOfflaner_WithManyDeaths_IsNotTheRuiner()
    {
        // MVP-тройка: много смертей, но огромный урон, участие в убийствах и урон по строениям
        var mvp = P(3, true, 14, 11, 22, 17000, 170, 500, 600, 48000, name: "MVP", lane: 3, tower: 6000);
        var r = RuinerPick.Pick(Match(off: mvp), 40 * 60);
        Assert.True(r == null || r.Ally.Name != "MVP");
    }

    [Fact]
    public void BestOfTeam_IsNeverTheRuiner_EvenIfEveryoneIsBad()
    {
        var team = RuinerPick.ScoreTeam(Match(mid: P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder", lane: 2)), 40 * 60);
        Assert.Equal(5, team.Count);
        var r = RuinerPick.Pick(Match(mid: P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder", lane: 2)), 40 * 60);
        Assert.NotEqual(team[^1].Ally.Name, r!.Ally.Name);
    }

    [Fact]
    public void PlayerHimself_CanBeTheRuiner()
    {
        var me = P(1, true, 0, 16, 3, 16000, 110, 320, 360, 5000, you: true, name: "Me", lane: 1);
        var r = RuinerPick.Pick(Match(me: me), 40 * 60);
        Assert.NotNull(r);
        Assert.True(r!.Ally.IsYou);
    }

    [Fact]
    public void Roles_FromLane_RoamerAndPoorCoreHandled()
    {
        // мидер с меньшим фармом, чем саппорт, по линии всё равно кор; без линий — три самых богатых
        var list = Match(mid: P(2, true, 2, 6, 4, 6800, 90, 300, 400, 8000, name: "PoorMid", lane: 2));
        var cores = RuinerPick.Cores(list);
        Assert.Contains(list[1], cores);
        Assert.DoesNotContain(list[3], cores);
        var noLanes = list.Select(p => p with { LaneRole = null }).ToList();
        Assert.Equal(6, RuinerPick.Cores(noLanes).Count);
    }

    [Fact]
    public void ShortGameOrNoTable_NoRuiner()
    {
        Assert.Null(RuinerPick.Pick(Match(), 9 * 60));
        Assert.Null(RuinerPick.Pick(Match().Take(9).ToList(), 40 * 60));
        Assert.Null(RuinerPick.Pick(Match().Select(p => p with { IsYou = false }).ToList(), 40 * 60));
    }

    [Fact]
    public void Relative_IsDistanceFromMedian_Clamped()
    {
        Assert.Equal(0, RuinerPick.Relative(4, new double[] { 3, 4, 5 }, higherIsBetter: false, floor: 4));
        Assert.Equal(-0.25, RuinerPick.Relative(5, new double[] { 3, 4, 5 }, higherIsBetter: false, floor: 4), 3);
        Assert.Equal(-1, RuinerPick.Relative(15, new double[] { 3, 4, 15 }, higherIsBetter: false, floor: 4));
        Assert.Equal(1, RuinerPick.Relative(900, new double[] { 300, 400, 900 }, higherIsBetter: true, floor: 100));
    }
}
