using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.36.2: «руинер матча» на карточке — худший из пятерых в команде игрока (включая его самого), внутри своей роли.</summary>
public class RuinerPickTests
{
    private static ScoreRow P(int hero, bool radiant, int k, int d, int a, int nw, int lh, int gpm, int xpm, int dmg,
        bool you = false, string? name = null, int tower = 0, int heal = 0) =>
        new(hero, radiant, you, name ?? "p" + hero, 20, k, d, a, nw, lh, 0, gpm, xpm, dmg, tower, heal, new List<string>(), null);

    private static List<ScoreRow> Match(ScoreRow? me = null, ScoreRow? mid = null) => new()
    {
        me ?? P(1, true, 10, 3, 8, 22000, 300, 650, 700, 30000, you: true, name: "Me"),
        mid ?? P(2, true, 8, 4, 10, 18000, 240, 560, 620, 26000, name: "Mid"),
        P(3, true, 6, 5, 12, 15000, 180, 480, 560, 20000, name: "Off"),
        P(4, true, 2, 6, 18, 7000, 30, 260, 400, 9000, name: "Sup4", heal: 1500),
        P(5, true, 1, 7, 20, 6000, 20, 240, 380, 7000, name: "Sup5", heal: 4000),
        P(6, false, 7, 6, 6, 20000, 280, 600, 650, 25000),
        P(7, false, 6, 7, 7, 17000, 230, 540, 600, 22000),
        P(8, false, 4, 8, 9, 14000, 170, 460, 540, 18000),
        P(9, false, 2, 8, 12, 6500, 25, 250, 390, 8000),
        P(10, false, 1, 9, 13, 5500, 15, 230, 370, 6000),
    };

    [Fact]
    public void FeedingCore_IsTheRuiner_WithReasons()
    {
        var r = RuinerPick.Pick(Match(mid: P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder")), 40 * 60);
        Assert.NotNull(r);
        Assert.Equal("Feeder", r!.Ally.Name);
        Assert.True(r.Core);
        Assert.Contains(r.Reasons, x => x.Metric == "deaths" && x.Value == 14);
        Assert.Equal(2, r.Reasons.Count);
    }

    [Fact]
    public void PlayerHimself_CanBeTheRuiner()
    {
        var me = P(1, true, 0, 16, 3, 16000, 110, 320, 360, 5000, you: true, name: "Me");
        var r = RuinerPick.Pick(Match(me: me), 40 * 60);
        Assert.NotNull(r);
        Assert.True(r!.Ally.IsYou);
    }

    [Fact]
    public void NormalGame_StillNamesWorstOfFive_FromOwnTeamOnly()
    {
        var r = RuinerPick.Pick(Match(), 40 * 60);
        Assert.NotNull(r);
        Assert.True(r!.Ally.IsRadiant);
        Assert.Equal(2, r.Reasons.Count);
    }

    [Fact]
    public void ShortGameOrNoTable_NoRuiner()
    {
        Assert.Null(RuinerPick.Pick(Match(), 9 * 60));
        Assert.Null(RuinerPick.Pick(Match().Take(9).ToList(), 40 * 60));
        Assert.Null(RuinerPick.Pick(Match().Select(p => p with { IsYou = false }).ToList(), 40 * 60));
    }

    [Fact]
    public void Rank_WorstZero_BestOne_TiesShare()
    {
        Assert.Equal(0, RuinerPick.Rank(1, new double[] { 1, 2, 3 }, higherIsBetter: true));
        Assert.Equal(1, RuinerPick.Rank(3, new double[] { 1, 2, 3 }, higherIsBetter: true));
        Assert.Equal(1, RuinerPick.Rank(1, new double[] { 1, 2, 3 }, higherIsBetter: false));
        Assert.Equal(0.5, RuinerPick.Rank(2, new double[] { 2, 2, 2 }, higherIsBetter: true));
    }
}
