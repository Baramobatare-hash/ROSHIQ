namespace Roshiq.Recommendations;

/// <summary>
/// Что игрок уже покупал в текущем матче. Советы по предметам смотрят сюда, а не только в инвентарь:
/// проданный, потраченный (расходники) или собранный в более дорогой предмет второй раз не советуется.
/// Предметы на складе тоже считаются купленными — их просто ещё не принёс курьер.
/// </summary>
public sealed class ItemLedger
{
    private readonly object _sync = new();
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Предметы, которые игрок сам пропустил клавишей или кнопкой (по порядку — для отмены).</summary>
    private readonly List<string> _skipped = new();
    private string? _matchId;
    private readonly string? _path;

    /// <param name="path">Файл, где учёт переживает перезапуск ROSHIQ посреди матча; null — только в памяти.</param>
    public ItemLedger(string? path = null)
    {
        _path = path;
        if (path == null) return;
        try
        {
            if (!File.Exists(path)) return;
            var saved = System.Text.Json.JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
            if (saved?.MatchId is { Length: > 0 } id && saved.Items != null)
            {
                _matchId = id;
                foreach (var k in saved.Items) _seen.Add(k);
                if (saved.Skipped != null) _skipped.AddRange(saved.Skipped);
            }
        }
        catch { /* повреждённый файл — начинаем с пустого учёта */ }
    }

    private sealed class Saved
    {
        public string? MatchId { get; set; }
        public List<string>? Items { get; set; }
        public List<string>? Skipped { get; set; }
    }

    private void Save()
    {
        if (_path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var data = new Saved { MatchId = _matchId, Items = _seen.OrderBy(k => k, StringComparer.Ordinal).ToList(), Skipped = _skipped.ToList() };
            File.WriteAllText(_path, System.Text.Json.JsonSerializer.Serialize(data));
        }
        catch { /* учёт в памяти продолжает работать */ }
    }

    /// <summary>Учесть снимок игры: все слоты (инвентарь, рюкзак, склад, телепорт, нейтральный), шард и Аганим.</summary>
    public void Observe(string? matchId, IEnumerable<string>? items, bool hasShard = false, bool hasScepter = false)
    {
        lock (_sync)
        {
            bool changed = false;
            if (matchId != null && !string.Equals(matchId, _matchId, StringComparison.Ordinal))
            {
                _matchId = matchId;
                _seen.Clear();
                _skipped.Clear();
                changed = true;
            }
            if (items != null)
                foreach (var key in items)
                    if (!string.IsNullOrEmpty(key) && key != "empty") changed |= _seen.Add(key);
            if (hasShard) changed |= _seen.Add("item_aghanims_shard");
            if (hasScepter) changed |= _seen.Add("item_ultimate_scepter");
            if (changed) Save();
        }
    }

    public void Reset()
    {
        lock (_sync) { _seen.Clear(); _skipped.Clear(); _matchId = null; Save(); }
    }

    /// <summary>Игрок пропустил предмет сборки — до конца матча он не советуется.</summary>
    public void Skip(string itemKey)
    {
        if (string.IsNullOrEmpty(itemKey)) return;
        lock (_sync)
        {
            if (_skipped.Contains(itemKey, StringComparer.OrdinalIgnoreCase)) return;
            _skipped.Add(itemKey);
            Save();
        }
    }

    /// <summary>Вернуть последний пропущенный предмет; null — пропусков нет.</summary>
    public string? UndoSkip()
    {
        lock (_sync)
        {
            if (_skipped.Count == 0) return null;
            var key = _skipped[^1];
            _skipped.RemoveAt(_skipped.Count - 1);
            Save();
            return key;
        }
    }

    public IReadOnlyList<string> Skipped { get { lock (_sync) return _skipped.ToList(); } }

    /// <summary>Сколько разных предметов замечено за матч (для журнала и тестов).</summary>
    public int Count { get { lock (_sync) return _seen.Count; } }

    /// <summary>
    /// Предметы, которые уже не нужно советовать: всё, что было куплено за матч, плюс компоненты собранного
    /// (есть Arcane Boots — значит, сапоги уже были; есть Kaya and Yasha — значит, и Kaya).
    /// </summary>
    public IReadOnlyCollection<string> Covered(Func<string, IReadOnlyList<string>?>? components = null)
    {
        HashSet<string> result;
        List<string> skipped;
        lock (_sync) { result = new HashSet<string>(_seen, StringComparer.OrdinalIgnoreCase); skipped = _skipped.ToList(); }
        Expand(result, components);
        // пропущенное игроком закрывает только сам предмет: его компоненты всё ещё могут быть нужны
        foreach (var k in skipped) result.Add(k);
        return result;
    }

    private static void Expand(HashSet<string> result, Func<string, IReadOnlyList<string>?>? components)
    {
        if (components == null) return;
        var queue = new Queue<string>(result);
        int guard = 0;
        while (queue.Count > 0 && guard++ < 2000)
        {
            var key = queue.Dequeue();
            if (components(key) is not { } parts) continue;
            foreach (var part in parts)
                if (result.Add(part)) queue.Enqueue(part);
        }
        // уровни одного предмета: Dagon 3 включает Dagon, Travel Boots 2 — Travel Boots
        foreach (var key in result.ToArray())
        {
            var cut = key.LastIndexOf('_');
            if (cut > 0 && int.TryParse(key[(cut + 1)..], out var level) && level > 1)
            {
                var baseKey = key[..cut];
                result.Add(baseKey);
                for (int i = 2; i < level; i++) result.Add(baseKey + "_" + i);
            }
        }
    }
}
