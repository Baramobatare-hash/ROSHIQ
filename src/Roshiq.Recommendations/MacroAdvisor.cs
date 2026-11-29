using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>Короткий совет «что делать сейчас» (0.23.1).</summary>
public sealed record MacroTip(string Key, string Ru, string En)
{
    public string Text(Language lang) => lang == Language.English ? En : Ru;
}

/// <summary>
/// 0.23.1: подсказки по макроигре из того, что Dota честно отдаёт через GSI: счёт убийств сторон, время, день и ночь.
/// Не видим врагов на карте и их вышки — поэтому советуем по факту исхода драки, а не «где стоит враг».
/// </summary>
public sealed class MacroAdvisor
{
    /// <summary>Окно, в котором смотрим исход драки.</summary>
    public const int FightWindowSec = 25;
    /// <summary>Сколько убийств в окне делает «выигранную драку».</summary>
    public const int FightKills = 3;
    public const int CooldownSec = 75;

    private readonly Queue<(int Clock, int Ours, int Theirs)> _scores = new();
    private int _lastTipClock = -100_000;
    private int _lastNightTip = -100_000;
    private bool? _wasDay;

    private static string Kills(int n) => n + " " + Ru(n, "убийство", "убийства", "убийств");
    private static string Deaths(int n) => n + " " + Ru(n, "смерть", "смерти", "смертей");

    /// <summary>Склонение по числу: 1 убийство, 3 убийства, 5 убийств.</summary>
    private static string Ru(int n, string one, string few, string many)
    {
        int m100 = Math.Abs(n) % 100, m10 = m100 % 10;
        if (m100 is >= 11 and <= 14) return many;
        return m10 switch { 1 => one, >= 2 and <= 4 => few, _ => many };
    }

    public void Reset()
    {
        _scores.Clear();
        _lastTipClock = -100_000;
        _lastNightTip = -100_000;
        _wasDay = null;
    }

    /// <param name="ours">Убийства вашей стороны (radiant_score или dire_score).</param>
    public MacroTip? Observe(int clock, int? ours, int? theirs, bool? daytime, bool heroAlive)
    {
        MacroTip? tip = null;
        if (ours is int o && theirs is int t)
        {
            // новый матч или перемотка: счёт или время ушли назад
            if (_scores.Count > 0 && (clock < _scores.Last().Clock || o < _scores.Last().Ours || t < _scores.Last().Theirs)) Reset();
            _scores.Enqueue((clock, o, t));
            while (_scores.Count > 0 && _scores.Peek().Clock < clock - FightWindowSec) _scores.Dequeue();
            var first = _scores.Peek();
            int gained = o - first.Ours, lost = t - first.Theirs;
            if (clock - _lastTipClock >= CooldownSec)
            {
                if (gained >= FightKills && lost <= 1)
                    tip = clock >= 15 * 60
                        ? new MacroTip("won_fight", $"За 25 с: {Kills(gained)} у вашей команды, {lost} у врагов — у них меньше героев на карте. "
                                + "Пока они возрождаются, можно взять вышку, а если союзники рядом и живы — и Рошана.",
                            $"Last 25 s: your team got {gained} kill{(gained == 1 ? "" : "s")}, the enemy {lost} — they have fewer heroes up. "
                                + "While they respawn you can take a tower, and Roshan if your allies are near and alive.")
                        : new MacroTip("won_fight", $"За 25 с: {Kills(gained)} у вашей команды, {lost} у врагов. "
                                + "Пока они возрождаются, можно забрать ближайшую вышку — если вы рядом и здоровы.",
                            $"Last 25 s: your team got {gained} kill{(gained == 1 ? "" : "s")}, the enemy {lost}. "
                                + "While they respawn you can take the nearest tower — if you're close and healthy.");
                else if (lost >= FightKills && gained <= 1)
                    tip = new MacroTip("lost_fight", heroAlive
                            ? $"За 25 с: {Deaths(lost)} у вашей команды, {gained} у врагов — сейчас их больше на карте. "
                                + "Безопаснее держаться у своих вышек, пока союзники не возродятся."
                            : $"За 25 с: {Deaths(lost)} у вашей команды, {gained} у врагов. "
                                + "Лучше после возрождения не ходить в одиночку — дождитесь союзников.",
                        heroAlive
                            ? $"Last 25 s: your team lost {lost} hero{(lost == 1 ? "" : "es")}, the enemy {gained} — they outnumber you now. "
                                + "It's safer to stay near your towers until allies respawn."
                            : $"Last 25 s: your team lost {lost} hero{(lost == 1 ? "" : "es")}, the enemy {gained}. "
                                + "After respawning it's better not to go alone — wait for your allies.");
                if (tip != null) { _lastTipClock = clock; _scores.Clear(); _scores.Enqueue((clock, o, t)); }
            }
        }

        // ночь: напоминаем не чаще раза в 10 минут, с 5:00
        if (tip == null && daytime is bool day)
        {
            if (_wasDay == true && !day && clock >= 5 * 60 && clock - _lastNightTip >= 600 && clock - _lastTipClock >= CooldownSec)
            {
                tip = new MacroTip("night", "Ночь: обзор у всех меньше. Подойти незаметно проще — но и врагов видно хуже, в чужом лесу осторожнее.",
                    "Night: everyone sees less. Sneaking up is easier — but so is being caught, careful in the enemy jungle.");
                _lastNightTip = clock;
                _lastTipClock = clock;
            }
            _wasDay = day;
        }
        return tip;
    }
}
