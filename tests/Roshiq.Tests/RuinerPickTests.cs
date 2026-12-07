using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.36: «руинер матча» на карточке — худший союзник внутри своей роли.</summary>
public class RuinerPickTests
{
    private static ScoreRow P(int hero, bool radiant, int k, int d, int a, int nw, int lh, int gpm, int xpm, int dmg,
        bool you = false, string? name = null, int tower = 0, int heal = 0) =>
        new(hero, radiant, you, name ?? "p" + hero, 20, k, d, a, nw, lh, 0, gpm, xpm, dmg, tower, heal, new List<string>(), null);

    /// <summary>Обычный матч: у каждой команды три кора и два саппорта с правдоподобными цифрами.</summary>
    private static List<ScoreRow> Match(ScoreRow? replaceAllyCore = null)
    {
        var list = new List<ScoreRow>
        {
            P(1, true, 10, 3, 8, 22000, 300, 650, 700, 30000, you: true),
            replaceAllyCore ?? P(2, true, 8, 4, 10, 18000, 240, 560, 620, 26000, name: "Mid"),
            P(3, true, 6, 5, 12, 15000, 180, 480, 560, 20000, name: "Off"),
            P(4, true, 2, 6, 18, 7000, 30, 260, 400, 9000, name: "Sup4", heal: 1500),
            P(5, true, 1, 7, 20, 6000, 20, 240, 380, 7000, name: "Sup5", heal: 4000),
            P(6, false, 7, 6, 6, 20000, 280, 600, 650, 25000),
            P(7, false, 6, 7, 7, 17000, 230, 540, 600, 22000),
            P(8, false, 4, 8, 9, 14000, 170, 460, 540, 18000),
            P(9, false, 2, 8, 12, 6500, 25, 250, 390, 8000),
            P(10, false, 1, 9, 13, 5500, 15, 230, 370, 6000),
        };
        return list;
    }

    [Fact]
    public void FeedingCore_IsTheRuiner_NotTheSupport()
    {
        // мидер: 1/14/2, мало урона и золота — но всё ещё третий по ценности в команде, то есть кор
        var feeder = P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder");
        var r = RuinerPick.Pick(Match(feeder), 40 * 60);
        Assert.NotNull(r);
        Assert.Equal("Feeder", r!.Ally.Name);
        Assert.True(r.Core);
        Assert.Contains(r.Reasons, x => x.Metric == "deaths" && x.Value == 14);
        Assert.True(r.Reasons.Count <= 2);
    }

    [Fact]
    public void NormalGame_NoRuiner_SupportsNotBlamedForLowFarm()
    {
        Assert.Null(RuinerPick.Pick(Match(), 40 * 60));
    }

    [Fact]
    public void ShortGameOrNoTable_NoRuiner()
    {
        var feeder = P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000);
        Assert.Null(RuinerPick.Pick(Match(feeder), 12 * 60));
        Assert.Null(RuinerPick.Pick(Match(feeder).Take(9).ToList(), 40 * 60));
        var noYou = Match(feeder).Select(p => p with { IsYou = false }).ToList();
        Assert.Null(RuinerPick.Pick(noYou, 40 * 60));
    }

    [Fact]
    public void NeverPicksYouOrEnemy()
    {
        // сам игрок и враги сыграли ужасно — руинер всё равно только среди союзников (или никого)
        var list = Match(P(2, true, 1, 14, 2, 15500, 120, 330, 380, 6000, name: "Feeder"));
        list[0] = list[0] with { Kills = 0, Deaths = 20 };
        var r = RuinerPick.Pick(list, 40 * 60);
        if (r != null)
        {
            Assert.False(r.Ally.IsYou);
            Assert.True(r.Ally.IsRadiant);
        }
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
