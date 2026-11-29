using System.Text.Json;
using Roshiq.Data;
using Roshiq.GSI;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

public class ItemLedgerTests
{
    private static readonly Dictionary<string, string[]> Recipes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["item_arcane_boots"] = new[] { "item_boots", "item_energy_booster" },
        ["item_magic_wand"] = new[] { "item_magic_stick", "item_branches" },
        ["item_kaya"] = new[] { "item_staff_of_wizardry", "item_robe" },
        ["item_yasha_and_kaya"] = new[] { "item_yasha", "item_kaya" },
    };

    private static IReadOnlyList<string>? Parts(string key) => Recipes.TryGetValue(key, out var p) ? p : null;

    [Fact]
    public void SoldOrConsumed_StaysCovered()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_tango", "item_magic_stick" });
        ledger.Observe("1", new[] { "empty" });               // съел танго, продал палку
        var covered = ledger.Covered(Parts);
        Assert.Contains("item_tango", covered);
        Assert.Contains("item_magic_stick", covered);
    }

    [Fact]
    public void UpgradedItem_CoversItsComponents_Recursively()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_arcane_boots", "item_yasha_and_kaya" });
        var covered = ledger.Covered(Parts);
        Assert.Contains("item_boots", covered);
        Assert.Contains("item_kaya", covered);
        Assert.Contains("item_robe", covered);                // компонент компонента
        Assert.DoesNotContain("item_blink", covered);
    }

    [Fact]
    public void ShardAndScepterFlags_AndLevels_AreCovered()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_dagon_3" }, hasShard: true, hasScepter: true);
        var covered = ledger.Covered(Parts);
        Assert.Contains("item_aghanims_shard", covered);
        Assert.Contains("item_ultimate_scepter", covered);
        Assert.Contains("item_dagon", covered);
        Assert.Contains("item_dagon_2", covered);
    }

    [Fact]
    public void NewMatch_ClearsMemory()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_blink" });
        ledger.Observe("2", new[] { "item_tango" });
        var covered = ledger.Covered(Parts);
        Assert.DoesNotContain("item_blink", covered);
        Assert.Contains("item_tango", covered);
    }

    [Fact]
    public void StashItems_CountAsOwned()
    {
        const string json = """
        {"map":{"matchid":"5","game_state":"DOTA_GAMERULES_STATE_GAME_IN_PROGRESS","clock_time":300},
         "hero":{"id":1,"aghanims_shard":true,"aghanims_scepter":false},
         "items":{"slot0":{"name":"item_tango"},"slot1":{"name":"empty"},"stash0":{"name":"item_blink"}}}
        """;
        var snap = GsiParser.Parse(json, null);
        Assert.Contains("item_blink", snap.OwnedItems);
        Assert.DoesNotContain("item_blink", snap.InventoryItems);
        Assert.True(snap.HasShard);
        Assert.False(snap.HasScepter);
    }

    [Fact]
    public void Catalog_ParsesComponents_WithoutRecipes()
    {
        const string json = """
        {"arcane_boots":{"cost":1300,"components":["boots","energy_booster","recipe_arcane_boots"]},
         "boots":{"cost":500,"components":null},
         "blink":{"cost":2250}}
        """;
        using var doc = JsonDocument.Parse(json);
        var (costs, components) = OpenDotaClient.ParseItemCatalog(doc.RootElement);
        Assert.Equal(1300, costs["item_arcane_boots"]);
        Assert.Equal(new[] { "item_boots", "item_energy_booster" }, components["item_arcane_boots"]);
        Assert.False(components.ContainsKey("item_boots"));
        Assert.False(components.ContainsKey("item_blink"));
    }

    [Fact]
    public void Ledger_SurvivesRestart_WithinSameMatch()
    {
        var path = Path.Combine(Path.GetTempPath(), "roshiq-bought-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var first = new ItemLedger(path);
            first.Observe("77", new[] { "item_magic_wand" });
            var restarted = new ItemLedger(path);
            restarted.Observe("77", new[] { "item_blink" });
            Assert.Contains("item_magic_wand", restarted.Covered(Parts));
            restarted.Observe("78", null);                      // новый матч — учёт с нуля
            Assert.DoesNotContain("item_magic_wand", restarted.Covered(Parts));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AnyUpgradedBoots_CoverBootsInBuild_ButPlainBootsDoNot()
    {
        var phase = ItemCoverage.WithSubstitutes(new[] { "item_phase_boots" }, TestData.Db.Items);
        Assert.Contains("item_power_treads", phase);
        Assert.Contains("item_arcane_boots", phase);
        var plain = ItemCoverage.WithSubstitutes(new[] { "item_boots" }, TestData.Db.Items);
        Assert.DoesNotContain("item_arcane_boots", plain);
    }

    [Fact]
    public void FallbackRecipes_WorkWithoutOnlineData()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_tranquil_boots" });
        var covered = ledger.Covered(k => ItemCoverage.Components(k, null));
        Assert.Contains("item_boots", covered);
        Assert.Contains("item_wind_lace", covered);
    }

    [Fact]
    public void NextItem_DoesNotGoBackToSkippedEarlyItems()
    {
        var engine = new ItemBuildEngine(TestData.Db);
        var build = TestData.Db.Heroes.SelectMany(h => h.Positions.Select(p => engine.Build(h, p)))
            .First(b => b[Roshiq.Core.Models.BuildPhase.Early].Count > 0 && b[Roshiq.Core.Models.BuildPhase.Mid].Count > 1);
        var midFirst = build[Roshiq.Core.Models.BuildPhase.Mid][0].Item.Key;
        var next = build.NextItem(new[] { midFirst }, 900);
        Assert.NotNull(next);
        Assert.NotEqual(midFirst, next!.Item.Key);
        Assert.DoesNotContain(build[Roshiq.Core.Models.BuildPhase.Early], p => p.Item.Key == next.Item.Key);
    }

    [Fact]
    public void TeleportInStash_IsNotMissing()
    {
        var slots = new Dictionary<string, string> { ["slot0"] = "item_blink", ["teleport0"] = "empty", ["stash0"] = "item_tpscroll" };
        var state = new InventoryState(600, true, 500, 500, slots, Roshiq.Core.Models.Position.Carry);
        Assert.DoesNotContain(MatchAlerts.NoTeleport, MatchAlerts.Conditions(state, new Roshiq.Core.Settings.AlertSettings()));
    }

    [Fact]
    public void Skip_HidesOnlyThatItem_UndoReturnsIt_NewMatchClears()
    {
        var ledger = new ItemLedger();
        ledger.Observe("1", new[] { "item_tango" });
        ledger.Skip("item_yasha_and_kaya");
        var covered = ledger.Covered(Parts);
        Assert.Contains("item_yasha_and_kaya", covered);
        Assert.DoesNotContain("item_kaya", covered);          // компоненты пропущенного ещё могут понадобиться
        Assert.Equal("item_yasha_and_kaya", ledger.UndoSkip());
        Assert.DoesNotContain("item_yasha_and_kaya", ledger.Covered(Parts));
        Assert.Null(ledger.UndoSkip());
        ledger.Skip("item_blink");
        ledger.Observe("2", null);
        Assert.Empty(ledger.Skipped);
    }

    [Fact]
    public void Skip_SurvivesRestart()
    {
        var path = Path.Combine(Path.GetTempPath(), "roshiq-skip-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var first = new ItemLedger(path);
            first.Observe("9", new[] { "item_tango" });
            first.Skip("item_bracer");
            var restarted = new ItemLedger(path);
            restarted.Observe("9", null);
            Assert.Contains("item_bracer", restarted.Covered(Parts));
        }
        finally { File.Delete(path); }
    }
}
