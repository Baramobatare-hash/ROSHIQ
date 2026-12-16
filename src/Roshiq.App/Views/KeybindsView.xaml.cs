using System.Windows;
using System.Windows.Controls;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Overlay;

namespace Roshiq.App.Views;

/// <summary>Настройки → Клавиши: все горячие клавиши в одном месте, по группам (оверлей, сборка, отметки в матче).</summary>
public partial class KeybindsView : UserControl, IRefreshable
{
    public KeybindsView()
    {
        InitializeComponent();
    }

    private IEnumerable<(string Id, HotkeyBox Box, Func<Roshiq.Core.Settings.OverlaySettings, string> Get, Action<Roshiq.Core.Settings.OverlaySettings, string> Set)> Binds()
    {
        yield return ("toggle", ToggleHotkey, o => o.ToggleHotkey, (o, v) => o.ToggleHotkey = v);
        yield return ("details", DetailsHotkey, o => o.DetailsHotkey, (o, v) => o.DetailsHotkey = v);
        yield return ("edit", EditHotkey, o => o.EditHotkey, (o, v) => o.EditHotkey = v);
        yield return ("skip", SkipItemHotkey, o => o.SkipItemHotkey, (o, v) => o.SkipItemHotkey = v);
        yield return ("undo", UndoSkipHotkey, o => o.UndoSkipHotkey, (o, v) => o.UndoSkipHotkey = v);
        yield return ("roshan", RoshanHotkey, o => o.RoshanHotkey, (o, v) => o.RoshanHotkey = v);
        yield return ("glyph", GlyphHotkey, o => o.GlyphHotkey, (o, v) => o.GlyphHotkey = v);
        yield return ("clip", ClipHotkey, o => o.ClipHotkey, (o, v) => o.ClipHotkey = v);
    }

    public void Refresh()
    {
        var o = App.Host.Settings.Current.Overlay;
        foreach (var b in Binds()) b.Box.Text = b.Get(o);
        Status.Text = "";
    }

    private void Save_Click(object sender, RoutedEventArgs e) =>
        Save(Binds().ToDictionary(b => b.Id, b => HotkeyRules.Normalize(b.Box.Text)));

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var d = new Roshiq.Core.Settings.OverlaySettings();
        foreach (var b in Binds()) b.Box.Text = b.Get(d);
        Save(Binds().ToDictionary(b => b.Id, b => b.Get(d)));
    }

    /// <summary>Проверка (формат, повторы), сохранение и отчёт: что занято другой программой и что пересекается с Dota.</summary>
    private void Save(Dictionary<string, string> all)
    {
        var L = Loc.Instance;
        if (all.Values.Any(g => !HotkeyManager.TryParse(g, out _, out _)))
        {
            Status.Text = L.Get("ov_hotkey_invalid");
            return;
        }
        var dup = HotkeyRules.Duplicates(all);
        if (dup.Count > 0)
        {
            Status.Text = L.Format("hk_duplicate", string.Join(", ", dup));
            return;
        }
        App.Host.Settings.Update(s =>
        {
            foreach (var b in Binds()) b.Set(s.Overlay, all[b.Id]);
        });
        // перерегистрация идёт через диспетчер — результат смотрим чуть позже
        Dispatcher.InvokeAsync(() =>
        {
            var notes = new List<string>();
            var busy = App.Host.Overlay.FailedHotkeys;
            if (busy.Count > 0) notes.Add(L.Format("hk_busy", string.Join(", ", busy)));
            var clash = all.Values.Where(HotkeyRules.ClashesWithDota).ToList();
            if (clash.Count > 0) notes.Add(L.Format("hk_dota_clash", string.Join(", ", clash)));
            Status.Text = notes.Count == 0 ? L.Get("hk_saved_ok") : string.Join(" ", notes);
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }
}
