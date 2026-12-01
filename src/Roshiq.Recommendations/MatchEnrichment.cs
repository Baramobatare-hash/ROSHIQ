using Roshiq.Core.Models;
using Roshiq.Data;

namespace Roshiq.Recommendations;

/// <summary>
/// 0.33.2: дополнение импортированных из OpenDota матчей подробной записью (/matches/{id}): добивания к 10:00,
/// смерти до 10:00 и роль по линии. Без этого у матчей, сыгранных без ROSHIQ, есть только итоговые цифры,
/// и ИИ-тренеру не с чем сравнить линию игрока. Ничего не выдумывается: неразобранный матч остаётся как был
/// (повторная попытка — не раньше чем через <see cref="RetryAfter"/>).
/// </summary>
public static class MatchEnrichment
{
    /// <summary>Сколько матчей дополнять за один запрос разбора (каждый — отдельный запрос к OpenDota).</summary>
    public const int MaxPerRun = 8;
    /// <summary>
    /// Неразобранную запись ROSHIQ просит OpenDota разобрать (обычно 2–15 минут) и пробует снова не раньше чем через час.
    /// </summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);
    /// <summary>Сколько раз пробовать: повтор старого матча могут уже удалить, и OpenDota его не разберёт никогда.</summary>
    public const int MaxAttempts = 3;

    /// <summary>Матч сыгран без ROSHIQ, у него есть номер, и подробной записи ещё нет.</summary>
    public static bool Needs(MatchRecord m, DateTime nowUtc) =>
        !m.FromGsi && !m.DetailParsed && m.MatchId is { Length: > 0 } id && id.All(char.IsDigit)
        && m.DurationSec >= PostMatch.MinDurationSec && m.DetailAttempts < MaxAttempts
        && (m.DetailCheckedUtc is not DateTime t || nowUtc - t >= RetryAfter);

    /// <summary>Какие из прошлых матчей (тех же, что попадут в выжимку тренера) стоит дополнить, новые первыми.</summary>
    public static List<MatchRecord> Pick(MatchReview review, IReadOnlyList<MatchRecord> history, DateTime nowUtc, int max = MaxPerRun) =>
        CoachContext.PastMatches(review, history).Where(m => Needs(m, nowUtc)).Take(max).ToList();

    /// <summary>Копия записи с данными из подробного матча. Исходная запись не меняется.</summary>
    public static MatchRecord Apply(MatchRecord m, MatchDetails d, DateTime nowUtc)
    {
        var copy = MatchHistoryStore.Clone(m);
        copy.DetailCheckedUtc = nowUtc;
        copy.DetailAttempts++;
        if (!d.Parsed) return copy;
        copy.DetailParsed = true;
        if (d.LastHitsAt(10) is int lh && copy.LastHitsAt(GamePhases.LaneEnd) == null)
            copy.Samples.Add(new MatchSample { Clock = GamePhases.LaneEnd, LastHits = lh });
        // смерти от крипов и башен в журнале убийств героев не видны — тогда «до 10:00» неизвестно
        if (d.AllDeathsTimed) copy.DeathsBefore10 = d.DeathsBy.Count(x => x.Time < GamePhases.LaneEnd);
        copy.PositionGuess ??= d.YourPosition;
        return copy;
    }
}
