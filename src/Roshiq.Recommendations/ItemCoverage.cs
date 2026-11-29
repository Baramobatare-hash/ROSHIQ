using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>
/// Какие предметы сборки уже «закрыты» тем, что игрок купил: взаимозаменяемые предметы одной группы
/// (любые сапоги вместо сапог из сборки) и запасные рецепты на случай, когда рецепты из OpenDota не загружены.
/// </summary>
public static class ItemCoverage
{
    /// <summary>
    /// Запасные рецепты частых предметов. Основной источник — OpenDota (constants/items); этот список нужен,
    /// когда загрузка из сети выключена или не удалась. Только состав, без цен.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> FallbackComponents = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["item_arcane_boots"] = new[] { "item_boots", "item_energy_booster" },
        ["item_phase_boots"] = new[] { "item_boots", "item_blades_of_attack", "item_chainmail" },
        ["item_power_treads"] = new[] { "item_boots", "item_gloves", "item_belt_of_strength", "item_robe", "item_boots_of_elves" },
        ["item_tranquil_boots"] = new[] { "item_boots", "item_wind_lace", "item_ring_of_regen" },
        ["item_travel_boots"] = new[] { "item_boots" },
        ["item_travel_boots_2"] = new[] { "item_travel_boots" },
        ["item_guardian_greaves"] = new[] { "item_arcane_boots", "item_mekansm", "item_buckler" },
        ["item_boots_of_bearing"] = new[] { "item_tranquil_boots", "item_ancient_janggo" },
        ["item_mekansm"] = new[] { "item_headdress", "item_chainmail" },
        ["item_magic_wand"] = new[] { "item_magic_stick", "item_branches" },
        ["item_bracer"] = new[] { "item_circlet", "item_gauntlets" },
        ["item_wraith_band"] = new[] { "item_circlet", "item_slippers" },
        ["item_null_talisman"] = new[] { "item_circlet", "item_mantle" },
        ["item_soul_ring"] = new[] { "item_gauntlets", "item_ring_of_protection" },
        ["item_urn_of_shadows"] = new[] { "item_ring_of_protection", "item_sobi_mask" },
        ["item_spirit_vessel"] = new[] { "item_urn_of_shadows", "item_vitality_booster" },
        ["item_ancient_janggo"] = new[] { "item_crown", "item_wind_lace" },
        ["item_hand_of_midas"] = new[] { "item_gloves" },
        ["item_vanguard"] = new[] { "item_ring_of_health", "item_vitality_booster" },
        ["item_falcon_blade"] = new[] { "item_sobi_mask", "item_fluffy_hat" },
        ["item_force_staff"] = new[] { "item_staff_of_wizardry", "item_fluffy_hat" },
        ["item_glimmer_cape"] = new[] { "item_shadow_amulet", "item_cloak" },
        ["item_blade_mail"] = new[] { "item_broadsword", "item_chainmail" },
        ["item_black_king_bar"] = new[] { "item_ogre_axe", "item_mithril_hammer" },
        ["item_kaya"] = new[] { "item_staff_of_wizardry", "item_robe" },
        ["item_sange"] = new[] { "item_ogre_axe", "item_belt_of_strength" },
        ["item_yasha"] = new[] { "item_blade_of_alacrity", "item_boots_of_elves" },
        ["item_sange_and_yasha"] = new[] { "item_sange", "item_yasha" },
        ["item_kaya_and_sange"] = new[] { "item_kaya", "item_sange" },
        ["item_yasha_and_kaya"] = new[] { "item_yasha", "item_kaya" },
        ["item_echo_sabre"] = new[] { "item_oblivion_staff", "item_ogre_axe" },
        ["item_maelstrom"] = new[] { "item_javelin", "item_gloves" },
        ["item_mjollnir"] = new[] { "item_maelstrom", "item_hyperstone" },
        ["item_gungir"] = new[] { "item_maelstrom", "item_rod_of_atos" },
        ["item_desolator"] = new[] { "item_blight_stone", "item_mithril_hammer" },
        ["item_lesser_crit"] = new[] { "item_broadsword", "item_blades_of_attack" },
        ["item_greater_crit"] = new[] { "item_lesser_crit", "item_demon_edge" },
        ["item_diffusal_blade"] = new[] { "item_blade_of_alacrity", "item_robe" },
        ["item_manta"] = new[] { "item_yasha", "item_ultimate_orb" },
        ["item_blink"] = Array.Empty<string>(),
        ["item_arcane_blink"] = new[] { "item_blink", "item_mystic_staff" },
        ["item_swift_blink"] = new[] { "item_blink", "item_eagle" },
        ["item_overwhelming_blink"] = new[] { "item_blink", "item_reaver" },
        ["item_ultimate_scepter_2"] = new[] { "item_ultimate_scepter" },
        ["item_dagon_2"] = new[] { "item_dagon" },
    };

    /// <summary>Группы, внутри которых любой предмет закрывает предмет сборки (сапоги — любые сапоги).</summary>
    private static readonly Dictionary<string, string[]> Substitutes = new(StringComparer.OrdinalIgnoreCase)
    {
        // купил любые сапоги или их улучшение — «сапоги» из сборки уже не нужны
        ["boots"] = new[] { "boots", "boots_upgrade", "travel" },
        ["boots_upgrade"] = new[] { "boots_upgrade" },
        ["blink"] = new[] { "blink" },
    };

    private static readonly HashSet<string> BaseOnly = new(StringComparer.OrdinalIgnoreCase) { "item_boots" };

    /// <summary>Состав предмета: сначала рецепты из OpenDota, иначе запасной список.</summary>
    public static IReadOnlyList<string>? Components(string key, Func<string, IReadOnlyList<string>?>? online)
    {
        if (online?.Invoke(key) is { Count: > 0 } parts) return parts;
        return FallbackComponents.TryGetValue(key, out var p) && p.Length > 0 ? p : null;
    }

    /// <summary>Добавить к купленному все предметы, которые оно заменяет (по группам взаимозаменяемости).</summary>
    public static IReadOnlyCollection<string> WithSubstitutes(IReadOnlyCollection<string> covered, IReadOnlyList<Item> catalog)
    {
        var groupOf = catalog.Where(i => i.Group != null).GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Group!, StringComparer.OrdinalIgnoreCase);
        // простые Boots of Speed — только компонент: они закрывают сами себя (через рецепты), но не улучшенные сапоги из сборки
        var coveredGroups = new HashSet<string>(covered.Where(k => !BaseOnly.Contains(k))
            .Select(k => groupOf.TryGetValue(k, out var g) ? g : null).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        var result = new HashSet<string>(covered, StringComparer.OrdinalIgnoreCase);
        foreach (var item in catalog)
            if (item.Group is { } group && Substitutes.TryGetValue(group, out var by) && by.Any(coveredGroups.Contains))
                result.Add(item.Key);
        return result;
    }
}
