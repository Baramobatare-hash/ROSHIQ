package ru.roshiq.app;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.job.JobInfo;
import android.app.job.JobScheduler;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Расписание турнирных матчей и напоминания о матчах выбранных команд. */
final class Agenda {
    static final String PATH = "/matches/agenda.json", CHANNEL = "matches";
    private static final long BEFORE = 15 * 60_000L;

    static final class Game {
        long id, at; boolean live; String event = "";
        final List<String[]> teams = new ArrayList<>();
        String title() {
            StringBuilder b = new StringBuilder();
            for (String[] t : teams) b.append(b.length() > 0 ? " — " : "").append(t[1]);
            return b.length() > 0 ? b.toString() : "Соперники определяются";
        }
        String[] ids() {
            String[] s = new String[teams.size()];
            for (int i = 0; i < s.length; i++) s[i] = teams.get(i)[0];
            return s;
        }
        boolean followed(Map<String, String> mine) {
            for (String[] t : teams) if (mine.containsKey(t[0])) return true;
            return false;
        }
    }

    static List<Game> parse(String json) throws JSONException {
        List<Game> out = new ArrayList<>();
        JSONArray a = new JSONObject(json).getJSONArray("games");
        for (int i = 0; i < a.length(); i++) {
            JSONObject o = a.getJSONObject(i);
            Game g = new Game();
            g.id = o.getLong("id");
            g.at = o.isNull("at") ? 0 : o.getLong("at") * 1000;
            g.live = o.optBoolean("live");
            g.event = o.optString("event");
            JSONArray t = o.optJSONArray("teams");
            for (int j = 0; t != null && j < t.length(); j++) {
                JSONArray x = t.getJSONArray(j);
                g.teams.add(new String[]{x.isNull(0) ? "" : x.getString(0), x.isNull(1) ? "?" : x.getString(1)});
            }
            out.add(g);
        }
        return out;
    }

    /** Раз в час сверяем расписание; если команд нет или напоминания выключены — ничего не запускаем. */
    static void schedule(Context c) {
        JobScheduler js = c.getSystemService(JobScheduler.class);
        if (!Store.notify(c) || Store.teams(c).isEmpty()) { js.cancel(1); return; }
        js.schedule(new JobInfo.Builder(1, new ComponentName(c, AgendaJob.class))
            .setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY).setPeriodic(60 * 60_000L).setPersisted(true).build());
    }

    /** Ставит напоминания на ближайшие двое суток. */
    static void remind(Context c, List<Game> games) {
        if (!Store.notify(c)) return;
        Map<String, String> mine = Store.teams(c);
        long now = System.currentTimeMillis();
        AlarmManager am = c.getSystemService(AlarmManager.class);
        for (Game g : games) {
            if (g.live || g.at < now || g.at > now + 48 * 3600_000L) continue;
            Intent i = new Intent(c, MatchAlarm.class).setAction("m" + g.id)
                .putExtra("id", g.id).putExtra("title", g.title()).putExtra("event", g.event).putExtra("at", g.at).putExtra("teams", g.ids());
            PendingIntent p = PendingIntent.getBroadcast(c, (int) g.id, i, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
            if (!g.followed(mine)) { am.cancel(p); continue; }
            // без точных будильников: лишнее разрешение не просим, пары минут погрешности хватает
            am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, Math.max(now + 1000, g.at - BEFORE), p);
        }
    }

    static void show(Context c, long id, String title, String event, long at, String[] teams) {
        Map<String, String> mine = Store.teams(c);
        boolean follow = false;   // пока напоминание ждало, от команды могли отписаться или удалить данные
        for (String t : teams) follow |= mine.containsKey(t);
        if (!follow) return;
        long now = System.currentTimeMillis();
        if (!Store.notify(c) || now > at + 30 * 60_000L || !Store.once(c, id + ":" + at / 1000)) return;
        NotificationManager nm = c.getSystemService(NotificationManager.class);
        channel(c);
        Intent open = new Intent(c, MainActivity.class).setAction("ru.roshiq.app.PRO").addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP);
        long min = Math.round((at - now) / 60000.0);
        String when = min > 1 ? "Начало в " + Ui.time(at) : "Матч начинается";
        nm.notify((int) id, new Notification.Builder(c, CHANNEL)
            .setSmallIcon(R.drawable.ic_bell).setColor(Ui.ACCENT)
            .setContentTitle(title).setContentText(when + " · " + event)
            .setContentIntent(PendingIntent.getActivity(c, 0, open, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE))
            .setAutoCancel(true).build());
    }

    static void channel(Context c) {
        NotificationChannel ch = new NotificationChannel(CHANNEL, "Матчи моих команд", NotificationManager.IMPORTANCE_DEFAULT);
        ch.setDescription("Напоминание за 15 минут до матча команды, за которой вы следите");
        c.getSystemService(NotificationManager.class).createNotificationChannel(ch);
    }
}
