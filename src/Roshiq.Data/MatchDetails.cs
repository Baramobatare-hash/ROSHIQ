using System.Globalization;
using System.Text.Json;
using Roshiq.Core.Diagnostics;

namespace Roshiq.Data;

/// <summary>Сравнение с другими игроками на этом герое (OpenDota benchmarks): raw — ваше значение, pct — доля игроков ниже вас (0…1).</summary>
public sealed record Benchmark(string Key, double Raw, double Pct);

/// <summary>Покупка предмета (время в секундах игрового времени, ключ item_xxx).</summary>
public sealed record Purchase(int Time, string ItemKey);

/// <summary>Ваша смерть: время и герой-убийца (0 — не герой: крипы, башня, нейтралы).</summary>
public sealed record DeathBy(int Time, int KillerHeroId);

/// <summary>Вард: где поставлен (0…1 по ширине/высоте карты, 0,0 — левый нижний угол), когда, сколько прожил, снят ли врагом.</summary>
public sealed record WardRecord(double X, double Y, int Placed, int? Lifetime, bool Dewarded);

/// <summary>0.22.0: убийство героя из журналов всех игроков: время, убил ли ваш союзник, жертва — ваш союзник.</summary>
public sealed record HeroKill(int Time, bool ByYourTeam, bool VictimYourTeam);

/// <summary>0.22.0: событие матча: вышка, барак, трон (Kind = tower/rax/fort, Tier, Lane) или Рошан (Kind = roshan). Ours — здание вашей команды / Рошана убили вы.</summary>
public sealed record MatchObjective(int Time, string Kind, bool Ours, int Tier, string Lane);

/// <summary>0.25.0: строка таблицы матча — один из десяти игроков (как сводка матча на STRATZ). Предметы — числовые id OpenDota.</summary>
public sealed record MatchPlayer(int HeroId, bool IsRadiant, bool IsYou, string? Name, int Level, int Kills, int Deaths, int Assists,
    int NetWorth, int LastHits, int Denies, int Gpm, int Xpm, int HeroDamage, int TowerDamage, int HeroHealing,
    IReadOnlyList<int> ItemIds, int NeutralId,
    int? LaneRole = null, bool Roaming = false, double? Stuns = null, int? Wards = null);

/// <summary>0.40: любой матч по ID — итог и таблица из десяти игроков (для «кто руинер» в чужом матче).</summary>
public sealed record PublicMatch(long MatchId, int Duration, bool? RadiantWin, bool Parsed, IReadOnlyList<MatchPlayer> Players);

/// <summary>Разобранный OpenDota матч — только данные одного игрока (вас).</summary>
public sealed class MatchDetails
{
    public long MatchId { get; init; }
    /// <summary>Запись матча разобрана (есть графики, покупки, варды). Иначе есть только итог.</summary>
    public bool Parsed { get; init; }
    public int Duration { get; init; }
    public bool? Won { get; init; }
    public int HeroId { get; init; }
    public bool IsRadiant { get; init; }
    public int Kills { get; init; }
    public int Deaths { get; init; }
    public int Assists { get; init; }
    public IReadOnlyList<Benchmark> Benchmarks { get; init; } = Array.Empty<Benchmark>();
    /// <summary>Добивания/денаи по минутам (индекс — минута).</summary>
    public IReadOnlyList<int> LastHitsByMinute { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> DeniesByMinute { get; init; } = Array.Empty<int>();
    public IReadOnlyList<Purchase> Purchases { get; init; } = Array.Empty<Purchase>();
    public IReadOnlyList<DeathBy> DeathsBy { get; init; } = Array.Empty<DeathBy>();
    public IReadOnlyList<WardRecord> Observers { get; init; } = Array.Empty<WardRecord>();
    public IReadOnlyList<WardRecord> Sentries { get; init; } = Array.Empty<WardRecord>();
    /// <summary>Эффективность линии 0…100 (доля от максимально возможного золота с линии к 10:00).</summary>
    public double? LaneEfficiency { get; init; }
    public int? CampsStacked { get; init; }
    /// <summary>0.22.0: перевес вашей команды по золоту и опыту по минутам (минус — отстаёте).</summary>
    public IReadOnlyList<int> TeamGoldAdv { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> TeamXpAdv { get; init; } = Array.Empty<int>();
    public IReadOnlyList<HeroKill> HeroKills { get; init; } = Array.Empty<HeroKill>();
    public IReadOnlyList<MatchObjective> Objectives { get; init; } = Array.Empty<MatchObjective>();
    /// <summary>0.25.0: все игроки матча (сначала Свет, потом Тьма) и счёт по убийствам.</summary>
    public IReadOnlyList<MatchPlayer> Players { get; init; } = Array.Empty<MatchPlayer>();
    public int RadiantScore { get; init; }
    public int DireScore { get; init; }
    public bool? RadiantWin { get; init; }
    /// <summary>0.33.2: позиция игрока по линии (lane_role) и добиваниям к 10:00 среди союзников на той же линии.
    /// Только для разобранной записи; null — не определить (лес, нет данных).</summary>
    public Roshiq.Core.Models.Position? YourPosition { get; init; }
    /// <summary>0.33.2: все смерти игрока найдены в журналах убийств героев (иначе часть смертей — от крипов/башен, без времени).</summary>
    public bool AllDeathsTimed => Parsed && DeathsBy.Count == Deaths;

    public int? LastHitsAt(int minute) => minute < LastHitsByMinute.Count ? LastHitsByMinute[minute] : null;
    public int? DeniesAt(int minute) => minute < DeniesByMinute.Count ? DeniesByMinute[minute] : null;

    /// <summary>
    /// Разобрать ответ OpenDota /matches/{id} для игрока accountId.
    /// heroNpc — npc-имя героя по id («npc_dota_hero_axe»), нужно, чтобы найти ваши смерти в журналах убийств.
    /// </summary>
    /// <summary>Строка таблицы матча — один игрок из массива players ответа OpenDota.</summary>
    private static MatchPlayer ReadPlayer(JsonElement p, bool isYou)
    {
        int ps = Int(p, "player_slot") ?? 0;
        var items = new List<int>();
        for (int i = 0; i < 6; i++) items.Add(Int(p, "item_" + i) ?? 0);
        string? name = Str(p, "personaname");
        return new MatchPlayer(
            Int(p, "hero_id") ?? 0, ps < 128, isYou,
            string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Int(p, "level") ?? 0, Int(p, "kills") ?? 0, Int(p, "deaths") ?? 0, Int(p, "assists") ?? 0,
            Int(p, "net_worth") ?? Int(p, "total_gold") ?? 0, Int(p, "last_hits") ?? 0, Int(p, "denies") ?? 0,
            Int(p, "gold_per_min") ?? 0, Int(p, "xp_per_min") ?? 0,
            Int(p, "hero_damage") ?? 0, Int(p, "tower_damage") ?? 0, Int(p, "hero_healing") ?? 0,
            items, Int(p, "item_neutral") ?? 0,
            // 0.37: для выбора руинера — линия (1 лёгкая, 2 центр, 3 сложная, 4 лес), роумер, станы, поставленные варды
            Int(p, "lane_role"), p.TryGetProperty("is_roaming", out var roamEl) && roamEl.ValueKind == JsonValueKind.True,
            Dbl(p, "stuns"), WardsPlaced(p));
    }

    /// <summary>
    /// 0.40: любой матч, не обязательно ваш, — все десять игроков (Свет первыми). accountId — отметить вас, если вы там есть.
    /// null — в ответе нет игроков (матч не найден).
    /// </summary>
    public static PublicMatch? ParsePublic(JsonElement root, long? accountId)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            return null;
        var table = new List<MatchPlayer>();
        foreach (var p in players.EnumerateArray())
            table.Add(ReadPlayer(p, accountId is long a && Long(p, "account_id") == a));
        if (table.Count == 0) return null;
        bool? radiantWin = root.TryGetProperty("radiant_win", out var rw) && rw.ValueKind is JsonValueKind.True or JsonValueKind.False ? rw.GetBoolean() : null;
        bool parsed = (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number)
                      || table.Any(x => x.LaneRole != null);
        return new PublicMatch(Long(root, "match_id") ?? 0, Int(root, "duration") ?? 0, radiantWin, parsed,
            table.OrderBy(x => x.IsRadiant ? 0 : 1).ToList());
    }

    public static MatchDetails? Parse(JsonElement root, long accountId, Func<int, string?> heroNpc)
    {
        // (строки таблицы матча — ReadPlayer ниже)
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            return null;
        JsonElement? me = null;
        foreach (var p in players.EnumerateArray())
            if (Long(p, "account_id") == accountId) { me = p; break; }
        if (me is not JsonElement m) return null;

        int heroId = Int(m, "hero_id") ?? 0;
        int slot = Int(m, "player_slot") ?? 0;
        bool radiant = slot < 128;
        bool? radiantWin = root.TryGetProperty("radiant_win", out var rw) && rw.ValueKind is JsonValueKind.True or JsonValueKind.False ? rw.GetBoolean() : null;
        bool parsed = (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number)
                      || (m.TryGetProperty("lh_t", out var lht) && lht.ValueKind == JsonValueKind.Array && lht.GetArrayLength() > 0);

        var benchmarks = new List<Benchmark>();
        if (m.TryGetProperty("benchmarks", out var b) && b.ValueKind == JsonValueKind.Object)
            foreach (var prop in b.EnumerateObject())
                if (prop.Value.ValueKind == JsonValueKind.Object && Dbl(prop.Value, "raw") is double raw && Dbl(prop.Value, "pct") is double pct)
                    benchmarks.Add(new Benchmark(prop.Name, raw, Math.Clamp(pct, 0, 1)));

        var purchases = new List<Purchase>();
        if (m.TryGetProperty("purchase_log", out var pl) && pl.ValueKind == JsonValueKind.Array)
            foreach (var e in pl.EnumerateArray())
                if (Int(e, "time") is int t && Str(e, "key") is string key && key.Length > 0)
                    purchases.Add(new Purchase(t, key.StartsWith("item_", StringComparison.Ordinal) ? key : "item_" + key));

        // Кто вас убивал: ваш npc-герой в kills_log других игроков
        var deaths = new List<DeathBy>();
        if (heroNpc(heroId) is string myNpc)
            foreach (var p in players.EnumerateArray())
            {
                if (Long(p, "account_id") == accountId && Int(p, "player_slot") == slot) continue;
                if (!p.TryGetProperty("kills_log", out var kl) || kl.ValueKind != JsonValueKind.Array) continue;
                int killer = Int(p, "hero_id") ?? 0;
                foreach (var k in kl.EnumerateArray())
                    if (Str(k, "key") == myNpc && Int(k, "time") is int t) deaths.Add(new DeathBy(t, killer));
            }

        // 0.22.0: все убийства героев — чтобы понять, была ли ваша смерть разменом
        var heroKills = new List<HeroKill>();
        foreach (var p in players.EnumerateArray())
        {
            if (!p.TryGetProperty("kills_log", out var kl) || kl.ValueKind != JsonValueKind.Array) continue;
            bool killerRadiant = (Int(p, "player_slot") ?? 0) < 128;
            foreach (var k in kl.EnumerateArray())
                if (Int(k, "time") is int t && Str(k, "key") is string victim && victim.StartsWith("npc_dota_hero_", StringComparison.Ordinal))
                    heroKills.Add(new HeroKill(t, killerRadiant == radiant, killerRadiant != radiant));
        }
        int sign = radiant ? 1 : -1;

        var table = new List<MatchPlayer>();
        foreach (var p in players.EnumerateArray())
            table.Add(ReadPlayer(p, (Int(p, "player_slot") ?? 0) == slot && Long(p, "account_id") == accountId));
        int radiantKills = table.Where(x => x.IsRadiant).Sum(x => x.Kills), direKills = table.Where(x => !x.IsRadiant).Sum(x => x.Kills);

        return new MatchDetails
        {
            MatchId = Long(root, "match_id") ?? 0,
            Parsed = parsed,
            Duration = Int(root, "duration") ?? 0,
            Won = radiantWin == null ? null : radiantWin == radiant,
            HeroId = heroId,
            IsRadiant = radiant,
            Kills = Int(m, "kills") ?? 0,
            Deaths = Int(m, "deaths") ?? 0,
            Assists = Int(m, "assists") ?? 0,
            Benchmarks = benchmarks,
            LastHitsByMinute = IntArray(m, "lh_t"),
            DeniesByMinute = IntArray(m, "dn_t"),
            Purchases = purchases,
            DeathsBy = deaths.OrderBy(d => d.Time).ToList(),
            Observers = Wards(m, "obs_log", "obs_left_log"),
            Sentries = Wards(m, "sen_log", "sen_left_log"),
            LaneEfficiency = Dbl(m, "lane_efficiency_pct"),
            CampsStacked = Int(m, "camps_stacked"),
            TeamGoldAdv = IntArray(root, "radiant_gold_adv").Select(x => x * sign).ToList(),
            TeamXpAdv = IntArray(root, "radiant_xp_adv").Select(x => x * sign).ToList(),
            HeroKills = heroKills.OrderBy(k => k.Time).ToList(),
            Objectives = ParseObjectives(root, radiant),
            Players = table.OrderBy(x => x.IsRadiant ? 0 : 1).ToList(),
            RadiantScore = Int(root, "radiant_score") ?? radiantKills,
            DireScore = Int(root, "dire_score") ?? direKills,
            RadiantWin = radiantWin,
            YourPosition = parsed ? GuessPosition(players, slot, radiant) : null,
        };
    }

    /// <summary>
    /// 0.33.2: позиция по lane_role OpenDota (1 — лёгкая, 2 — центр, 3 — сложная, 4 — лес). На общей линии кор — тот,
    /// у кого больше добиваний к 10:00, остальные — поддержка. Роумер считается четвёркой.
    /// </summary>
    internal static Roshiq.Core.Models.Position? GuessPosition(JsonElement players, int mySlot, bool radiant)
    {
        var team = new List<(int Slot, int? Lane, bool Roam, int Lh10)>();
        foreach (var p in players.EnumerateArray())
        {
            int ps = Int(p, "player_slot") ?? 0;
            if ((ps < 128) != radiant) continue;
            var lh = IntArray(p, "lh_t");
            int lh10 = lh.Count > 10 ? lh[10] : lh.Count > 0 ? lh[^1] : Int(p, "last_hits") ?? 0;
            bool roam = p.TryGetProperty("is_roaming", out var r) && r.ValueKind == JsonValueKind.True;
            team.Add((ps, Int(p, "lane_role"), roam, lh10));
        }
        var me = team.FirstOrDefault(t => t.Slot == mySlot);
        if (me.Lane is not int lane || team.Count == 0) return null;
        if (me.Roam) return Roshiq.Core.Models.Position.SoftSupport;
        var mates = team.Where(t => t.Lane == lane && !t.Roam).ToList();
        bool top = mates.All(t => t.Slot == mySlot || t.Lh10 < me.Lh10);
        return lane switch
        {
            2 => top ? Roshiq.Core.Models.Position.Mid : Roshiq.Core.Models.Position.SoftSupport,
            1 => top ? Roshiq.Core.Models.Position.Carry : Roshiq.Core.Models.Position.HardSupport,
            3 => top ? Roshiq.Core.Models.Position.Offlane : Roshiq.Core.Models.Position.SoftSupport,
            _ => null,
        };
    }

    /// <summary>Вышки, бараки, трон и Рошан из objectives. Ключ здания: npc_dota_goodguys_tower2_mid, npc_dota_badguys_melee_rax_bot, …_fort.</summary>
    public static IReadOnlyList<MatchObjective> ParseObjectives(JsonElement root, bool radiant)
    {
        var list = new List<MatchObjective>();
        if (!root.TryGetProperty("objectives", out var objs) || objs.ValueKind != JsonValueKind.Array) return list;
        foreach (var o in objs.EnumerateArray())
        {
            if (Int(o, "time") is not int t) continue;
            var type = Str(o, "type");
            if (type == "CHAT_MESSAGE_ROSHAN_KILL" && Int(o, "team") is int team)
                list.Add(new MatchObjective(t, "roshan", (team == 2) == radiant, 0, ""));
            else if (type == "building_kill" && Str(o, "key") is string key)
            {
                bool good = key.Contains("goodguys", StringComparison.Ordinal);
                if (!good && !key.Contains("badguys", StringComparison.Ordinal)) continue;
                bool ours = good == radiant;
                var m = System.Text.RegularExpressions.Regex.Match(key, @"tower(\d)_?(top|mid|bot)?");
                if (m.Success)
                    list.Add(new MatchObjective(t, "tower", ours, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value));
                else if (System.Text.RegularExpressions.Regex.Match(key, @"(melee|range)_rax_(top|mid|bot)") is { Success: true } rax)
                    list.Add(new MatchObjective(t, rax.Groups[1].Value == "melee" ? "rax_melee" : "rax_range", ours, 0, rax.Groups[2].Value));
                else if (key.EndsWith("_fort", StringComparison.Ordinal))
                    list.Add(new MatchObjective(t, "fort", ours, 0, ""));
            }
        }
        return list.OrderBy(o => o.Time).ToList();
    }

    /// <summary>Варды: координаты OpenDota в клетках 64…192 → 0…1; время жизни — по ehandle из журнала снятых.</summary>
    private static IReadOnlyList<WardRecord> Wards(JsonElement m, string placedKey, string leftKey)
    {
        if (!m.TryGetProperty(placedKey, out var placed) || placed.ValueKind != JsonValueKind.Array) return Array.Empty<WardRecord>();
        var left = new Dictionary<long, (int Time, bool Dewarded)>();
        if (m.TryGetProperty(leftKey, out var l) && l.ValueKind == JsonValueKind.Array)
            foreach (var e in l.EnumerateArray())
                if (Long(e, "ehandle") is long h && Int(e, "time") is int t)
                    left[h] = (t, Str(e, "attackername") is string a && a.Length > 0);
        var result = new List<WardRecord>();
        foreach (var e in placed.EnumerateArray())
        {
            if (Int(e, "time") is not int t || Dbl(e, "x") is not double x || Dbl(e, "y") is not double y) continue;
            int? life = null;
            bool dewarded = false;
            if (Long(e, "ehandle") is long h && left.TryGetValue(h, out var gone)) { life = Math.Max(0, gone.Time - t); dewarded = gone.Dewarded; }
            result.Add(new WardRecord(Math.Clamp((x - 64) / 128.0, 0, 1), Math.Clamp((y - 64) / 128.0, 0, 1), t, life, dewarded));
        }
        return result;
    }

    private static IReadOnlyList<int> IntArray(JsonElement e, string name) =>
        e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number ? x.GetInt32() : 0).ToList()
            : Array.Empty<int>();

    internal static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        } : null;

    /// <summary>Поставленные варды (обзорные + сторожевые); null — в ответе нет данных (матч не разобран).</summary>
    internal static int? WardsPlaced(JsonElement p)
    {
        int? obs = Int(p, "obs_placed"), sen = Int(p, "sen_placed");
        return obs == null && sen == null ? null : (obs ?? 0) + (sen ?? 0);
    }

    internal static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt32(out var i) => i,
            JsonValueKind.Number => (int)v.GetDouble(),
            JsonValueKind.String when int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) => s,
            _ => null
        } : null;

    internal static long? Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt64(out var i) => i,
            JsonValueKind.String when long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) => s,
            _ => null
        } : null;

    internal static double? Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) => s,
            _ => null
        } : null;
}

/// <summary>Нормы таймингов: медианное время покупки предмета на герое по OpenDota (scenarios/itemTimings). Кэш на неделю.</summary>
public sealed class ItemTimingNormCache
{
    private readonly string _path;
    private readonly object _sync = new();
    private Dictionary<string, NormEntry> _norms = new(StringComparer.OrdinalIgnoreCase);

    public ItemTimingNormCache(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path))
                _norms = new Dictionary<string, NormEntry>(
                    JsonSerializer.Deserialize<Dictionary<string, NormEntry>>(File.ReadAllText(path)) ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) { Log.Warn("Кэш таймингов предметов повреждён: " + ex.Message); }
    }

    private static string Key(int heroId, string itemKey) => heroId + ":" + itemKey;

    /// <summary>Норма (сек) или null; stale = true, если её пора обновить.</summary>
    public int? Get(int heroId, string itemKey, out bool stale)
    {
        lock (_sync)
        {
            if (_norms.TryGetValue(Key(heroId, itemKey), out var n))
            {
                stale = DateTime.UtcNow - n.FetchedUtc > TimeSpan.FromDays(7);
                return n.Seconds;
            }
        }
        stale = true;
        return null;
    }

    public void Set(int heroId, string itemKey, int? seconds)
    {
        lock (_sync)
        {
            _norms[Key(heroId, itemKey)] = new NormEntry { Seconds = seconds, FetchedUtc = DateTime.UtcNow };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, JsonSerializer.Serialize(_norms));
            }
            catch (Exception ex) { Log.Warn("Не удалось сохранить тайминги предметов: " + ex.Message); }
        }
    }

    /// <summary>Взвешенная медиана по корзинам времени из ответа scenarios/itemTimings.</summary>
    public static int? Median(IEnumerable<(int Time, int Games)> buckets)
    {
        var list = buckets.Where(b => b.Games > 0 && b.Time > 0).OrderBy(b => b.Time).ToList();
        long total = list.Sum(b => (long)b.Games);
        if (total < 50) return null; // слишком мало данных — нормы нет
        long acc = 0;
        foreach (var b in list)
        {
            acc += b.Games;
            if (acc * 2 >= total) return b.Time;
        }
        return null;
    }

    public sealed class NormEntry
    {
        public int? Seconds { get; set; }
        public DateTime FetchedUtc { get; set; }
    }
}
