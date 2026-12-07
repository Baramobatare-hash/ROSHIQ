using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

// =====================================================================================
// Цель на игру — по ходу матча: как идут дела прямо сейчас
// =====================================================================================

/// <summary>Состояние цели по ходу матча.</summary>
public enum GoalLiveState
{
    /// <summary>Всё идёт по плану (или выполнять пока нечего).</summary>
    OnTrack,
    /// <summary>Цель под угрозой прямо сейчас: ещё можно спасти.</summary>
    AtRisk,
    /// <summary>В этом матче цель уже не выполнить.</summary>
    Failed,
    /// <summary>Цель уже выполнена и дальше не испортится.</summary>
    Achieved
}

/// <summary>Что сейчас происходит в матче — из свежего GSI и счётчиков подсказок.</summary>
/// <param name="Clock">Игровые часы, секунды.</param>
/// <param name="GoldAtRisk">Ненадёжное золото при себе (или всё золото, если GSI не разделяет).</param>
/// <param name="LastHits">Добивания сейчас.</param>
/// <param name="Deaths">Смерти сейчас (из GSI — свежее записи матча).</param>
/// <param name="ActiveAlerts">Ключи <see cref="MatchAlerts"/>, условия которых выполняются прямо сейчас (нет ТП, вещи в тайнике…).</param>
/// <param name="AlertCounts">Сколько раз за матч сработали подсказки <see cref="MatchAlerts"/>.</param>
public sealed record GoalLiveInput(
    int Clock,
    int? GoldAtRisk = null,
    int? LastHits = null,
    int? Deaths = null,
    IReadOnlyCollection<string>? ActiveAlerts = null,
    IReadOnlyDictionary<string, int>? AlertCounts = null);

/// <summary>Короткая строка о ходе цели: «смертей 2 из 4», «нет ТП — купите свиток».</summary>
public sealed record GoalLiveStatus(GoalLiveState State, string Ru, string En)
{
    public string Text(Language lang) => lang == Language.English ? En : Ru;

    /// <summary>Значок для оверлея.</summary>
    public string Badge => State switch
    {
        GoalLiveState.Achieved => "✓",
        GoalLiveState.Failed => "×",
        GoalLiveState.AtRisk => "!",
        _ => ""
    };
}

/// <summary>
/// Ход цели по текущему матчу. Те же правила, что у <see cref="GoalEngine.Evaluate"/> после матча, но с учётом того,
/// что матч ещё идёт: «пока не нарушено» — это <see cref="GoalLiveState.OnTrack"/>, а не победа.
/// </summary>
public static class GoalLive
{
    /// <summary>До тайминга предмета осталось меньше — пора предупредить.</summary>
    public const int ItemWarnBeforeSec = 120;
    /// <summary>Добивания отстают от графика цели сильнее этой доли — предупредить.</summary>
    public const double LastHitsBehindShare = 0.85;
    /// <summary>Раньше этой минуты по добиваниям не судим: первые крипы только подходят.</summary>
    public const int LastHitsJudgeFromSec = 180;

    /// <summary>
    /// Состояние цели в текущем матче. null — эту цель в этом матче не показываем (например, цель по добиваниям
    /// у саппорта).
    /// </summary>
    public static GoalLiveStatus? Status(CoachGoal goal, MatchRecord match, GoalLiveInput now)
    {
        int clock = now.Clock;
        int deaths = Math.Max(now.Deaths ?? 0, Math.Max(match.Deaths, match.DeathEvents.Count));
        int Count(params string[] keys) => keys.Sum(k =>
            (now.AlertCounts ?? (IReadOnlyDictionary<string, int>)match.Alerts).TryGetValue(k, out var c) ? c : 0);
        bool Active(string key) => now.ActiveAlerts?.Contains(key) == true;
        string C(int sec) => GameTimers.Clock(sec);

        switch (goal.Kind)
        {
            case GoalKind.GoldOnDeath:
            {
                var bad = match.DeathEvents.Where(d => d.GoldAtRisk >= goal.Target).ToList();
                if (bad.Count > 0)
                    return new(GoalLiveState.Failed, $"смерть с {bad[^1].GoldAtRisk} золота при себе",
                        $"died carrying {bad[^1].GoldAtRisk} gold");
                if (now.GoldAtRisk is int g && g >= goal.Target)
                    return new(GoalLiveState.AtRisk, $"при себе {g} — потратьте, пока не убили",
                        $"carrying {g} — spend it before you die");
                return new(GoalLiveState.OnTrack, "пока без потерь", "no losses so far");
            }

            case GoalKind.FewerDeaths:
            {
                if (deaths > goal.Target)
                    return new(GoalLiveState.Failed, $"смертей {deaths} — больше {goal.Target}", $"{deaths} deaths — over {goal.Target}");
                if (deaths == goal.Target)
                    return new(GoalLiveState.AtRisk, $"смертей {deaths} из {goal.Target} — больше нельзя",
                        $"{deaths} of {goal.Target} deaths — no more");
                return new(GoalLiveState.OnTrack, $"смертей {deaths} из {goal.Target}", $"{deaths} of {goal.Target} deaths");
            }

            case GoalKind.LastHits10:
            {
                // как и после матча: цель по добиваниям — только для кор-ролей
                if (match.Position is Position.SoftSupport or Position.HardSupport) return null;
                int target = goal.Target;
                if (clock >= 600)
                {
                    int? at10 = match.LastHitsAt(600) ?? (clock <= 630 ? now.LastHits : null);
                    if (at10 is not int lh10) return null;   // не застали 10:00 — исход неизвестен, не придумываем
                    return lh10 >= target
                        ? new(GoalLiveState.Achieved, $"{lh10} добиваний к 10:00", $"{lh10} last hits by 10:00")
                        : new(GoalLiveState.Failed, $"{lh10} добиваний к 10:00, нужно было {target}", $"{lh10} last hits by 10:00, needed {target}");
                }
                int pace = (int)Math.Round(target * Math.Max(0, clock) / 600.0);
                if (now.LastHits is not int lh)
                    return new(GoalLiveState.OnTrack, $"нужно {target} к 10:00", $"need {target} by 10:00");
                if (lh >= target)
                    return new(GoalLiveState.Achieved, $"{lh} добиваний — уже есть", $"{lh} last hits — done already");
                if (clock >= LastHitsJudgeFromSec && lh < pace * LastHitsBehindShare)
                    return new(GoalLiveState.AtRisk, $"{lh}, по графику {pace} — отстаёте", $"{lh}, on pace {pace} — falling behind");
                return new(GoalLiveState.OnTrack, $"{lh}, по графику {pace}", $"{lh}, on pace {pace}");
            }

            case GoalKind.CarryTeleport:
            {
                int noTp = GoalEngine.DeathsWithoutTeleport(match);
                if (noTp > goal.Target)
                    return new(GoalLiveState.Failed, $"смертей без ТП: {noTp}", $"deaths without a TP: {noTp}");
                if (Active(MatchAlerts.NoTeleport))
                    return new(GoalLiveState.AtRisk, "нет ТП — купите свиток", "no TP — buy a scroll");
                return new(GoalLiveState.OnTrack, noTp == 0 ? "ТП с собой" : $"смертей без ТП: {noTp} из {goal.Target}",
                    noTp == 0 ? "TP in your bag" : $"deaths without a TP: {noTp} of {goal.Target}");
            }

            case GoalKind.CourierStash:
            {
                int missed = Count(MatchAlerts.ItemsInStash, MatchAlerts.WardsInStash);
                if (missed > 0)
                    return new(GoalLiveState.Failed, $"вещи залёживались в тайнике: {missed}", $"items left in the stash: {missed}");
                if (Active(MatchAlerts.ItemsInStash) || Active(MatchAlerts.WardsInStash))
                    return new(GoalLiveState.AtRisk, "в тайнике вещи — отправьте курьера", "items in the stash — send the courier");
                return new(GoalLiveState.OnTrack, "тайник пуст", "stash is empty");
            }

            case GoalKind.ItemTiming:
            {
                if (goal.ItemKey == null) return null;
                int deadline = goal.Target + 60;   // как и после матча: минута запаса
                if (match.ItemTimings.TryGetValue(goal.ItemKey, out var at))
                    return at <= deadline
                        ? new(GoalLiveState.Achieved, $"куплен в {C(at)}", $"bought at {C(at)}")
                        : new(GoalLiveState.Failed, $"куплен в {C(at)}, цель — {C(goal.Target)}", $"bought at {C(at)}, goal {C(goal.Target)}");
                if (clock > deadline)
                    return new(GoalLiveState.Failed, $"не успели к {C(goal.Target)}", $"missed {C(goal.Target)}");
                if (clock >= deadline - ItemWarnBeforeSec)
                    return new(GoalLiveState.AtRisk, $"осталось {C(deadline - clock)}", $"{C(deadline - clock)} left");
                return new(GoalLiveState.OnTrack, $"к {C(goal.Target)}", $"by {C(goal.Target)}");
            }

            default:
                return null;
        }
    }

    /// <summary>
    /// О каком переходе сказать уведомлением. Сообщаем один раз о каждом состоянии за матч и только о переходах «вниз»
    /// и о выполнении: «под угрозой», «не выполнена», «выполнена». Возврат к «по плану» молча.
    /// </summary>
    public static bool ShouldAnnounce(GoalLiveState? previous, GoalLiveState current, ISet<GoalLiveState> alreadyAnnounced)
    {
        if (current == GoalLiveState.OnTrack || previous == current) return false;
        if (current == GoalLiveState.AtRisk && previous is GoalLiveState.Failed or GoalLiveState.Achieved) return false;
        return alreadyAnnounced.Add(current);
    }
}
