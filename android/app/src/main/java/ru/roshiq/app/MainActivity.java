package ru.roshiq.app;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Главный экран: четыре вкладки. */
public class MainActivity extends Activity {
    private static final int MINE = 0, PRO = 1, GUIDE = 2, MORE = 3;
    private static final long EXAMPLE = 1831570413L;   // профиль автора ROSHIQ — для кнопки «Показать на примере»
    private static final String[] TITLES = {"Мои матчи", "Турниры", "Справочник", "Ещё"};
    private static final int[] ICONS = {R.drawable.ic_mine, R.drawable.ic_pro, R.drawable.ic_meta, R.drawable.ic_more};
    private static final String[] RANKS = {"", "Рекрут", "Страж", "Рыцарь", "Герой", "Легенда", "Властелин", "Божество", "Титан"};

    private FrameLayout body;
    private TextView title, action;
    private final LinearLayout[] tabs = new LinearLayout[4];
    private int tab, draw;          // draw растёт с каждой перерисовкой: опоздавшие ответы отбрасываем
    private boolean onlyMine;
    private JSONObject heroes = new JSONObject();

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout root = Ui.box(this, true);
        root.setBackgroundColor(Ui.BG);
        insets(root);

        LinearLayout head = Ui.box(this, false);
        head.setPadding(Ui.dp(this, 18), 0, Ui.dp(this, 6), 0);
        title = Ui.text(this, "", 26, Ui.TEXT, true);
        head.addView(title, Ui.lp(0, Ui.WRAP, 1));
        action = Ui.text(this, "", 15, Ui.ACCENT, true);
        action.setGravity(Gravity.CENTER);
        action.setPadding(Ui.dp(this, 12), 0, Ui.dp(this, 12), 0);
        head.addView(action, Ui.lp(Ui.WRAP, Ui.dp(this, 48), 0));
        root.addView(head, Ui.lp(Ui.FILL, Ui.dp(this, 60), 0));

        body = new FrameLayout(this);
        root.addView(body, Ui.lp(Ui.FILL, 0, 1));

        LinearLayout nav = Ui.box(this, false);
        nav.setBackgroundColor(0xFF111112);
        for (int i = 0; i < 4; i++) {
            final int n = i;
            LinearLayout t = Ui.box(this, true);
            t.setGravity(Gravity.CENTER);
            ImageView ic = new ImageView(this);
            ic.setImageResource(ICONS[i]);
            t.addView(ic, Ui.lp(Ui.dp(this, 24), Ui.dp(this, 24), 0));
            TextView name = Ui.line(Ui.text(this, TITLES[i], 12, Ui.DIM, true));
            t.addView(name, Ui.lp(Ui.WRAP, Ui.WRAP, 0));
            t.setContentDescription(TITLES[i]);
            Ui.tap(t, v -> show(n));
            nav.addView(t, Ui.lp(0, Ui.FILL, 1));
            tabs[i] = t;
        }
        root.addView(nav, Ui.lp(Ui.FILL, Ui.dp(this, 64), 0));
        setContentView(root);

        Agenda.channel(this);
        Agenda.schedule(this);
        Net.get(this, "/od/api/constants/heroes", r -> {
            if (r.text != null) try { heroes = new JSONObject(r.text); } catch (JSONException e) { return; }
            if (tab == MINE && Store.player(this) > 0) show(MINE);
        });
        show(state != null ? state.getInt("tab") : fromIntent(getIntent(), Store.player(this) > 0 || Store.teams(this).isEmpty() ? MINE : PRO));
    }

    private int fromIntent(Intent i, int other) {
        String a = i == null ? null : i.getAction();
        return "ru.roshiq.app.PRO".equals(a) ? PRO : "ru.roshiq.app.MINE".equals(a) ? MINE : other;
    }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); setIntent(i); show(fromIntent(i, tab)); }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putInt("tab", tab); }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() { if (tab != MINE) show(MINE); else super.onBackPressed(); }

    /** Отступы под строку состояния, жесты и клавиатуру (в Android 15 окно рисуется от края до края). */
    @SuppressWarnings("deprecation")
    static void insets(View root) {
        root.setOnApplyWindowInsetsListener((v, in) -> {
            v.setPadding(in.getSystemWindowInsetLeft(), in.getSystemWindowInsetTop(), in.getSystemWindowInsetRight(), in.getSystemWindowInsetBottom());
            return in.consumeSystemWindowInsets();
        });
    }

    private void show(int n) {
        tab = n; draw++;
        title.setText(TITLES[n]);
        action.setText(""); action.setOnClickListener(null); action.setClickable(false);
        for (int i = 0; i < 4; i++) {
            int c = i == n ? Ui.ACCENT : Ui.DIM;
            ((ImageView) tabs[i].getChildAt(0)).setImageTintList(ColorStateList.valueOf(c));
            ((TextView) tabs[i].getChildAt(1)).setTextColor(c);
            tabs[i].setSelected(i == n);
        }
        if (n == MINE) mine(); else if (n == PRO) pro(); else if (n == GUIDE) guide(); else more();
    }

    private LinearLayout page() {
        ScrollView s = new ScrollView(this);
        s.setFillViewport(true);
        LinearLayout l = Ui.box(this, true);
        int p = Ui.dp(this, 16);
        l.setPadding(p, Ui.dp(this, 4), p, Ui.dp(this, 24));
        s.addView(l);
        body.removeAllViews();
        body.addView(s);
        return l;
    }
    private void loading() {
        body.removeAllViews();
        body.addView(new ProgressBar(this), new FrameLayout.LayoutParams(Ui.WRAP, Ui.WRAP, Gravity.CENTER));
    }
    private void message(LinearLayout l, String big, String small) {
        Ui.add(l, Ui.text(this, big, 21, Ui.TEXT, true), 28);
        if (small != null) Ui.add(l, Ui.text(this, small, 16, Ui.DIM, false), 8);
    }
    private void offline(LinearLayout l, Net.Reply r) {
        if (!r.offline) return;
        TextView t = Ui.text(this, "Нет связи. Показано сохранённое: " + Ui.day(r.time).toLowerCase(Ui.RU) + ", " + Ui.time(r.time), 14, Ui.ACCENT, false);
        t.setPadding(Ui.dp(this, 14), Ui.dp(this, 10), Ui.dp(this, 14), Ui.dp(this, 10));
        t.setBackground(Ui.shape(this, 0xFF241810, 0, 12));
        Ui.add(l, t, 4);
    }

    // ---------------------------------------------------------------- мои матчи
    private void mine() {
        long id = Store.player(this);
        if (id == 0) { askPlayer(); return; }
        int my = draw;
        if (body.getChildCount() == 0 || !Long.valueOf(id).equals(body.getTag())) loading();
        body.setTag(id);
        action.setText("Сменить игрока");
        Ui.tap(action, v -> { Store.player(this, 0); show(MINE); });
        Net.get(this, "/od/api/players/" + id, p -> {
            if (my != draw) return;
            Net.get(this, "/od/api/players/" + id + "/recentMatches", m -> { if (my == draw) drawMine(id, p, m); });
        });
    }

    private void askPlayer() {
        body.setTag(null);
        LinearLayout l = page();
        message(l, "Чьи матчи показать?", "Введите ник в Steam, Steam ID или ссылку на профиль. Пароль и вход не нужны: статистика Dota 2 публичная.");
        EditText q = new EditText(this);
        q.setHint("Ник, ID или ссылка");
        q.setHintTextColor(Ui.DIM); q.setTextColor(Ui.TEXT); q.setTextSize(18);
        q.setSingleLine(true);
        q.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        q.setImeOptions(EditorInfo.IME_ACTION_SEARCH);
        q.setBackground(Ui.shape(this, Ui.CARD, Ui.LINE, 14));
        int p = Ui.dp(this, 16);
        q.setPadding(p, p, p, p);
        Ui.add(l, q, 20);
        LinearLayout found = Ui.box(this, true);
        Runnable go = () -> {
            ((InputMethodManager) getSystemService(INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(q.getWindowToken(), 0);
            find(q.getText().toString().trim(), found);
        };
        q.setOnEditorActionListener((v, a, e) -> { go.run(); return true; });
        Ui.add(l, Ui.button(this, "Найти", true, v -> go.run()), 12);
        Ui.add(l, Ui.button(this, "Показать на примере", false, v -> choose(EXAMPLE)), 10);
        Ui.add(l, found, 16);
    }

    static long accountId(String s) {
        Matcher m = Pattern.compile("7656\\d{13}").matcher(s);
        if (m.find()) return Long.parseLong(m.group()) - 76561197960265728L;
        m = Pattern.compile("(?:players/|^)([1-9]\\d{4,9})/?$").matcher(s);
        return m.find() ? Long.parseLong(m.group(1)) : 0;
    }
    private void choose(long id) { Store.player(this, id); show(MINE); }

    private void find(String s, LinearLayout out) {
        out.removeAllViews();
        if (s.isEmpty()) return;
        long id = accountId(s);
        if (id > 0) { choose(id); return; }
        if (s.length() < 3) { Ui.add(out, Ui.text(this, "Введите хотя бы 3 символа", 16, Ui.DIM, false), 0); return; }
        Ui.add(out, Ui.text(this, "Ищем…", 16, Ui.DIM, false), 0);
        int my = draw;
        Net.get(this, "/od/api/search?q=" + Uri.encode(s), r -> {
            if (my != draw) return;
            out.removeAllViews();
            try {
                JSONArray a = r.text == null ? null : new JSONArray(r.text);
                if (a == null || a.length() == 0) {
                    Ui.add(out, Ui.text(this, a == null ? "Нет связи. Попробуйте ещё раз." : "Никого не нашли. Попробуйте Steam ID.", 16, Ui.DIM, false), 0);
                    return;
                }
                for (int i = 0; i < Math.min(12, a.length()); i++) {
                    JSONObject o = a.getJSONObject(i);
                    long who = o.getLong("account_id");
                    LinearLayout c = Ui.card(this, true);
                    c.addView(Ui.line(Ui.text(this, o.optString("personaname", "Игрок"), 18, Ui.TEXT, true)));
                    c.addView(Ui.text(this, "ID " + who, 14, Ui.DIM, false));
                    Ui.tap(c, v -> choose(who));
                    Ui.add(out, c, i == 0 ? 0 : 8);
                }
            } catch (JSONException e) { Ui.add(out, Ui.text(this, "Поиск сейчас не отвечает", 16, Ui.DIM, false), 0); }
        });
    }

    private void drawMine(long id, Net.Reply who, Net.Reply list) {
        LinearLayout l = page();
        body.setTag(id);
        if (list.text == null) {
            message(l, "Нет связи", "Матчи появятся здесь, как только телефон выйдет в интернет.");
            Ui.add(l, Ui.button(this, "Повторить", true, v -> show(MINE)), 20);
            return;
        }
        offline(l, list);
        try {
            String name = "Игрок " + id, rank = "";
            if (who.text != null) {
                JSONObject o = new JSONObject(who.text), pr = o.optJSONObject("profile");
                if (pr != null && !pr.isNull("personaname")) name = pr.getString("personaname");
                int tier = o.optInt("rank_tier", 0);
                if (tier >= 10 && tier / 10 < RANKS.length) rank = RANKS[tier / 10] + (tier < 80 && tier % 10 > 0 ? " " + tier % 10 : "");
            }
            JSONArray a = new JSONArray(list.text);
            LinearLayout top = Ui.card(this, true);
            top.addView(Ui.line(Ui.text(this, name, 23, Ui.TEXT, true)));
            if (!rank.isEmpty()) top.addView(Ui.text(this, rank, 16, Ui.ACCENT, true));
            int wins = 0; double k = 0, d = 0, as = 0;
            for (int i = 0; i < a.length(); i++) {
                JSONObject g = a.getJSONObject(i);
                if (won(g)) wins++;
                k += g.optInt("kills"); d += g.optInt("deaths"); as += g.optInt("assists");
            }
            if (a.length() > 0) {
                LinearLayout s = Ui.box(this, false);
                stat(s, wins + "–" + (a.length() - wins), "последние " + a.length());
                stat(s, Math.round(100f * wins / a.length()) + "%", "винрейт");
                stat(s, String.format(Ui.RU, "%.1f", (k + as) / Math.max(1, d)), "KDA");
                Ui.add(top, s, 12);
            }
            LinearLayout links = Ui.box(this, false);
            links.addView(Ui.button(this, "Профиль", false, v -> WebActivity.open(this, "Профиль", "/player.html?id=" + id)), Ui.lp(0, Ui.WRAP, 1));
            LinearLayout.LayoutParams gap = Ui.lp(0, Ui.WRAP, 1);
            gap.leftMargin = Ui.dp(this, 10);
            links.addView(Ui.button(this, "Итоги года", false, v -> WebActivity.open(this, "Итоги года", "/year/?id=" + id)), gap);
            Ui.add(top, links, 14);
            Ui.add(l, top, 8);
            if (a.length() == 0) message(l, "Матчей не видно", "Включите в Dota 2: Настройки → Сообщество → «Общедоступная история матчей». Новые игры появятся здесь.");
            String day = "";
            for (int i = 0; i < a.length(); i++) {
                JSONObject g = a.getJSONObject(i);
                long at = g.optLong("start_time") * 1000;
                String dd = Ui.day(at);
                if (!dd.equals(day)) { Ui.add(l, Ui.text(this, dd, 15, Ui.DIM, true), 20); day = dd; }
                Ui.add(l, match(g, at), 8);
            }
            if (a.length() > 0) Ui.add(l, Ui.text(this, "Нажмите на матч, чтобы открыть разбор", 14, Ui.DIM, false), 16);
        } catch (JSONException e) { message(l, "Данные не читаются", "Попробуйте обновить чуть позже."); }
    }
    private static boolean won(JSONObject g) { return (g.optInt("player_slot") < 128) == g.optBoolean("radiant_win"); }
    private void stat(LinearLayout to, String v, String n) {
        LinearLayout c = Ui.box(this, true);
        c.addView(Ui.text(this, v, 22, Ui.TEXT, true));
        c.addView(Ui.text(this, n, 13, Ui.DIM, false));
        to.addView(c, Ui.lp(0, Ui.WRAP, 1));
    }
    private View match(JSONObject g, long at) {
        boolean w = won(g);
        int hero = g.optInt("hero_id"), dur = g.optInt("duration");
        JSONObject h = heroes.optJSONObject(String.valueOf(hero));
        LinearLayout c = Ui.card(this, false);
        ImageView pic = new ImageView(this);
        pic.setScaleType(ImageView.ScaleType.CENTER_CROP);
        pic.setBackground(Ui.shape(this, 0xFF222224, 0, 8));
        pic.setClipToOutline(true);
        Ui.image(pic, "/site/portraits/" + hero + ".png");
        c.addView(pic, Ui.lp(Ui.dp(this, 76), Ui.dp(this, 44), 0));
        LinearLayout t = Ui.box(this, true);
        t.setPadding(Ui.dp(this, 12), 0, Ui.dp(this, 8), 0);
        t.addView(Ui.line(Ui.text(this, h == null ? "Герой " + hero : h.optString("localized_name"), 17, Ui.TEXT, true)));
        t.addView(Ui.line(Ui.text(this, Ui.time(at) + " · " + dur / 60 + ":" + String.format(Ui.RU, "%02d", dur % 60), 14, Ui.DIM, false)));
        c.addView(t, Ui.lp(0, Ui.WRAP, 1));
        LinearLayout r = Ui.box(this, true);
        r.setGravity(Gravity.END);
        r.addView(Ui.text(this, w ? "Победа" : "Поражение", 15, w ? Ui.GREEN : Ui.RED, true));
        r.addView(Ui.text(this, g.optInt("kills") + " / " + g.optInt("deaths") + " / " + g.optInt("assists"), 15, Ui.TEXT, false));
        c.addView(r);
        long id = g.optLong("match_id");
        int slot = g.optInt("player_slot");
        Ui.tap(c, v -> WebActivity.open(this, "Разбор матча", "/app/?match=" + id + "&slot=" + slot + "&lang=ru"));
        return c;
    }

    // ---------------------------------------------------------------- турниры
    private void pro() {
        int my = draw;
        loading();
        Net.get(this, Agenda.PATH, r -> { if (my == draw) drawPro(r); });
    }
    private void drawPro(Net.Reply r) {
        LinearLayout l = page();
        if (r.text == null) {
            message(l, "Нет связи", "Расписание сохранится на телефоне, как только загрузится в первый раз.");
            Ui.add(l, Ui.button(this, "Повторить", true, v -> show(PRO)), 20);
            return;
        }
        offline(l, r);
        List<Agenda.Game> games;
        try { games = Agenda.parse(r.text); } catch (JSONException e) { message(l, "Расписание не читается", "Попробуйте чуть позже."); return; }
        Agenda.remind(this, games);
        Map<String, String> mine = Store.teams(this);
        LinearLayout sw = Ui.box(this, false);
        sw.addView(Ui.button(this, "Все матчи", !onlyMine, v -> { onlyMine = false; drawPro(r); }), Ui.lp(0, Ui.WRAP, 1));
        LinearLayout.LayoutParams gap = Ui.lp(0, Ui.WRAP, 1);
        gap.leftMargin = Ui.dp(this, 10);
        sw.addView(Ui.button(this, "Мои команды", onlyMine, v -> { onlyMine = true; drawPro(r); }), gap);
        Ui.add(l, sw, 6);
        String day = "";
        int shown = 0;
        long now = System.currentTimeMillis();
        for (Agenda.Game g : games) {
            if (onlyMine && !g.followed(mine)) continue;
            if (!g.live && g.at < now - 6 * 3600_000L) continue;
            String dd = g.live && !r.offline ? "Сейчас в эфире" : Ui.day(g.at);
            if (!dd.equals(day)) { Ui.add(l, Ui.text(this, dd, 15, Ui.DIM, true), 20); day = dd; }
            Ui.add(l, game(g, mine, r), 8);
            shown++;
        }
        if (shown == 0) message(l, onlyMine ? "Матчей ваших команд пока нет" : "Матчей пока нет",
            onlyMine ? "Нажмите на любой матч и выберите команду. За 15 минут до игры придёт уведомление." : "Расписание обновляется каждые несколько минут.");
        else if (mine.isEmpty()) Ui.add(l, Ui.text(this, "Нажмите на матч, чтобы следить за командой и получать напоминания", 14, Ui.DIM, false), 16);
    }
    private View game(Agenda.Game g, Map<String, String> mine, Net.Reply r) {
        boolean on = g.followed(mine);
        LinearLayout c = Ui.card(this, false);
        if (on) c.setBackground(Ui.shape(this, 0xFF1F1610, Ui.ACCENT, 16));
        LinearLayout t = Ui.box(this, true);
        t.addView(Ui.line(Ui.text(this, g.title(), 17, Ui.TEXT, true)));
        t.addView(Ui.line(Ui.text(this, g.event, 14, Ui.DIM, false)));
        c.addView(t, Ui.lp(0, Ui.WRAP, 1));
        TextView w = Ui.text(this, g.live && !r.offline ? "LIVE" : Ui.time(g.at), 17, g.live && !r.offline ? Ui.RED : Ui.ACCENT, true);
        w.setPadding(Ui.dp(this, 10), 0, 0, 0);
        c.addView(w);
        Ui.tap(c, v -> gameMenu(g, r));
        return c;
    }
    private void gameMenu(Agenda.Game g, Net.Reply r) {
        Map<String, String> mine = Store.teams(this);
        java.util.ArrayList<String> names = new java.util.ArrayList<>();
        java.util.ArrayList<Runnable> acts = new java.util.ArrayList<>();
        for (String[] t : g.teams) {
            if (t[0].isEmpty()) continue;
            names.add((mine.containsKey(t[0]) ? "Не следить: " : "Следить: ") + t[1]);
            acts.add(() -> follow(t[0], t[1], r));
        }
        names.add("Подробнее о матчах");
        acts.add(() -> WebActivity.open(this, "Матчи Dota 2", "/matches/?tier=all#pro-" + g.id));
        names.add("Поделиться");
        acts.add(() -> startActivity(Intent.createChooser(new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT,
            g.title() + "\n" + g.event + (g.at > 0 ? "\n" + Ui.day(g.at) + ", " + Ui.time(g.at) : "") + "\n" + Net.SITE + "/matches/"), "Поделиться")));
        new AlertDialog.Builder(this).setTitle(g.title()).setItems(names.toArray(new String[0]), (d, i) -> acts.get(i).run()).show();
    }
    private void follow(String id, String name, Net.Reply r) {
        boolean on = Store.toggle(this, id, name);
        Agenda.schedule(this);
        drawPro(r);
        if (on && Store.notify(this)) askNotify();
        Toast.makeText(this, on ? "Следим: " + name : "Больше не следим: " + name, Toast.LENGTH_SHORT).show();
    }
    private void askNotify() {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 1);
    }

    // ---------------------------------------------------------------- справочник
    private void guide() {
        LinearLayout l = page();
        row(l, "Мета", "Сильные герои по рангам и позициям", "/meta.html");
        row(l, "Контрпики", "Кого брать против героев врага", "/meta.html#draft");
        row(l, "Герои", "Сборки, линии и советы", "/heroes/");
        row(l, "Предметы", "Описания и что изменилось", "/items/");
        row(l, "Патчи", "Кого усилили, а кого ослабили", "/patches/");
        row(l, "Разбор матча", "Ошибки и вклад по номеру матча", "/app/?lang=ru");
        row(l, "Сравнить игроков", "Два профиля рядом", "/compare.html");
    }
    private void row(LinearLayout l, String name, String about, String path) { row(l, name, about, v -> WebActivity.open(this, name, path)); }
    private void row(LinearLayout l, String name, String about, View.OnClickListener go) {
        LinearLayout c = Ui.card(this, true);
        c.addView(Ui.text(this, name, 18, Ui.TEXT, true));
        if (about != null) c.addView(Ui.text(this, about, 15, Ui.DIM, false));
        Ui.tap(c, go);
        Ui.add(l, c, 10);
    }

    // ---------------------------------------------------------------- ещё
    private void more() {
        LinearLayout l = page();
        boolean on = Store.notify(this);
        boolean blocked = Build.VERSION.SDK_INT >= 33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED;
        row(l, "Напоминания о матчах: " + (on ? "включены" : "выключены"), "За 15 минут до игры команд, за которыми вы следите", v -> {
            Store.notify(this, !on);
            Agenda.schedule(this);
            if (!on) askNotify();
            show(MORE);
        });
        if (on && blocked && !Store.teams(this).isEmpty())
            row(l, "Уведомления запрещены в телефоне", "Без них всё работает, но напоминания не придут. Нажмите, чтобы открыть настройки.", v ->
                startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))));
        Map<String, String> t = Store.teams(this);
        if (!t.isEmpty()) row(l, "Мои команды: " + t.size(), String.join(", ", t.values()), v -> dropTeam());
        row(l, "Политика конфиденциальности", "Какие данные нужны приложению", v -> WebActivity.open(this, "Конфиденциальность", "/privacy.html"));
        row(l, "Написать автору", "baramobatare@icloud.com", v -> {
            try { startActivity(new Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:baramobatare@icloud.com?subject=" + Uri.encode("ROSHIQ для Android " + BuildInfo.VERSION)))); }
            catch (android.content.ActivityNotFoundException e) { Toast.makeText(this, "На телефоне нет почтового приложения", Toast.LENGTH_LONG).show(); }
        });
        row(l, "Удалить мои данные", "Игрок, команды и сохранённые страницы на этом телефоне", v ->
            new AlertDialog.Builder(this).setTitle("Удалить данные?").setMessage("Приложение забудет игрока, команды и всё, что сохранило на телефоне. На серверах ROSHIQ этих данных нет.")
                .setNegativeButton("Отмена", null).setPositiveButton("Удалить", (d, w) -> {
                    Store.clear(this); Net.clear(this); WebActivity.clear(); Agenda.schedule(this);
                    ((android.app.NotificationManager) getSystemService(NOTIFICATION_SERVICE)).cancelAll();
                    body.setTag(null); show(MINE);
                }).show());
        Ui.add(l, Ui.text(this, "ROSHIQ " + BuildInfo.VERSION + "\nНеофициальное приложение фаната. ROSHIQ не связан с Valve. Dota 2 — товарный знак Valve Corporation. Статистика: OpenDota.", 14, Ui.DIM, false), 22);
    }
    private void dropTeam() {
        Map<String, String> t = Store.teams(this);
        String[] ids = t.keySet().toArray(new String[0]), names = t.values().toArray(new String[0]);
        new AlertDialog.Builder(this).setTitle("Перестать следить").setItems(names, (d, i) -> { Store.toggle(this, ids[i], names[i]); Agenda.schedule(this); show(MORE); }).show();
    }
}
