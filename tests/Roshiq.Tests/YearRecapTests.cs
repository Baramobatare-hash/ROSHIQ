using System.Text.Json;
using Roshiq.Data;
using Xunit;

namespace Roshiq.Tests;

public class YearRecapTests
{
    private static long At(int year, int month, int day, int hour) =>
        new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static YearMatch M(long id, int hero, bool? win, long start, int kills = 5, int deaths = 5, int dur = 2400, int gpm = 450,
        Dictionary<int, int>? mk = null) => new(id, hero, win, kills, deaths, 7, dur, start, gpm, mk);

    [Fact]
    public void Parse_ReadsWinFromSlot_AndMultiKillsOnlyWhenParsed()
    {
        const string json = """
        [{"match_id":11,"player_slot":2,"radiant_win":true,"duration":2976,"hero_id":8,"kills":13,"deaths":2,"assists":9,"gold_per_min":610,"start_time":1767225600,"multi_kills":{"2":4,"5":1}},
         {"match_id":12,"player_slot":130,"radiant_win":true,"duration":1900,"hero_id":2,"kills":1,"deaths":9,"assists":3,"gold_per_min":300,"start_time":1767312000,"multi_kills":null},
         {"match_id":0,"hero_id":5}]
        """;
        using var doc = JsonDocument.Parse(json);
        var rows = YearRecap.Parse(doc.RootElement);
        Assert.Equal(2, rows.Count);
        Assert.True(rows[0].Win);
        Assert.False(rows[1].Win); // Dire, а победили Radiant
        Assert.Equal(1, rows[0].MultiKills![5]);
        Assert.Null(rows[1].MultiKills);
    }

    [Fact]
    public void Compute_CountsStreaksRecordsAndOnlyThisYear()
    {
        var games = new List<YearMatch>
        {
            M(1, 8, true, At(2026, 1, 3, 12), kills: 27),
            M(2, 8, true, At(2026, 2, 3, 12)),
            M(3, 8, true, At(2026, 3, 3, 12), dur: 92 * 60),
            M(4, 1, false, At(2026, 4, 3, 12), deaths: 14),
            M(5, 1, false, At(2026, 5, 3, 12)),
            M(6, 2, true, At(2026, 6, 3, 12), deaths: 0, dur: 30 * 60),
            M(7, 2, true, At(2025, 12, 31, 12), kills: 50), // прошлый год — не считается
        };
        var s = YearRecap.Compute(games, 2026, TimeZoneInfo.Utc)!;
        Assert.Equal(6, s.Matches);
        Assert.Equal(4, s.Wins);
        Assert.Equal(3, s.WinStreak);
        Assert.Equal(2, s.LoseStreak);
        Assert.Equal(27, s.MaxKills!.Value);
        Assert.Equal(92 * 60, s.LongestGame!.Value);
        Assert.Equal(14, s.MaxDeaths!.Value);
        Assert.Equal(1, s.Deathless);
        Assert.Equal(8, s.TopHero!.HeroId);
        Assert.Equal(3, s.HeroPool);
    }

    [Fact]
    public void Compute_NightGamesUseLocalTime()
    {
        var games = Enumerable.Range(0, 6).Select(i => M(i + 1, 1, true, At(2026, 3, 10 + i, 0))).ToList(); // 00:00 UTC
        var moscow = TimeZoneInfo.CreateCustomTimeZone("MSK", TimeSpan.FromHours(3), "MSK", "MSK");
        Assert.Equal(0, YearRecap.Compute(games, 2026, TimeZoneInfo.Utc)!.NightGames);
        Assert.Equal(6, YearRecap.Compute(games, 2026, moscow)!.NightGames); // 03:00 по Москве
    }

    [Fact]
    public void Compute_RampagesOnlyFromParsedMatches()
    {
        var games = Enumerable.Range(0, 6).Select(i => M(i + 1, 1, true, At(2026, 5, 1 + i, 12))).ToList();
        games[2] = games[2] with { MultiKills = new Dictionary<int, int> { [5] = 1, [4] = 2 } };
        games[4] = games[4] with { MultiKills = new Dictionary<int, int> { [2] = 3 } };
        var s = YearRecap.Compute(games, 2026, TimeZoneInfo.Utc)!;
        Assert.Equal(2, s.Parsed);
        Assert.Equal(1, s.Rampages);
        Assert.Equal(2, s.UltraKills);
        Assert.Equal(3, s.FirstRampage!.MatchId);
    }

    [Fact]
    public void Compute_TooFewMatches_ReturnsNull()
    {
        var games = Enumerable.Range(0, YearRecap.MinMatches - 1).Select(i => M(i + 1, 1, true, At(2026, 5, 1 + i, 12))).ToList();
        Assert.Null(YearRecap.Compute(games, 2026, TimeZoneInfo.Utc));
    }

    [Fact]
    public void Title_PicksTheMostVisibleHabit()
    {
        var night = Enumerable.Range(0, 40).Select(i => M(i + 1, 1 + i % 10, i % 2 == 0, At(2026, 1, 1 + i % 28, i < 12 ? 3 : 15))).ToList();
        Assert.Equal("owl", YearRecap.Compute(night, 2026, TimeZoneInfo.Utc)!.Title);

        var deaths = Enumerable.Range(0, 30).Select(i => M(i + 1, 1 + i % 10, true, At(2026, 2, 1 + i % 28, 15), deaths: 11)).ToList();
        Assert.Equal("kamikaze", YearRecap.Compute(deaths, 2026, TimeZoneInfo.Utc)!.Title);

        var loyal = Enumerable.Range(0, 30).Select(i => M(i + 1, i < 15 ? 7 : 1 + i % 10, true, At(2026, 3, 1 + i % 28, 15))).ToList();
        Assert.Equal("loyal", YearRecap.Compute(loyal, 2026, TimeZoneInfo.Utc)!.Title);

        var plain = Enumerable.Range(0, 6).Select(i => M(i + 1, 1 + i, true, At(2026, 4, 1 + i, 15))).ToList();
        Assert.Equal("player", YearRecap.Compute(plain, 2026, TimeZoneInfo.Utc)!.Title);
    }

    [Fact]
    public void DaysSinceYearStart_CoversWholeYear()
    {
        Assert.Equal(347, YearRecap.DaysSinceYearStart(2026, new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(1, YearRecap.DaysSinceYearStart(2026, new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc)));
    }
}
