using System.Globalization;
using System.Reflection;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;

namespace Roshiq.Data;

/// <param name="EnemyRu">Подпись «для врагов» (traits.txt, 4-я колонка): продолжение фразы «Берите, если у врагов есть …». Null — нет.</param>
/// <param name="HeroRu">Подпись «про героя» (6-я колонка): продолжение фразы «подходит герою, …». Null — нет.</param>
public sealed record TraitInfo(string Key, string Ru, string En, string? EnemyRu = null, string? EnemyEn = null,
    string? HeroRu = null, string? HeroEn = null)
{
    public string Text(Language lang) => lang == Language.Russian ? Ru : En;

    /// <summary>Подпись для врагов; если колонок нет (старый формат файла) — краткая подпись.</summary>
    public string EnemyText(Language lang) => (lang == Language.Russian ? EnemyRu : EnemyEn) ?? Text(lang);

    /// <summary>Подпись про своего героя или null, если её нет.</summary>
    public string? HeroText(Language lang) => lang == Language.Russian ? HeroRu : HeroEn;
}

/// <summary>Правило: признак у героя-источника + признак у кандидата = бонус с объяснением.</summary>
public sealed record PairRule(string SourceTrait, string CandidateTrait, double Weight, string Ru, string En);

public sealed record GapRule(string Trait, double Weight, string Ru, string En);

/// <summary>Периодическое событие матча по игровым часам (руны, лотосы и т.п.).</summary>
/// <summary>Совет на линию против героя с признаком Trait.</summary>
public sealed record LaneTip(string Trait, string Ru, string En);

/// <summary>
/// Итог линии героя против конкретного соперника по данным STRATZ (lane_matchups.txt, рейтинговые матчи за неделю):
/// сколько линий выиграно, сыграно вничью и проиграно, из них «всухую» (большой разрыв к 10-й минуте).
/// </summary>
public sealed record LaneMatchup(int Matches, int Wins, int Draws, int Losses, int StompWins, int StompLosses)
{
    public double WinRate => Matches == 0 ? 0 : (double)Wins / Matches;
    public double LossRate => Matches == 0 ? 0 : (double)Losses / Matches;
    public double StompLossRate => Matches == 0 ? 0 : (double)StompLosses / Matches;
    /// <summary>Перекос линии: выигрыши минус проигрыши, доля от всех линий (−1…1).</summary>
    public double Edge => Matches == 0 ? 0 : (double)(Wins - Losses) / Matches;
}

public sealed record TimerRule(string Key, string Ru, string En, int FirstSec, int IntervalSec, int? LastSec, int LeadSec,
    IReadOnlyList<Position>? Positions = null)
{
    public string Name(Language lang) => lang == Language.Russian ? Ru : En;
    /// <summary>Событие актуально для позиции (пустой список — для всех).</summary>
    public bool AppliesTo(Position position) => Positions == null || Positions.Count == 0 || Positions.Contains(position);
}

/// <param name="Stage">Стадия игры, когда совет уместен: lane (до 10:00), mid (10:00–30:00), late (после 30:00) или any.</param>
public sealed record RoleTip(Position Position, string Category, string Ru, string En, string Stage = "any")
{
    public const string AnyStage = "any";
    public static readonly IReadOnlySet<string> Stages = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lane", "mid", "late", "any" };

    public string Text(Language lang) => lang == Language.Russian ? Ru : En;
}

/// <summary>
/// Локальная офлайн-база: герои, предметы, правила драфта, веса ролей и справочные сборки.
/// Источник — встроенные текстовые файлы; любой файл можно переопределить,
/// положив одноимённый в %AppData%\Roshiq\data.
/// </summary>
public sealed class GameDatabase
{
    private readonly Dictionary<string, Hero> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Hero> _byId = new();
    private readonly Dictionary<string, Item> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TraitInfo> _traits = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Position, Dictionary<string, double>> _roleWeights = new();
    private readonly Dictionary<string, Dictionary<string, double>> _affinity = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Hero, Position Pos, BuildPhase Phase), IReadOnlyList<string>> _curated = new();

    public IReadOnlyList<Hero> Heroes { get; private set; } = Array.Empty<Hero>();
    public IReadOnlyList<Item> Items { get; private set; } = Array.Empty<Item>();
    public IReadOnlyList<PairRule> CounterRules { get; private set; } = Array.Empty<PairRule>();
    public IReadOnlyList<PairRule> SynergyRules { get; private set; } = Array.Empty<PairRule>();
    public IReadOnlyList<GapRule> GapRules { get; private set; } = Array.Empty<GapRule>();
    public IReadOnlyList<RoleTip> RoleTips { get; private set; } = Array.Empty<RoleTip>();
    public IReadOnlyList<TimerRule> Timers { get; private set; } = Array.Empty<TimerRule>();
    /// <summary>0.25: мета по позициям (hero_meta.txt, STRATZ): матчи и победы героя на позиции в группе рангов.</summary>
    public IReadOnlyList<HeroMetaRow> Meta { get; private set; } = Array.Empty<HeroMetaRow>();
    private readonly Dictionary<(int, int), LaneMatchup> _laneMatchups = new();
    /// <summary>Сколько пар героев есть в lane_matchups.txt.</summary>
    public int LaneMatchupCount => _laneMatchups.Count;

    /// <summary>Итог линии героя heroId против соперника opponentId (STRATZ), null — данных нет.</summary>
    public LaneMatchup? LaneVs(int heroId, int opponentId) =>
        _laneMatchups.TryGetValue((heroId, opponentId), out var m) ? m : null;

    /// <summary>Советы на линию по признакам соперника (lane_tips.txt), в порядке важности.</summary>
    public IReadOnlyList<LaneTip> LaneTips { get; private set; } = Array.Empty<LaneTip>();
    public IReadOnlyDictionary<string, string> VersionInfo { get; private set; } = new Dictionary<string, string>();
    /// <summary>Предупреждения валидации (неизвестные признаки, предметы и т.п.).</summary>
    public IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();
    /// <summary>Какие файлы взяты из пользовательской папки переопределений.</summary>
    public IReadOnlyList<string> OverriddenFiles { get; private set; } = Array.Empty<string>();

    public string DataVersion => VersionInfo.TryGetValue("dataVersion", out var v) ? v : "?";
    public string PatchBaseline => VersionInfo.TryGetValue("patchBaseline", out var v) ? v : "?";

    /// <summary>
    /// 0.36: выключатели советов без выпуска программы. Строка tipsOff=kind1, kind2:key в data_version.txt
    /// (приезжает с обновлением данных). Совет молчит, если в списке его вид, ключ или часть ключа до ':'.
    /// </summary>
    public IReadOnlySet<string> TipsOff { get; private set; } = new HashSet<string>();

    /// <summary>Выключен ли совет данного вида/ключа через tipsOff.</summary>
    public bool IsTipOff(string? kind, string? key = null) => IsTipOff(TipsOff, kind, key);

    public static bool IsTipOff(IReadOnlySet<string> off, string? kind, string? key = null)
    {
        if (off.Count == 0) return false;
        if (!string.IsNullOrEmpty(kind) && off.Contains(kind)) return true;
        if (string.IsNullOrEmpty(key)) return false;
        if (off.Contains(key)) return true;
        var colon = key.IndexOf(':');
        return colon > 0 && off.Contains(key[..colon]);
    }

    public static HashSet<string> ParseTipsOff(string? value)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(value)) return set;
        foreach (var part in value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            set.Add(part.Trim());
        return set;
    }

    private GameDatabase() { }

    /// <summary>
    /// Загрузить данные. Порядок: ваши правки (overrideDirectory) → обновление данных с GitHub (remoteDirectory) → встроенные.
    /// </summary>
    public static GameDatabase Load(string? overrideDirectory = null, string? remoteDirectory = null)
    {
        var db = new GameDatabase();
        var source = new DataSource(overrideDirectory, remoteDirectory);
        db.LoadAll(source);
        db.OverriddenFiles = source.Overridden;
        db.RemoteFiles = source.Remote;
        return db;
    }

    /// <summary>Файлы данных, взятые из обновления с GitHub.</summary>
    public IReadOnlyList<string> RemoteFiles { get; private set; } = Array.Empty<string>();


    /// <summary>Имена всех встроенных файлов данных (heroes.txt, items.txt…).</summary>
    public static IReadOnlyList<string> ResourceFiles =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(n => n.StartsWith("Roshiq.Data.", StringComparison.Ordinal) && n.EndsWith(".txt", StringComparison.Ordinal))
            .Select(n => n["Roshiq.Data.".Length..]).OrderBy(n => n, StringComparer.Ordinal).ToList();

    public Hero? FindHero(string? keyOrName)
    {
        if (string.IsNullOrWhiteSpace(keyOrName)) return null;
        var k = keyOrName.Trim();
        if (k.StartsWith("npc_dota_hero_", StringComparison.OrdinalIgnoreCase)) k = k["npc_dota_hero_".Length..];
        if (_byKey.TryGetValue(k, out var h)) return h;
        return Heroes.FirstOrDefault(x =>
            string.Equals(x.Name, k, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.NameRu, k, StringComparison.OrdinalIgnoreCase));
    }

    public Hero? FindHero(int id) => _byId.TryGetValue(id, out var h) ? h : null;

    public Item? FindItem(string? key) =>
        key != null && _items.TryGetValue(key, out var i) ? i : null;

    public TraitInfo? Trait(string key) => _traits.TryGetValue(key, out var t) ? t : null;

    public string TraitText(string key, Language lang) => Trait(key)?.Text(lang) ?? key;

    /// <summary>Подпись признака у врагов («герои, бьющие с руки»); без колонки в traits.txt — краткая подпись.</summary>
    public string TraitEnemyText(string key, Language lang) => Trait(key)?.EnemyText(lang) ?? key;

    /// <summary>Подпись признака своего героя («который бьёт с руки») или null, если в traits.txt её нет.</summary>
    public string? TraitHeroText(string key, Language lang) => Trait(key)?.HeroText(lang);

    public IEnumerable<TraitInfo> AllTraits => _traits.Values;

    /// <summary>Поиск по англ./рус. имени и признакам, фильтр по позиции и атрибуту.</summary>
    public IEnumerable<Hero> Search(string? text, Position? position = null, PrimaryAttribute? attribute = null)
    {
        var q = text?.Trim() ?? "";
        return Heroes.Where(h =>
                (position == null || h.PlaysPosition(position.Value)) &&
                (attribute == null || h.Attribute == attribute.Value) &&
                (q.Length == 0 ||
                 h.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                 h.NameRu.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                 h.Key.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                 h.Traits.Any(t => (Trait(t)?.Ru ?? t).Contains(q, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase);
    }

    public double RoleWeight(Position position, string tag) =>
        _roleWeights.TryGetValue(position, out var m) && m.TryGetValue(tag, out var w) ? w : 0;

    public double Affinity(string heroTrait, string tag) =>
        _affinity.TryGetValue(heroTrait, out var m) && m.TryGetValue(tag, out var w) ? w : 0;

    public IReadOnlyList<string>? CuratedBuild(Hero hero, Position position, BuildPhase phase) =>
        _curated.TryGetValue((hero.Key.ToLowerInvariant(), position, phase), out var list) ? list : null;

    public bool HasCuratedBuild(Hero hero, Position position) =>
        _curated.Keys.Any(k => k.Hero == hero.Key.ToLowerInvariant() && k.Pos == position);

    /// <summary>
    /// Позиция, чью базовую сборку показывать: сама позиция, если сборка для неё есть; иначе ближайшая из той же группы
    /// (керри/мид/оффлейн или саппорты). Сборку кора саппорту и наоборот не подставляем — тогда null.
    /// </summary>
    public Position? CuratedPosition(Hero hero, Position position)
    {
        if (HasCuratedBuild(hero, position)) return position;
        static bool Core(Position p) => (int)p <= 3;
        var key = hero.Key.ToLowerInvariant();
        var same = _curated.Keys.Where(k => k.Hero == key && Core(k.Pos) == Core(position)).Select(k => k.Pos).Distinct()
            .OrderBy(p => Math.Abs((int)p - (int)position)).ThenBy(p => (int)p).ToList();
        return same.Count > 0 ? same[0] : null;
    }

    // ---------------- загрузка ----------------

    private void LoadAll(DataSource src)
    {
        var warnings = new List<string>();

        // необязательные колонки: 4–5 — подпись для врагов, 6–7 — про своего героя; в старом формате их нет
        static string? Col(string[] f, int i) => f.Length > i && f[i].Length > 0 ? f[i] : null;
        foreach (var f in src.Rows("traits.txt", 3))
            _traits[f[0]] = new TraitInfo(f[0], f[1], f[2], Col(f, 3), Col(f, 4), Col(f, 5), Col(f, 6));

        var heroes = new List<Hero>();
        foreach (var f in src.Rows("heroes.txt", 7))
        {
            if (!int.TryParse(f[0], out var id)) { warnings.Add($"heroes.txt: неверный id '{f[0]}'"); continue; }
            var positions = ParsePositions(f[5]);
            var traits = SplitList(f[6]);
            foreach (var t in traits.Where(t => !_traits.ContainsKey(t)))
                warnings.Add($"heroes.txt: {f[1]} — неизвестный признак '{t}'");
            var hero = new Hero(id, f[1], f[2], f[3], ParseAttribute(f[4]), positions, traits);
            if (_byKey.ContainsKey(hero.Key) || _byId.ContainsKey(id)) { warnings.Add($"heroes.txt: дубликат {hero.Key}"); continue; }
            heroes.Add(hero);
            _byKey[hero.Key] = hero;
            _byId[id] = hero;
        }
        Heroes = heroes;

        var items = new List<Item>();
        foreach (var f in src.Rows("items.txt", 11))
        {
            if (!TryParsePhase(f[3], out var phase)) { warnings.Add($"items.txt: {f[0]} — неизвестная фаза '{f[3]}'"); continue; }
            var req = SplitList(f[8]);
            var item = new Item
            {
                Key = f[0],
                Name = f[1],
                NameRu = f[2],
                Phase = phase,
                Group = f[4] == "-" ? null : f[4],
                Positions = f[5] == "*" ? Array.Empty<Position>() : ParsePositions(f[5]),
                Provides = new HashSet<string>(SplitList(f[6]), StringComparer.OrdinalIgnoreCase),
                Counters = new HashSet<string>(SplitList(f[7]), StringComparer.OrdinalIgnoreCase),
                Requires = req.Where(r => !r.StartsWith('!')).ToArray(),
                Excludes = req.Where(r => r.StartsWith('!')).Select(r => r[1..]).ToArray(),
                PurposeRu = f[9],
                PurposeEn = f[10]
            };
            foreach (var t in item.Counters.Concat(item.Requires).Concat(item.Excludes).Where(t => !_traits.ContainsKey(t)))
                warnings.Add($"items.txt: {item.Key} — неизвестный признак '{t}'");
            if (_items.ContainsKey(item.Key)) { warnings.Add($"items.txt: дубликат {item.Key}"); continue; }
            items.Add(item);
            _items[item.Key] = item;
        }
        Items = items;

        CounterRules = LoadPairRules(src, "counter_rules.txt", warnings);
        SynergyRules = LoadPairRules(src, "synergy_rules.txt", warnings);

        GapRules = src.Rows("gap_rules.txt", 4)
            .Select(f => new GapRule(f[0], ParseDouble(f[1]), f[2], f[3]))
            .ToArray();

        foreach (var f in src.Rows("role_item_weights.txt", 3))
        {
            if (!TryParsePosition(f[0], out var p)) continue;
            if (!_roleWeights.TryGetValue(p, out var m)) _roleWeights[p] = m = new(StringComparer.OrdinalIgnoreCase);
            m[f[1]] = ParseDouble(f[2]);
        }

        foreach (var f in src.Rows("hero_item_affinity.txt", 3))
        {
            if (!_affinity.TryGetValue(f[0], out var m)) _affinity[f[0]] = m = new(StringComparer.OrdinalIgnoreCase);
            m[f[1]] = ParseDouble(f[2]);
        }

        // новый формат: позиция|категория|стадия|RU|EN; старый (без стадии): позиция|категория|RU|EN — стадия any
        RoleTips = src.Rows("role_tips.txt", 4)
            .Where(f => TryParsePosition(f[0], out _))
            .Select(f =>
            {
                TryParsePosition(f[0], out var p);
                return f.Length >= 5 && RoleTip.Stages.Contains(f[2])
                    ? new RoleTip(p, f[1], f[3], f[4], f[2].ToLowerInvariant())
                    : new RoleTip(p, f[1], f[2], f[3]);
            })
            .ToArray();

        foreach (var f in src.Rows("hero_builds.txt", 4))
        {
            if (!_byKey.ContainsKey(f[0])) { warnings.Add($"hero_builds.txt: неизвестный герой '{f[0]}'"); continue; }
            if (!TryParsePosition(f[1], out var p) || !TryParsePhase(f[2], out var phase)) { warnings.Add($"hero_builds.txt: неверная строка для {f[0]}"); continue; }
            var list = SplitList(f[3]);
            foreach (var key in list.Where(k => !_items.ContainsKey(k)))
                warnings.Add($"hero_builds.txt: {f[0]} — неизвестный предмет '{key}'");
            _curated[(f[0].ToLowerInvariant(), p, phase)] = list.Where(_items.ContainsKey).ToArray();
        }

        var meta = new List<HeroMetaRow>();
        foreach (var f in src.Rows("hero_meta.txt", 5))
        {
            if (!_byKey.ContainsKey(f[0]) || !TryParsePosition(f[1], out var mp) || !int.TryParse(f[3], out var mm) || !int.TryParse(f[4], out var mw)
                || mm <= 0 || mw < 0 || mw > mm || f[2] is not ("ALL" or "HG" or "CA" or "LA" or "DI"))
            { warnings.Add($"hero_meta.txt: неверная строка для {f[0]}"); continue; }
            meta.Add(new HeroMetaRow(_byKey[f[0]].Key, mp, f[2], mm, mw));
        }
        Meta = meta;

        _laneMatchups.Clear();
        foreach (var f in src.Rows("lane_matchups.txt", 8))
        {
            var n = new int[6];
            if (!_byKey.TryGetValue(f[0], out var h1) || !_byKey.TryGetValue(f[1], out var h2)
                || Enumerable.Range(0, 6).Any(i => !int.TryParse(f[2 + i], out n[i]) || n[i] < 0) || n[0] == 0 || n[1] + n[2] + n[3] > n[0])
            { warnings.Add($"lane_matchups.txt: неверная строка {f[0]}|{f[1]}"); continue; }
            _laneMatchups[(h1.Id, h2.Id)] = new LaneMatchup(n[0], n[1], n[2], n[3], n[4], n[5]);
        }

        var timers = new List<TimerRule>();
        foreach (var f in src.Rows("timers.txt", 7))
        {
            if (!int.TryParse(f[3], out var first) || !int.TryParse(f[4], out var interval) || !int.TryParse(f[6], out var lead)
                || first < -90 || interval < 0 || lead < 0)
            { warnings.Add($"timers.txt: неверная строка для {f[0]}"); continue; }
            int? last = f[5] == "-" ? null : int.TryParse(f[5], out var l) ? l : null;
            if (timers.Any(t => string.Equals(t.Key, f[0], StringComparison.OrdinalIgnoreCase))) { warnings.Add($"timers.txt: дубликат {f[0]}"); continue; }
            var timerPositions = f.Length > 7 && f[7].Length > 0 && f[7] != "*" ? ParsePositions(f[7]) : null;
            timers.Add(new TimerRule(f[0], f[1], f[2], first, interval, last, Math.Min(lead, 120), timerPositions));
        }
        Timers = timers;

        var laneTips = new List<LaneTip>();
        foreach (var f in src.Rows("lane_tips.txt", 3))
        {
            if (!_traits.ContainsKey(f[0])) { warnings.Add($"lane_tips.txt: неизвестный признак '{f[0]}'"); continue; }
            laneTips.Add(new LaneTip(f[0], f[1], f[2]));
        }
        LaneTips = laneTips;

        var version = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in src.Lines("data_version.txt"))
        {
            var idx = line.IndexOf('=');
            if (idx > 0) version[line[..idx].Trim()] = line[(idx + 1)..].Trim();
        }
        VersionInfo = version;
        TipsOff = ParseTipsOff(version.TryGetValue("tipsOff", out var off) ? off : null);
        if (TipsOff.Count > 0) Log.Info("Советы выключены данными (tipsOff): " + string.Join(", ", TipsOff));

        Warnings = warnings;
        foreach (var w in warnings) Log.Warn("DATA " + w);
        Log.Info($"База загружена: героев {Heroes.Count}, предметов {Items.Count}, правил контрпиков {CounterRules.Count}");
    }

    private IReadOnlyList<PairRule> LoadPairRules(DataSource src, string file, List<string> warnings)
    {
        var list = new List<PairRule>();
        foreach (var f in src.Rows(file, 5))
        {
            if (!_traits.ContainsKey(f[0]) || !_traits.ContainsKey(f[1]))
                warnings.Add($"{file}: неизвестный признак в правиле {f[0]}→{f[1]}");
            list.Add(new PairRule(f[0], f[1], ParseDouble(f[2]), f[3], f[4]));
        }
        return list;
    }

    private static string[] SplitList(string s) =>
        s == "-" || string.IsNullOrWhiteSpace(s)
            ? Array.Empty<string>()
            : s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Position[] ParsePositions(string s) =>
        SplitList(s).Select(x => TryParsePosition(x, out var p) ? (Position?)p : null)
            .Where(p => p != null).Select(p => p!.Value).ToArray();

    private static bool TryParsePosition(string s, out Position p)
    {
        p = Position.Carry;
        if (!int.TryParse(s.Trim(), out var n) || n < 1 || n > 5) return false;
        p = (Position)n;
        return true;
    }

    private static bool TryParsePhase(string s, out BuildPhase phase) =>
        Enum.TryParse(s.Trim(), ignoreCase: true, out phase);

    private static PrimaryAttribute ParseAttribute(string s) => s.Trim().ToUpperInvariant() switch
    {
        "S" => PrimaryAttribute.Strength,
        "A" => PrimaryAttribute.Agility,
        "I" => PrimaryAttribute.Intelligence,
        _ => PrimaryAttribute.Universal
    };

    private static double ParseDouble(string s) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    /// <summary>Чтение строк из встроенного ресурса или файла-переопределения.</summary>
    private sealed class DataSource
    {
        private readonly string? _dir;
        private readonly string? _remote;
        public List<string> Overridden { get; } = new();
        public List<string> Remote { get; } = new();

        public DataSource(string? dir, string? remote = null) { _dir = dir; _remote = remote; }

        public IEnumerable<string> Lines(string file)
        {
            string text;
            var overridePath = _dir == null ? null : Path.Combine(_dir, file);
            var remotePath = _remote == null ? null : Path.Combine(_remote, file);
            if (overridePath != null && File.Exists(overridePath))
            {
                text = File.ReadAllText(overridePath);
                Overridden.Add(file);
            }
            else if (remotePath != null && File.Exists(remotePath))
            {
                text = File.ReadAllText(remotePath);
                Remote.Add(file);
            }
            else
            {
                var asm = Assembly.GetExecutingAssembly();
                using var stream = asm.GetManifestResourceStream("Roshiq.Data." + file)
                    ?? throw new InvalidOperationException("Встроенный ресурс не найден: " + file);
                using var reader = new StreamReader(stream);
                text = reader.ReadToEnd();
            }
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r').Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                yield return line;
            }
        }

        public IEnumerable<string[]> Rows(string file, int columns)
        {
            foreach (var line in Lines(file))
            {
                var parts = line.Split('|');
                if (parts.Length < columns)
                {
                    Log.Warn($"DATA {file}: пропущена строка (ожидалось {columns} полей): {line}");
                    continue;
                }
                for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
                yield return parts;
            }
        }
    }
}

/// <summary>0.25: строка hero_meta.txt — герой на позиции в группе рангов STRATZ (HG, CA, LA, DI или ALL).</summary>
public sealed record HeroMetaRow(string HeroKey, Position Position, string Bracket, int Matches, int Wins);
