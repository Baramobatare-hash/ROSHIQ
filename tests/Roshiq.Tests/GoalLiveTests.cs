using Roshiq.Core.Models;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.35: цель на игру по ходу матча — строка в оверлее и уведомления о переходах.</summary>
public class GoalLiveTests
{
    private static MatchRecord Live(Position pos = Position.Carry) => new()
    {
        Id = "gsi-live", MatchId = "900", Source = "GSI", HeroId = 1, Position = pos, StartedUtc = DateTime.UtcNow
    };

    private static CoachGoal Goal(GoalKind kind, int target, string? item = null) =>
        new() { Kind = kind, Target = target, ItemKey = item, FromMatchId = "800" };

    [Fact]
    public void FewerDeaths_CountsUp_ThenWarnsAtLimit_ThenFails()
    {
        var g = Goal(GoalKind.FewerDeaths, 4);
        var m = Live();
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(900, Deaths: 2))!.State);
        var limit = GoalLive.Status(g, m, new GoalLiveInput(1200, Deaths: 4))!;
        Assert.Equal(GoalLiveState.AtRisk, limit.State);
        Assert.Contains("4 из 4", limit.Ru);
        Assert.Equal(GoalLiveState.Failed, GoalLive.Status(g, m, new GoalLiveInput(1500, Deaths: 5))!.State);
    }

    [Fact]
    public void FewerDeaths_RecordedDeathsCountEvenWithoutGsiNumber()
    {
        var m = Live();
        m.Deaths = 3;
        Assert.Equal(GoalLiveState.AtRisk, GoalLive.Status(Goal(GoalKind.FewerDeaths, 3), m, new GoalLiveInput(900))!.State);
    }

    [Fact]
    public void GoldOnDeath_WarnsWhileCarryingGold_FailsOnRichDeath()
    {
        var g = Goal(GoalKind.GoldOnDeath, 1000);
        var m = Live();
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(600, GoldAtRisk: 400))!.State);
        Assert.Equal(GoalLiveState.AtRisk, GoalLive.Status(g, m, new GoalLiveInput(600, GoldAtRisk: 1300))!.State);
        m.DeathEvents.Add(new DeathEvent { Clock = 650, GoldAtRisk = 1300 });
        var failed = GoalLive.Status(g, m, new GoalLiveInput(700, GoldAtRisk: 100))!;
        Assert.Equal(GoalLiveState.Failed, failed.State);
        Assert.Contains("1300", failed.En);
    }

    [Fact]
    public void LastHits_FollowsPace_AndSettlesAtTenMinutes()
    {
        var g = Goal(GoalKind.LastHits10, 60);
        var m = Live();
        // первые минуты не судим
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(120, LastHits: 2))!.State);
        // 5:00 — по графику 30, есть 20 (меньше 85%)
        var behind = GoalLive.Status(g, m, new GoalLiveInput(300, LastHits: 20))!;
        Assert.Equal(GoalLiveState.AtRisk, behind.State);
        Assert.Contains("30", behind.Ru);
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(300, LastHits: 28))!.State);
        // 10:00 прошло: итог по записи матча
        m.Samples.Add(new MatchSample { Clock = 600, LastHits = 62 });
        Assert.Equal(GoalLiveState.Achieved, GoalLive.Status(g, m, new GoalLiveInput(900, LastHits: 90))!.State);
    }

    [Fact]
    public void LastHits_NotShownForSupports_AndUnknownWhenTenMinutesMissed()
    {
        var g = Goal(GoalKind.LastHits10, 60);
        Assert.Null(GoalLive.Status(g, Live(Position.HardSupport), new GoalLiveInput(300, LastHits: 5)));
        // ROSHIQ подключился на 15-й минуте: 10:00 не видели — исход не выдумываем
        Assert.Null(GoalLive.Status(g, Live(), new GoalLiveInput(900, LastHits: 120)));
    }

    [Fact]
    public void Teleport_WarnsWhileNoTp_FailsAboveAllowed()
    {
        var g = Goal(GoalKind.CarryTeleport, 1);
        var m = Live();
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(600))!.State);
        Assert.Equal(GoalLiveState.AtRisk,
            GoalLive.Status(g, m, new GoalLiveInput(600, ActiveAlerts: new[] { MatchAlerts.NoTeleport }))!.State);
        m.DeathEvents.Add(new DeathEvent { Clock = 700, HadTeleport = false });
        m.DeathEvents.Add(new DeathEvent { Clock = 900, HadTeleport = false });
        Assert.Equal(GoalLiveState.Failed, GoalLive.Status(g, m, new GoalLiveInput(950))!.State);
    }

    [Fact]
    public void Stash_UsesLiveAlertCounts()
    {
        var g = Goal(GoalKind.CourierStash, 0);
        var m = Live();
        Assert.Equal(GoalLiveState.AtRisk,
            GoalLive.Status(g, m, new GoalLiveInput(400, ActiveAlerts: new[] { MatchAlerts.ItemsInStash }))!.State);
        var counts = new Dictionary<string, int> { [MatchAlerts.ItemsInStash] = 1 };
        Assert.Equal(GoalLiveState.Failed, GoalLive.Status(g, m, new GoalLiveInput(500, AlertCounts: counts))!.State);
    }

    [Fact]
    public void ItemTiming_CountsDownThenSettles()
    {
        var g = Goal(GoalKind.ItemTiming, 900, "item_bfury");   // к 15:00, минута запаса — до 16:00
        var m = Live();
        Assert.Equal(GoalLiveState.OnTrack, GoalLive.Status(g, m, new GoalLiveInput(600))!.State);
        var soon = GoalLive.Status(g, m, new GoalLiveInput(900))!;
        Assert.Equal(GoalLiveState.AtRisk, soon.State);
        Assert.Contains("1:00", soon.Ru);
        m.ItemTimings["item_bfury"] = 930;
        Assert.Equal(GoalLiveState.Achieved, GoalLive.Status(g, m, new GoalLiveInput(940))!.State);
        Assert.Equal(GoalLiveState.Failed, GoalLive.Status(g, Live(), new GoalLiveInput(1000))!.State);
    }

    [Fact]
    public void Announce_OncePerState_DownwardOrDone_NoRiskAfterSettled()
    {
        var seen = new HashSet<GoalLiveState>();
        Assert.False(GoalLive.ShouldAnnounce(GoalLiveState.AtRisk, GoalLiveState.OnTrack, seen));   // вернулись к плану — молча
        Assert.True(GoalLive.ShouldAnnounce(GoalLiveState.OnTrack, GoalLiveState.AtRisk, seen));
        Assert.False(GoalLive.ShouldAnnounce(GoalLiveState.OnTrack, GoalLiveState.AtRisk, seen));   // второй раз за матч — нет
        Assert.False(GoalLive.ShouldAnnounce(GoalLiveState.AtRisk, GoalLiveState.AtRisk, seen));
        Assert.True(GoalLive.ShouldAnnounce(GoalLiveState.AtRisk, GoalLiveState.Failed, seen));
        Assert.False(GoalLive.ShouldAnnounce(GoalLiveState.Failed, GoalLiveState.AtRisk, seen));
    }

    [Fact]
    public void Badges_MatchStates()
    {
        Assert.Equal("", new GoalLiveStatus(GoalLiveState.OnTrack, "", "").Badge);
        Assert.Equal("!", new GoalLiveStatus(GoalLiveState.AtRisk, "", "").Badge);
        Assert.Equal("×", new GoalLiveStatus(GoalLiveState.Failed, "", "").Badge);
        Assert.Equal("✓", new GoalLiveStatus(GoalLiveState.Achieved, "", "").Badge);
    }
}
