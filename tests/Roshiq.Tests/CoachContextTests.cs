using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using Roshiq.Core.Models;
using Roshiq.Data;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.33.0: «личный тренер» — выжимка истории игрока для ИИ-разбора.</summary>
public class CoachContextTests
{
    private static readonly DateTime T0 = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static MatchRecord Rec(string id, int hour, Position pos = Position.Carry, int heroId = 1, int deaths = 4, int? lh10 = 50,
        int gpm = 550, MatchResult result = MatchResult.Win, int[]? deathClocks = null)
    {
        var m = new MatchRecord
        {
            Id = "gsi-" + id, MatchId = id, Source = "GSI", HeroId = heroId, Position = pos, Deaths = deaths, Gpm = gpm,
            StartedUtc = T0.AddHours(hour), Result = result, DurationSec = 2400, Ended = true
        };
        m.Coverage.Add(new CoverageSpan { From = 0, To = 2400 });
        if (lh10 != null) m.Samples.Add(new MatchSample { Clock = 600, LastHits = lh10 });
        foreach (var c in deathClocks ?? Array.Empty<int>()) m.DeathEvents.Add(new DeathEvent { Clock = c, HadTeleport = true });
        return m;
    }

    private static MatchReview Review(string id, int heroId = 1, Position pos = Position.Carry, int deaths = 8, int? lh10 = 30) => new()
    {
        MatchId = id, HeroId = heroId, Position = pos, Parsed = true, Duration = 2400, RadiantWin = true, LastHits10 = lh10,
        Players =
        {
            new ScoreRow(heroId, true, true, "SecretNick", 20, 5, deaths, 7, 15000, 200, 10, 520, 600, 20000, 3000, 0, new(), null),
            new ScoreRow(26, false, false, "EnemyNick", 18, 9, 2, 12, 8000, 40, 1, 300, 350, 11000, 0, 0, new(), null),
        },
    };

    /// <summary>6 матчей на керри (герой 1), 3 на саппорте, текущий матч и один более поздний.</summary>
    private static List<MatchRecord> History()
    {
        var all = new List<MatchRecord>();
        for (int i = 0; i < 6; i++) all.Add(Rec("71000000" + (10 + i), i));
        for (int i = 0; i < 3; i++) all.Add(Rec("72000000" + (10 + i), 10 + i, Position.HardSupport, heroId: 5, deaths: 9, lh10: 5, gpm: 280, result: MatchResult.Loss));
        all.Add(Rec("7300000001", 50, deaths: 8, lh10: 30, gpm: 520, deathClocks: new[] { 200, 400, 1500 }));   // текущий
        all.Add(Rec("7300000002", 60));                                                                         // сыгран позже текущего
        return all;
    }

    [Fact]
    public void RoleBaseline_ComparesWithOwnMatchesOnThisRole()
    {
        var c = CoachContext.Build(Review("7300000001"), History())!;
        Assert.NotNull(c);
        Assert.Equal(9, c["matches_considered"]);                    // без текущего и без матча, сыгранного позже
        var role = Assert.IsType<Dictionary<string, object?>>(c["role_baseline"]);
        Assert.Contains("керри", (string)role["basis"]!);
        Assert.Equal(6, role["matches"]);
        Assert.Equal("обычно 50, сейчас 30", role["last_hits_10min"]);
        Assert.Equal("обычно 4, сейчас 8", role["deaths"]);
        Assert.Equal("обычно 0, сейчас 2", role["deaths_before_10min"]);
        Assert.Equal("обычно 550, сейчас 520", role["gpm"]);
        Assert.StartsWith("100% побед за 6 матчей", (string)role["win_rate"]!);
        var hero = Assert.IsType<Dictionary<string, object?>>(c["hero_baseline"]);
        Assert.Equal(6, hero["matches"]);
    }

    [Fact]
    public void RoleBaseline_FallsBackToAllMatches_WhenRoleIsRare()
    {
        var all = History();
        // текущий матч — на миде, где прошлых игр нет
        var c = CoachContext.Build(Review("7300000001", heroId: 14, pos: Position.Mid), all)!;
        var role = Assert.IsType<Dictionary<string, object?>>(c["role_baseline"]);
        Assert.Contains("все твои матчи", (string)role["basis"]!);
        Assert.Equal(9, role["matches"]);
        Assert.False(c.ContainsKey("hero_baseline"));                // на герое 14 игр нет
    }

    [Fact]
    public void Recurring_SaysHowOftenAndWhetherItHappenedNow()
    {
        var all = new List<MatchRecord>();
        for (int i = 0; i < 6; i++) all.Add(Rec("74000000" + (10 + i), i, deaths: i % 3 == 0 ? 3 : 10));
        all.Add(Rec("7400000099", 50, deaths: 9));
        var c = CoachContext.Build(Review("7400000099", deaths: 9), all)!;
        var list = Assert.IsType<List<string>>(c["recurring_mistakes"]);
        var deaths = Assert.Single(list, s => s.StartsWith("Много смертей"));
        Assert.Contains("в 4 из 6 последних матчей", deaths);
        Assert.EndsWith("в этом матче — да", deaths);
    }

    [Theory]
    [InlineData("Итог.\nГлавные ошибки:\n- три смерти до 10:00\nВ следующей игре:\n- до 10:00 — не больше 1 смерти", "до 10:00 — не больше 1 смерти")]
    [InlineData("Итог.\n**Задание на следующую игру:** 45 добиваний к 10:00", "45 добиваний к 10:00")]
    [InlineData("1) Итог.\n5) Задание на следующую игру:\n\n- ставь 2 обсервера до 15:00\n", "ставь 2 обсервера до 15:00")]
    [InlineData("Summary.\nNext game:\n- no more than 1 death before 10:00", "no more than 1 death before 10:00")]
    public void ExtractTask_FindsNewAndOldMarker(string ai, string expected)
    {
        Assert.Equal(expected, CoachContext.ExtractTask(ai));
    }

    [Fact]
    public void ExtractTask_NullWhenNoTask_AndMistakesStopAtNextSection()
    {
        Assert.Null(CoachContext.ExtractTask("Итог.\nГлавное:\n- что-то"));
        Assert.Null(CoachContext.ExtractTask(null));
        var ai = "Итог.\nПрошлое задание: выполнено частично.\nГлавное:\n- 3 смерти до 10:00\n- линия проиграна\nЧто получилось:\n- много драк\nЗадание на следующую игру:\n- 1 смерть до 10:00";
        Assert.Equal("3 смерти до 10:00; линия проиграна", CoachContext.ExtractMistakes(ai));
        Assert.Equal("1 смерть до 10:00", CoachContext.ExtractTask(ai));
    }

    [Fact]
    public void PreviousAiTasks_NewestFirst_WithHowLongAgo()
    {
        var all = new List<MatchRecord>();
        for (int i = 1; i <= 5; i++) all.Add(Rec("75000000" + (10 + i), i));
        all.Add(Rec("7500000099", 50));
        var reviews = new Dictionary<string, MatchReview>
        {
            ["7500000015"] = new() { MatchId = "7500000015", AiText = "Итог.\nГлавное:\n- 4 смерти до 10:00\nЗадание на следующую игру:\n- до 10:00 — не больше 1 смерти" },
            ["7500000013"] = new() { MatchId = "7500000013", AiText = "Итог.\nГлавные ошибки:\n- мало добиваний\nВ следующей игре:\n- 45 добиваний к 10:00" },
        };
        var c = CoachContext.Build(Review("7500000099"), all, id => reviews.GetValueOrDefault(id))!;
        var tasks = Assert.IsType<List<string>>(c["previous_ai_tasks"]);
        Assert.Equal(new List<string> { "прошлый матч: до 10:00 — не больше 1 смерти", "3 матча назад: 45 добиваний к 10:00" }, tasks);
        Assert.Equal("4 смерти до 10:00", c["previous_ai_mistakes"]);
    }

    [Fact]
    public void CurrentGoal_ShowsProgress()
    {
        var goal = new CoachGoal { Kind = GoalKind.FewerDeaths, Target = 5, FromMatchId = "1", CreatedUtc = T0.AddHours(-1) };
        goal.Results.Add(new GoalResult { MatchId = "x", Achieved = true, Value = 4 });
        var c = CoachContext.Build(Review("7300000001"), History(), goal: goal)!;
        var g = Assert.IsType<Dictionary<string, object?>>(c["current_goal"]);
        Assert.Equal("Не больше 5 смертей за игру", g["goal"]);
        Assert.Equal($"выполнено 1 из {GoalEngine.AchieveToClose}, попыток 1 из {GoalEngine.MaxAttempts}", g["progress"]);
        Assert.Equal("не выполнена (значение 8)", g["this_match"]);
    }

    [Fact]
    public void Trend_ComparesLastFiveWithPreviousFive()
    {
        var all = new List<MatchRecord>();
        for (int i = 0; i < 5; i++) all.Add(Rec("76000000" + (10 + i), i, deaths: 3, lh10: 40));
        for (int i = 5; i < 10; i++) all.Add(Rec("76000000" + (10 + i), i, deaths: 8, lh10: 55));
        all.Add(Rec("7600000099", 50));
        var c = CoachContext.Build(Review("7600000099"), all)!;
        var t = Assert.IsType<Dictionary<string, object?>>(c["trend"]);
        Assert.Equal("3 → 8 (хуже)", t["deaths_per_match"]);
        Assert.Equal("40 → 55 (лучше)", t["last_hits_10min"]);
    }

    [Fact]
    public void EmptyHistory_GivesNothing()
    {
        Assert.Null(CoachContext.Build(Review("7300000001"), new List<MatchRecord>()));
        Assert.Null(CoachContext.Build(Review("7300000001"), new List<MatchRecord> { Rec("7300000001", 50) }));
    }

    [Fact]
    public void NoPersonalData_AndFitsTheSizeLimit()
    {
        var all = History();
        var longText = "Итог.\nГлавное:\n- " + new string('а', 900) + "\nЗадание на следующую игру:\n- " + new string('б', 900);
        var c = CoachContext.Build(Review("7300000001"), all, id => new MatchReview { MatchId = id, AiText = longText },
            new CoachGoal { Kind = GoalKind.LastHits10, Target = 45, FromMatchId = "7100000010" })!;
        var json = CoachContext.ToJson(c);
        Assert.True(json.Length <= CoachContext.MaxJsonChars, json.Length.ToString());
        Assert.DoesNotContain("SecretNick", json);
        Assert.DoesNotContain("EnemyNick", json);
        foreach (var m in all) Assert.DoesNotContain(m.MatchId!, json);
        Assert.DoesNotContain("gsi-", json);
        Assert.DoesNotContain("steam", json, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"text\":\"ok\"}", System.Text.Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Client_SendsCoachNextToFacts_OnlyWhenGiven()
    {
        var r = Review("7300000001");
        var facts = MatchAiFacts.Build(r, id => id == 1 ? "Anti-Mage" : "Lion", k => k);
        var coach = CoachContext.Build(r, History());

        var h = new CaptureHandler();
        var client = new AiExplainClient("0.27.0", h);
        await client.ExplainAsync(r, facts, Language.Russian, CancellationToken.None, null, null, coach);
        var body = JsonNode.Parse(h.Body!)!.AsObject();
        Assert.NotNull(body["facts"]);
        Assert.Equal(9, body["coach"]!["matches_considered"]!.GetValue<int>());
        Assert.Contains("керри", h.Body!);                             // кириллица без \u-экранирования

        await client.ExplainAsync(r, facts, Language.Russian);       // старый вызов — без выжимки
        Assert.Null(JsonNode.Parse(h.Body!)!["coach"]);
    }
}
