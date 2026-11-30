namespace Roshiq.Recommendations;

/// <summary>
/// Единые пороги советов: карточка смерти, ситуативные подсказки, разбор после матча, цели и отчёт по ошибкам
/// берут числа отсюда, чтобы один и тот же случай везде оценивался одинаково.
/// </summary>
public static class CoachThresholds
{
    /// <summary>Золото при себе при смерти — «много»: стоило потратить до драки.</summary>
    public const int GoldAtRiskWarn = 1000;
    /// <summary>Золото при себе при смерти — «очень много»: совет про золото важнее совета про ТП, в разборе — отдельная ошибка.</summary>
    public const int GoldAtRiskHigh = 1500;
    /// <summary>С этого игрового времени (сек) смерть без ТП считается ошибкой: раньше ТП носят не все.</summary>
    public const int NoTpAfterSeconds = 300;
    /// <summary>С этого времени (сек) смерть без выкупа стоит дорого.</summary>
    public const int BuybackFromSeconds = 1800;

    /// <summary>Запас сверх цены цели накопления: столько «лишнего» золота у копящего игрока — не повод для подсказки.</summary>
    public const int SavingMarginGold = 300;

    /// <summary>Разбор: столько золота при себе — начало эпизода «держал золото» (проверяется, не копил ли игрок на предмет).</summary>
    public const int GoldHoldFloor = 2000;
    /// <summary>Разбор: покупка в течение стольких секунд после пика золота — это накопление на предмет, а не ошибка.</summary>
    public const int GoldHoldBuyWindowSec = 180;
    /// <summary>Разбор: покупка «покрывает большую часть накопленного», если золото упало хотя бы на эту долю пика.</summary>
    public const double GoldHoldSpentShare = 0.7;
    /// <summary>Разбор: явный случай — столько золота при себе дольше <see cref="GoldHoldClearSec"/> без трат — всегда ошибка.</summary>
    public const int GoldHoldClearGold = 3000;
    public const int GoldHoldClearSec = 300;
}
