using System.Runtime.CompilerServices;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>
/// 0.20: разбор по ходу матча на настоящих играх (обезличены: номера матчей и даты заменены).
/// 11.11.2026 после каждой игры повторялось одно и то же — «смерти» и «ТП»; разбор по ходу матча должен находить
/// своё в каждой игре, а роль из поиска не должна ломать сравнение.
/// </summary>
public class MatchStoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "roshiq-story-" + Guid.NewGuid().ToString("N"));

    public MatchStoryTests()
    {
        Directory.CreateDirectory(_dir);
        Log.FileEnabled = false;
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string FixturesDir([CallerFilePath] string self = "") => Path.Combine(Path.GetDirectoryName(self)!, "Fixtures", "story");

    private MatchRecord Load(string name)
    {
        var dir = Path.Combine(_dir, name);
        Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(FixturesDir(), name + ".json"), Path.Combine(dir, name + ".json"));
        return new MatchHistoryStore(dir).All().Single();
    }

    [Fact]
    public void SupportQueueButCoreFarm_IsAnalysedAsCore()
    {
        // Omniknight записан как поз. 5 (роль в поиске), а собран Radiance и 230 добиваний
        var m = Load("omniknight-core-as-pos5");
        Assert.Equal(Position.HardSupport, m.Position);
        Assert.True(MatchStory.PlaysCore(m));
        Assert.True(MatchStory.RoleMismatch(m));
        var pm = PostMatch.Build(m, new[] { m });
        Assert.True(pm.RoleMismatch);
    }

    [Fact]
    public void CoreQueueButSupportFarm_IsAnalysedAsSupport()
    {
        // Invoker записан как поз. 1, а сыграно 1/5/37 и 43 добивания — это игра саппорта, «простой без добиваний» тут не ошибка
        var m = Load("invoker-support-as-pos1");
        Assert.False(MatchStory.PlaysCore(m));
        Assert.DoesNotContain(MatchStory.Build(m), p => p.Insight.Kind == "stall");
    }

    [Fact]
    public void Story_FindsWhatHappenedInThisMatch()
    {
        var m = Load("lifestealer-carry");
        var story = MatchStory.Build(m);
        var kinds = story.Select(p => p.Insight.Kind).ToList();
        Assert.Contains("farm_drop", kinds);      // 50:00–60:00 доход упал примерно втрое
        Assert.Contains("no_buyback", kinds);     // 5 смертей после 30:00 без выкупа
        // 11:30–16:00 копил до 3294 и на 16:30 потратил почти всё (Radiance) — это накопление, а не «золото без покупок»
        Assert.DoesNotContain("gold_hold", kinds);
        Assert.Equal(story.OrderBy(p => p.Clock).Select(p => p.Clock), story.Select(p => p.Clock));
        Assert.All(story, p => Assert.False(string.IsNullOrWhiteSpace(p.Insight.Ru)));
        Assert.All(story, p => Assert.False(string.IsNullOrWhiteSpace(p.Insight.En)));
    }

    [Fact]
    public void Phases_IncomeIsComputedFromTheMatchGraph()
    {
        var m = Load("lifestealer-carry");
        var phases = MatchStory.Phases(m);
        Assert.True(phases.Count >= 6);
        Assert.Equal(0, phases[0].From);
        Assert.All(phases, p => Assert.InRange(p.GoldPerMin, 100, 2000));
    }

    /// <summary>Кор, 40 минут, полная запись; золото по точкам графика задаёт gold(clock).</summary>
    private static MatchRecord Farmed(Func<int, int> gold, params DeathEvent[] deaths)
    {
        var g = new MatchRecord
        {
            Id = "gsi-hold", MatchId = "hold", Source = "GSI", HeroId = 1, Position = Position.Carry, Gpm = 550,
            StartedUtc = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc), DurationSec = 2400, Ended = true, LastHits = 300
        };
        g.Coverage.Add(new CoverageSpan { From = 0, To = 2400 });
        for (int c = 0; c <= 2400; c += 30) g.Samples.Add(new MatchSample { Clock = c, Gpm = 550, LastHits = c / 8, Gold = gold(c) });
        g.DeathEvents.AddRange(deaths);
        return g;
    }

    private static bool HasGoldHold(MatchRecord m) => MatchStory.Build(m).Any(p => p.Insight.Kind == "gold_hold");

    [Fact]
    public void GoldHold_SavingThenBigPurchase_IsNotAMistake()
    {
        // 12:00–17:30 копит от 2000 до 2950 (Maelstrom), на 18:00 покупает — золото падает почти до нуля
        var m = Farmed(c => c >= 720 && c <= 1050 ? 2000 + (c - 720) / 30 * 86 : 300);
        Assert.False(HasGoldHold(m));
    }

    [Fact]
    public void GoldHold_LongIdleOrNoPurchase_IsAMistake()
    {
        // 3000+ золота дольше 5 минут подряд — ошибка, даже если потом купил дорогой предмет
        var idle = Farmed(c => c >= 720 && c <= 1140 ? 3200 : 300);
        Assert.True(HasGoldHold(idle));

        // 2500 золота 6 минут, а после пика — лишь мелкая покупка (золото упало меньше чем на 70%)
        var small = Farmed(c => c >= 720 && c <= 1080 ? 2500 : c > 1080 && c <= 1500 ? 1800 : 300);
        Assert.True(HasGoldHold(small));

        // золото «ушло» из-за смерти, а не покупки — накопление не засчитывается
        var died = Farmed(c => c >= 720 && c <= 1050 ? 2600 : 300, new DeathEvent { Clock = 1065, GoldAtRisk = 2600, HadTeleport = true });
        Assert.True(HasGoldHold(died));
    }

    [Fact]
    public void MainMistake_ChangesWhenTheSameKindRepeats()
    {
        // две игры подряд с одной и той же главной ошибкой: во второй — другая проблема почти такой же важности
        MatchRecord Game(string id, DateTime when)
        {
            var g = new MatchRecord
            {
                Id = "gsi-" + id, MatchId = id, Source = "GSI", HeroId = 1, Position = Position.Carry, Gpm = 500,
                StartedUtc = when, DurationSec = 2400, Ended = true, Deaths = 4, LastHits = 300
            };
            g.Coverage.Add(new CoverageSpan { From = 0, To = 2400 });
            for (int c = 0; c <= 2400; c += 30) g.Samples.Add(new MatchSample { Clock = c, Gpm = 500, LastHits = c / 8, Gold = 300 });
            // три смерти без ТП (−2) и две с большим золотом (−2)
            g.DeathEvents.AddRange(new[]
            {
                new DeathEvent { Clock = 700, HadTeleport = false, GoldAtRisk = 2000 },
                new DeathEvent { Clock = 1300, HadTeleport = false, GoldAtRisk = 2000 },
                new DeathEvent { Clock = 1900, HadTeleport = false, GoldAtRisk = 100 },
            });
            return g;
        }
        var first = Game("1", new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));
        var second = Game("2", new DateTime(2026, 1, 1, 13, 0, 0, DateTimeKind.Utc));
        var all = new[] { first, second };
        var a = PostMatch.Build(first, all).MainMistake!;
        var b = PostMatch.Build(second, all).MainMistake!;
        Assert.NotEqual(a.Kind, b.Kind);
    }
}
