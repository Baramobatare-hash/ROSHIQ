using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>
/// 0.21: короткая карточка после смерти — «почему умер», пока ждёшь возрождения (как сводка смерти у Dota Plus).
/// Только то, что честно известно из GSI: время, место, золото при себе, ТП, выкуп. Источников урона GSI не даёт —
/// их не придумываем. Один совет — самый весомый из найденных.
/// </summary>
public static class DeathCard
{
    public const int GoldWarn = CoachThresholds.GoldAtRiskWarn;
    /// <summary>С такого золота при себе совет про золото важнее совета про ТП.</summary>
    public const int GoldFirst = CoachThresholds.GoldAtRiskHigh;
    public const int BuybackFromSec = CoachThresholds.BuybackFromSeconds;

    /// <summary>Строка фактов и, если есть, один совет. earlier — смерти этого матча до этой.</summary>
    /// <param name="position">Роль игрока: саппортам совет про выкуп не даём. Null — роль неизвестна (как у кора).</param>
    public static (Insight Facts, Insight? Tip) Build(DeathEvent d, IReadOnlyList<DeathEvent> earlier, string? team, Position? position = null)
    {
        var ru = new List<string> { GameTimers.Clock(d.Clock) };
        var en = new List<string> { GameTimers.Clock(d.Clock) };
        MapZone? zone = Zone(d, team);
        if (zone is MapZone z) { var n = MapZones.Name(z); ru.Add(n.Ru); en.Add(n.En); }
        if (d.GoldAtRisk > 0) { ru.Add($"{d.GoldAtRisk} золота при себе"); en.Add($"{d.GoldAtRisk} gold on hand"); }
        ru.Add(d.HadTeleport ? "ТП был" : "без ТП");
        en.Add(d.HadTeleport ? "had a TP" : "no TP");
        if (d.Clock >= BuybackFromSec && d.BuybackReady is bool bb)
        {
            ru.Add(bb ? "выкуп доступен" : "на выкуп не хватает");
            en.Add(bb ? "buyback ready" : "can't afford buyback");
        }
        var facts = new Insight("death_card", 0, string.Join(" · ", ru), string.Join(" · ", en));
        return (facts, Tip(d, earlier, team, zone, position));
    }

    private static Insight? Tip(DeathEvent d, IReadOnlyList<DeathEvent> earlier, string? team, MapZone? zone, Position? position)
    {
        if (zone is MapZone z && z is not MapZone.OwnBase)
        {
            int same = earlier.Count(e => Zone(e, team) == z) + 1;
            if (same >= 3)
            {
                var n = MapZones.Name(z);
                return new Insight("death_zone", 3,
                    $"Уже {same}-я смерть здесь ({n.Ru}). Сюда лучше заходить с союзниками или после варда — сначала посмотрите на мини-карту, сколько врагов не видно.",
                    $"Death #{same} in this area ({n.En}). Come here with allies or after a ward — first check the minimap for how many enemies are missing.");
            }
        }
        var gold = new Insight("death_gold", 2,
            $"При себе было {d.GoldAtRisk} золота — часть потеряна. Купите предмет или компонент прямо сейчас, пока ждёте; в следующий раз тратьте золото до драки.",
            $"You carried {d.GoldAtRisk} gold — part of it was lost. Buy an item or component now while you wait; next time spend before the fight.");
        // много золота при себе — совет про золото важнее совета про ТП
        if (d.GoldAtRisk >= GoldFirst) return gold;
        if (!d.HadTeleport && d.Clock >= CoachThresholds.NoTpAfterSeconds)
            return new Insight("death_no_tp", 2,
                "Купите ТП, пока ждёте: после возрождения проверьте, что он в инвентаре, а не в тайнике, — и сразу телепортируйтесь на драку или к вышке.",
                "Buy a TP while you wait: after respawn make sure it's in your inventory, not the stash, and teleport straight to the fight or tower.");
        if (d.GoldAtRisk >= GoldWarn) return gold;
        // выкуп — забота коров; саппортам его не навязываем
        if (d.Clock >= BuybackFromSec && d.BuybackReady == false && position is not (Position.SoftSupport or Position.HardSupport))
            return new Insight("death_buyback", 1,
                "Выкуп был недоступен (перезарядка или не хватало золота). После 30:00 смерть стоит дорого — по возможности держите запас на выкуп.",
                "Buyback was unavailable (cooldown or not enough gold). After 30:00 deaths are costly — keep a reserve when you can.");
        return null;
    }

    private static MapZone? Zone(DeathEvent d, string? team)
    {
        if (d.X is not int x || d.Y is not int y) return null;
        var (px, py) = MapZones.FromWorld(x, y);
        return MapZones.Classify(px, py, !string.Equals(team, "dire", StringComparison.OrdinalIgnoreCase));
    }
}
