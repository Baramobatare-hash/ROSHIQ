using System.Text.Json;
using Roshiq.Core.Models;
using Roshiq.Data;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.33.2: ИИ-тренер сравнивает и с матчами, сыгранными без ROSHIQ (подробная запись OpenDota и сохранённые разборы).</summary>
public class CoachEnrichmentTests
{
    private static readonly DateTime T0 = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static MatchRecord Od(string id, int hour, int deaths = 4, int gpm = 500, int xpm = 600, int kills = 6, int assists = 8) => new()
    {
        Id = "od-" + id, MatchId = id, Source = "OpenDota", HeroId = 1, Deaths = deaths, Gpm = gpm, Xpm = xpm,
        Kills = kills, Assists = assists, StartedUtc = T0.AddHours(hour), Result = MatchResult.Win, DurationSec = 2400,
    };

    private static MatchReview Current(string id) => new()
    {
        MatchId = id, HeroId = 1, Position = Position.Carry, Parsed = true, Duration = 2400, RadiantWin = true, LastHits10 = 30,
        Players = { new ScoreRow(1, true, true, null, 20, 5, 8, 7, 15000, 200, 10, 520, 600, 20000, 3000, 0, new(), null) },
    };

    /// <summary>Матч OpenDota: вы (слот 0, лёгкая линия) и союзник там же, плюс мидер. Смерти — по журналу убийств врага.</summary>
    private static MatchDetails Details(bool parsed, int myLh10 = 48, int mateLh10 = 9, int deaths = 2, params int[] deathTimes)
    {
        string Lh(int at10) => parsed ? $", \"lh_t\": [0,5,10,15,20,25,30,35,40,45,{at10}]" : "";
        var kills = string.Join(",", deathTimes.Select(t => $"{{\"time\":{t},\"key\":\"npc_dota_hero_antimage\"}}"));
        var json = $$"""
        {
          "match_id": 1, "duration": 2400, "radiant_win": true {{(parsed ? ", \"version\": 22" : "")}},
          "players": [
            { "account_id": 42, "player_slot": 0, "hero_id": 1, "deaths": {{deaths}}, "lane_role": 1 {{Lh(myLh10)}} },
            { "account_id": 7, "player_slot": 1, "hero_id": 5, "lane_role": 1 {{Lh(mateLh10)}} },
            { "account_id": 8, "player_slot": 2, "hero_id": 11, "lane_role": 2 {{Lh(60)}} },
            { "account_id": 9, "player_slot": 128, "hero_id": 26, "lane_role": 3, "kills_log": [{{kills}}] }
          ]
        }
        """;
        using var doc = JsonDocument.Parse(json);
        return MatchDetails.Parse(doc.RootElement, 42, id => id == 1 ? "npc_dota_hero_antimage" : null)!;
    }

    [Fact]
    public void Details_GuessPositionFromLaneAndLastHits()
    {
        Assert.Equal(Position.Carry, Details(true, 48, 9).YourPosition);
        Assert.Equal(Position.HardSupport, Details(true, 6, 40).YourPosition);   // на той же линии больше добивает союзник
        Assert.Null(Details(false).YourPosition);                                 // без разбора роли не знаем
    }

    [Fact]
    public void Apply_AddsLaneData_OnlyWhatIsKnown()
    {
        var now = T0.AddDays(10);
        var rec = MatchEnrichment.Apply(Od("8000000001", 1), Details(true, 48, 9, 2, 300, 1500), now);
        Assert.True(rec.DetailParsed);
        Assert.Equal(48, rec.LastHitsAt(600));
        Assert.Equal(1, rec.DeathsBefore10);
        Assert.Equal(Position.Carry, rec.PositionGuess);
        Assert.Null(rec.Position);                                               // роль игрока не подменяется догадкой
        Assert.False(MatchEnrichment.Needs(rec, now.AddDays(5)));

        // одна смерть не найдена в журнале (крипы/башня) — «до 10:00» неизвестно
        var partial = MatchEnrichment.Apply(Od("8000000002", 2), Details(true, 48, 9, 3, 300, 1500), now);
        Assert.Null(partial.DeathsBefore10);

        // запись ещё не разобрана: ничего не придумываем, повторим позже
        var raw = MatchEnrichment.Apply(Od("8000000003", 3), Details(false), now);
        Assert.False(raw.DetailParsed);
        Assert.Null(raw.LastHitsAt(600));
        Assert.False(MatchEnrichment.Needs(raw, now.AddMinutes(30)));
        Assert.True(MatchEnrichment.Needs(raw, now + MatchEnrichment.RetryAfter));
        // старый матч OpenDota так и не разобрал — после нескольких попыток больше не спрашиваем
        for (int i = 1; i < MatchEnrichment.MaxAttempts; i++) raw = MatchEnrichment.Apply(raw, Details(false), now.AddDays(i));
        Assert.False(MatchEnrichment.Needs(raw, now.AddDays(30)));
    }

    [Fact]
    public void Pick_TakesOnlyPastMatchesWithoutRoshiqRecord()
    {
        var all = new List<MatchRecord> { Od("8000000001", 1), Od("8000000002", 2), Od("8000000009", 9) };
        all.Add(new MatchRecord { Id = "gsi-x", MatchId = "8000000003", Source = "GSI", HeroId = 1, StartedUtc = T0.AddHours(3), DurationSec = 2400 });
        var cur = new MatchRecord { Id = "od-cur", MatchId = "8000000005", Source = "OpenDota", HeroId = 1, StartedUtc = T0.AddHours(5), DurationSec = 2400 };
        all.Add(cur);
        var pick = MatchEnrichment.Pick(Current("8000000005"), all, T0.AddDays(1));
        Assert.Equal(new[] { "8000000002", "8000000001" }, pick.Select(m => m.MatchId));   // без GSI, текущего и более позднего
    }

    [Fact]
    public void Baseline_UsesEnrichedAndReviewedMatches()
    {
        var now = T0.AddDays(10);
        var all = new List<MatchRecord>();
        for (int i = 0; i < 3; i++)
            all.Add(MatchEnrichment.Apply(Od("810000000" + i, i), Details(true, 50, 9, 2, 300, 1500), now));
        all.Add(Od("8200000001", 5));                                             // без подробной записи, но с разбором
        all.Add(Od("8200000002", 6));                                             // о линии неизвестно ничего
        all.Add(new MatchRecord { Id = "od-cur", MatchId = "8300000001", Source = "OpenDota", HeroId = 1, StartedUtc = T0.AddHours(20), DurationSec = 2400 });
        var reviewed = new MatchReview { MatchId = "8200000001", HeroId = 1, Position = Position.Carry, LastHits10 = 42 };

        var c = CoachContext.Build(Current("8300000001"), all, id => id == "8200000001" ? reviewed : null)!;
        var role = Assert.IsType<Dictionary<string, object?>>(c["role_baseline"]);
        Assert.Contains("керри", (string)role["basis"]!);
        Assert.Equal(4, role["matches"]);                                         // 3 по записи OpenDota + 1 по разбору
        Assert.Equal("обычно 48, сейчас 30", role["last_hits_10min"]);           // (50·3 + 42) / 4
        Assert.Equal("обычно 1 (по 3 матчам), в этом матче нет данных", role["deaths_before_10min"]);
        Assert.Equal("обычно 600, сейчас 600", role["xpm"]);
        Assert.Equal("обычно 3.5, сейчас 1.5", role["kda"]);
        Assert.Equal("из 5 матчей: роль известна в 4, добивания к 10:00 — в 4, смерти до 10:00 — в 3", c["data_coverage"]);
    }

    [Fact]
    public void NextGoal_HasNumberFromThisMatch_AndVariesBetweenMatches()
    {
        Insight Goal(string id, int deaths)
        {
            var m = new MatchRecord { Id = "gsi-" + id, MatchId = id, Source = "GSI", Deaths = deaths, DurationSec = 2400 };
            return PostMatch.NextGoal(new PostMatchSummary(m, Array.Empty<Insight>(), new Insight("deaths", -3, "", ""), 3));
        }
        var g = Goal("7000000001", 9).Text(Language.Russian);
        Assert.StartsWith("Цель — не больше 6 смертей (в этом матче 9).", g);
        Assert.Equal(g, Goal("7000000001", 9).Text(Language.Russian));           // тот же матч — тот же текст
        var texts = Enumerable.Range(0, 12).Select(i => Goal("70000001" + i.ToString("00"), 9).Text(Language.Russian)).Distinct().Count();
        Assert.True(texts >= 2, "формулировка цели должна меняться от матча к матчу");
    }
}
