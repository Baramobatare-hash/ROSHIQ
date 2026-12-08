using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Core.Models;
using Roshiq.Core.Settings;
using Roshiq.Recommendations;

namespace Roshiq.App.Views;

/// <summary>
/// 0.38.2: меню трея в стиле ROSHIQ вместо системного. Шапка со статусом Dota, цель на игру и уровень, быстрые действия,
/// режим подсказок и роль кнопками, внизу «Открыть», «Настройки», «Выход». Пункты — те же Id, что у системного меню
/// (их обрабатывает MainWindow.OnTrayCommand). Окно без рамки у курсора, закрывается по клику мимо и по Esc.
/// </summary>
public sealed class TrayMenuWindow : Window
{
    private static TrayMenuWindow? _open;
    private readonly Action<int> _command;
    private bool _closing;

    // Id пунктов — как в MainWindow.BuildTrayMenu
    public const int CmdOpen = 1, CmdOverlay = 2, CmdRoshan = 3, CmdDiagnostics = 4, CmdSettings = 5, CmdArrange = 6, CmdExit = 9;
    public const int PresetBase = 10, RoleBase = 20, ProfileBase = 30;

    /// <summary>Открыть меню у курсора (или закрыть, если уже открыто).</summary>
    public static void Toggle(Action<int> command)
    {
        if (_open != null) { _open.CloseMenu(); return; }
        var w = new TrayMenuWindow(command);
        _open = w;
        w.Show();
        // окно из трея: без этого Windows может не отдать ему фокус, и клик мимо не закроет меню
        SetForegroundWindow(new WindowInteropHelper(w).Handle);
        w.Activate();
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private TrayMenuWindow(Action<int> command)
    {
        _command = command;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Opacity = 0; // показываем после того, как окно встанет у курсора — без мигания в углу экрана
        Title = "ROSHIQ";
        FontFamily = TryRes("DisplayFont") as FontFamily ?? new FontFamily("Segoe UI");
        Content = Build();
        Deactivated += (_, _) => CloseMenu();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) CloseMenu(); };
        Closed += (_, _) => { if (ReferenceEquals(_open, this)) _open = null; };
        ContentRendered += (_, _) => { PlaceAtCursor(); Opacity = 1; };
    }

    private void CloseMenu()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    private void Run(int id)
    {
        CloseMenu();
        try { _command(id); }
        catch (Exception ex) { Log.Error("Меню трея: команда " + id, ex); }
    }

    // ------------------------------------------------------------------ содержимое

    private static object? TryRes(string key) => Application.Current?.TryFindResource(key);
    private static Brush Res(string key, Color fallback) => TryRes(key) as Brush ?? new SolidColorBrush(fallback);
    private static Brush PanelBrush => Res("Panel", Color.FromRgb(0x12, 0x11, 0x10));
    private static Brush Panel2Brush => Res("Panel2", Color.FromRgb(0x1A, 0x18, 0x16));
    private static Brush LineBrush => Res("Line", Color.FromRgb(0x2C, 0x29, 0x25));
    private static Brush TextBrush => Res("Text", Color.FromRgb(0xF4, 0xF0, 0xEA));
    private static Brush MutedBrush => Res("Muted", Color.FromRgb(0xC3, 0xBB, 0xB2));
    private static Brush FaintBrush => Res("Faint", Color.FromRgb(0x8F, 0x87, 0x7E));
    private static Brush AccentBrush => Res("Accent", Color.FromRgb(0xFF, 0x8A, 0x3D));
    private static Brush OnAccentBrush => Res("OnAccent", Color.FromRgb(0x2A, 0x14, 0x06));
    private static Brush HoverBrush => Res("Panel3", Color.FromRgb(0x24, 0x21, 0x1E));
    private static Brush WarningBrush => Res("Warning", Color.FromRgb(0xFF, 0xC8, 0x57));
    private static Brush DangerBrush => Res("Red", Color.FromRgb(0xF0, 0x6A, 0x5A));

    private UIElement Build()
    {
        var L = Loc.Instance;
        var h = App.Host;
        var s = h.Settings.Current;
        var root = new StackPanel { Width = 320 };

        // ---- шапка: логотип, версия, статус Dota, уровень ROSHIQ
        var head = new DockPanel { Margin = new Thickness(16, 14, 16, 12) };
        if (TryRes("AppIcon") is ImageSource icon)
        {
            var img = new Image { Source = icon, Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(img, Dock.Left);
            head.Children.Add(img);
        }
        int level = 0;
        try { level = h.EvaluateAchievements().Level; } catch (Exception ex) { Log.Warn("Меню трея: уровень: " + ex.Message); }
        if (level > 0)
        {
            var lvl = new Border
            {
                BorderBrush = WarningBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = L.Format("ach_card_level", level), FontSize = 12, Foreground = WarningBrush }
            };
            DockPanel.SetDock(lvl, Dock.Right);
            head.Children.Add(lvl);
        }
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = TextBrush };
        name.Inlines.Add(new System.Windows.Documents.Run("ROSHIQ "));
        var v = Assembly.GetEntryAssembly()?.GetName().Version;
        if (v != null) name.Inlines.Add(new System.Windows.Documents.Run($"{v.Major}.{v.Minor}.{v.Build}") { FontWeight = FontWeights.Normal, Foreground = FaintBrush });
        title.Children.Add(name);
        var (statusText, statusBrush) = Status(L);
        var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        status.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = statusBrush, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        status.Children.Add(new TextBlock { Text = statusText, FontSize = 12, Foreground = MutedBrush, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200 });
        title.Children.Add(status);
        head.Children.Add(title);
        root.Children.Add(head);
        root.Children.Add(Divider());

        // ---- цель на игру
        if (h.Goals.Active is CoachGoal goal)
        {
            var g = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
            g.Children.Add(new TextBlock { Text = L.Get("goal_header"), FontSize = 11, Foreground = FaintBrush, Margin = new Thickness(0, 0, 0, 3) });
            g.Children.Add(new TextBlock { Text = h.GoalText(goal), FontSize = 13, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap });
            root.Children.Add(g);
            root.Children.Add(Divider());
        }

        // ---- быстрые действия
        bool safe = h.SafeMode;
        bool overlayShown = !safe && h.Overlay.IsVisible;
        var actions = new StackPanel { Margin = new Thickness(6) };
        actions.Children.Add(Row("", L.Get(overlayShown ? "tray_overlay_hide" : "tray_overlay_show"), s.Overlay.ToggleHotkey, CmdOverlay, !safe));
        actions.Children.Add(Row("", L.Get("tray_roshan"), s.Overlay.RoshanHotkey, CmdRoshan, true));
        actions.Children.Add(Row("", L.Get(h.Overlay.EditMode ? "tray_arrange_done" : "tray_arrange"), s.Overlay.EditHotkey, CmdArrange, !safe));
        root.Children.Add(actions);

        // ---- режим подсказок и роль
        var opts = new StackPanel { Margin = new Thickness(16, 2, 16, 12) };
        opts.Children.Add(Caption(L.Get("preset_title")));
        var presets = new[] { HintPreset.Minimal, HintPreset.Normal, HintPreset.Full };
        var seg = new UniformGrid(presets.Length);
        for (int i = 0; i < presets.Length; i++)
            seg.Add(Chip(L.Get("preset_" + presets[i].ToString().ToLowerInvariant()), s.Preset == presets[i], PresetBase + i, filled: true));
        opts.Children.Add(Segment(seg.Panel));

        opts.Children.Add(Caption(L.Get("tray_role"), top: 10));
        var positions = Enum.GetValues<Position>();
        var roles = new UniformGrid(positions.Length);
        for (int i = 0; i < positions.Length; i++)
        {
            var chip = Chip(((int)positions[i]).ToString(), h.CurrentPosition == positions[i], RoleBase + i, filled: false);
            chip.ToolTip = L.PositionName(positions[i]);
            roles.Add(chip);
        }
        opts.Children.Add(roles.Panel);

        if (s.OverlayProfiles.Count > 0)
        {
            opts.Children.Add(Caption(L.Get("tray_profile"), top: 10));
            var wrap = new WrapPanel();
            for (int i = 0; i < s.OverlayProfiles.Count; i++)
            {
                var p = s.OverlayProfiles[i];
                var chip = Chip(p.Name, p.Id == s.ActiveOverlayProfile, ProfileBase + i, filled: false);
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.Padding = new Thickness(10, 5, 10, 5);
                wrap.Children.Add(chip);
            }
            opts.Children.Add(wrap);
        }
        root.Children.Add(opts);

        // ---- низ: диагностика отдельной строкой, затем «Открыть», «Настройки», «Выход»
        root.Children.Add(Divider());
        var diag = new StackPanel { Margin = new Thickness(6, 4, 6, 4) };
        diag.Children.Add(Row("", L.Get("tray_diagnostics"), null, CmdDiagnostics, true));
        root.Children.Add(diag);
        root.Children.Add(Divider());
        var foot = new Grid();
        for (int i = 0; i < 3; i++) foot.ColumnDefinitions.Add(new ColumnDefinition());
        AddFoot(foot, 0, "", L.Get("tray_open"), CmdOpen, MutedBrush);
        AddFoot(foot, 1, "", L.Get("tray_settings"), CmdSettings, MutedBrush);
        AddFoot(foot, 2, "", L.Get("tray_exit"), CmdExit, DangerBrush);
        root.Children.Add(foot);

        return new Border
        {
            Background = PanelBrush, BorderBrush = Res("LineStrong", Color.FromRgb(0x3A, 0x36, 0x31)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Child = root, Margin = new Thickness(8), // поля — место под тень
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black },
            SnapsToDevicePixels = true
        };
    }

    private static (string, Brush) Status(Loc L)
    {
        var h = App.Host;
        string key = h.ConnectionState switch
        {
            ConnectionState.Connected => "top_dota_gsi",
            ConnectionState.Offline => "top_dota_off",
            ConnectionState.Waiting when h.Overlay.Game.Minimized => "top_dota_minimized",
            ConnectionState.Waiting => "top_dota_waiting",
            _ => "top_dota_problem"
        };
        var brush = h.ConnectionState switch
        {
            ConnectionState.Connected => AccentBrush,
            ConnectionState.Offline => FaintBrush,
            _ => WarningBrush
        };
        string text = L.Get(key);
        var g = h.LastGsi;
        if (g != null && DateTime.UtcNow - g.ReceivedUtc < TimeSpan.FromSeconds(40) && g.IsInProgress && g.ClockTime is int c)
        {
            var t = TimeSpan.FromSeconds(Math.Abs(c));
            text += $" · {L.Get("top_match_live")} {(c < 0 ? "-" : "")}{(int)t.TotalMinutes}:{t.Seconds:00}";
        }
        return (text, brush);
    }

    private static Border Divider() => new() { Height = 1, Background = LineBrush };

    private static TextBlock Caption(string text, double top = 0) =>
        new() { Text = text, FontSize = 11, Foreground = FaintBrush, Margin = new Thickness(0, top, 0, 6) };

    private static Border Segment(UIElement inner) =>
        new() { Background = Panel2Brush, CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Child = inner };

    /// <summary>Строка действия: значок, текст, горячая клавиша справа.</summary>
    private Border Row(string glyph, string text, string? hotkey, int id, bool enabled)
    {
        var dock = new DockPanel();
        dock.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15,
            Foreground = enabled ? AccentBrush : FaintBrush, Width = 26, VerticalAlignment = VerticalAlignment.Center
        });
        if (!string.IsNullOrWhiteSpace(hotkey))
        {
            var hk = new TextBlock { Text = hotkey, FontSize = 12, Foreground = FaintBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(hk, Dock.Right);
            dock.Children.Add(hk);
        }
        dock.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = enabled ? TextBrush : FaintBrush, VerticalAlignment = VerticalAlignment.Center });
        var row = new Border { Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Child = dock };
        if (enabled) Clickable(row, id, Brushes.Transparent);
        return row;
    }

    /// <summary>Кнопка-плашка: режим подсказок (заливка акцентом) или роль/профиль (рамка акцентом).</summary>
    private Border Chip(string text, bool selected, int id, bool filled)
    {
        var tb = new TextBlock
        {
            Text = text, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = selected ? (filled ? OnAccentBrush : AccentBrush) : MutedBrush
        };
        var normal = selected && filled ? AccentBrush : Brushes.Transparent;
        var chip = new Border
        {
            Child = tb, CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 5, 4, 5), Margin = new Thickness(filled ? 0 : 2, 0, filled ? 0 : 2, 0),
            Background = normal,
            BorderThickness = new Thickness(filled ? 0 : 1), BorderBrush = selected ? AccentBrush : LineBrush
        };
        if (!(selected && filled)) Clickable(chip, id, normal);
        else chip.Cursor = Cursors.Hand;
        return chip;
    }

    private void AddFoot(Grid grid, int col, string glyph, string text, int id, Brush brush)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = brush, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Foreground = brush, VerticalAlignment = VerticalAlignment.Center });
        var cell = new Border
        {
            Child = sp, Padding = new Thickness(6, 10, 6, 10), Background = Brushes.Transparent,
            BorderBrush = LineBrush, BorderThickness = new Thickness(col > 0 ? 1 : 0, 0, 0, 0),
            CornerRadius = col == 0 ? new CornerRadius(0, 0, 0, 11) : col == 2 ? new CornerRadius(0, 0, 11, 0) : new CornerRadius(0)
        };
        Clickable(cell, id, Brushes.Transparent);
        Grid.SetColumn(cell, col);
        grid.Children.Add(cell);
    }

    private void Clickable(Border b, int id, Brush normal)
    {
        b.Cursor = Cursors.Hand;
        b.MouseEnter += (_, _) => b.Background = HoverBrush;
        b.MouseLeave += (_, _) => b.Background = normal;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Run(id); };
    }

    /// <summary>Ряд равных ячеек (UniformGrid из System.Windows.Controls.Primitives — без лишних using в разметке).</summary>
    private sealed class UniformGrid
    {
        public readonly System.Windows.Controls.Primitives.UniformGrid Panel;
        public UniformGrid(int columns) => Panel = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns, Rows = 1 };
        public void Add(UIElement e) => Panel.Children.Add(e);
    }

    // ------------------------------------------------------------------ положение у значка

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

    /// <summary>
    /// Поставить окно углом к курсору внутрь рабочей области монитора, где курсор: панель задач снизу — меню над курсором,
    /// сверху — под ним, сбоку — рядом. Работает с любым масштабом (пересчёт пикселей экрана в единицы WPF).
    /// </summary>
    private void PlaceAtCursor()
    {
        try
        {
            if (!GetCursorPos(out var pt)) return;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            var mon = MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon == IntPtr.Zero || !GetMonitorInfoW(mon, ref mi)) return;
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var cursor = m.Transform(new Point(pt.X, pt.Y));
            var workTl = m.Transform(new Point(mi.rcWork.Left, mi.rcWork.Top));
            var workBr = m.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom));
            double w = ActualWidth, hgt = ActualHeight;
            double x = cursor.X - w + 8, y = cursor.Y - hgt + 8;           // по умолчанию — вверх и влево от курсора
            if (x < workTl.X) x = cursor.X - 8;                            // панель задач слева
            if (y < workTl.Y) y = cursor.Y - 8;                            // панель задач сверху
            Left = Math.Max(workTl.X, Math.Min(x, workBr.X - w));
            Top = Math.Max(workTl.Y, Math.Min(y, workBr.Y - hgt));
        }
        catch (Exception ex) { Log.Warn("Меню трея: не удалось поставить у курсора: " + ex.Message); }
    }
}
