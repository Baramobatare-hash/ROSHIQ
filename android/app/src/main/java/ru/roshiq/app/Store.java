package ru.roshiq.app;

import android.content.Context;
import android.content.SharedPreferences;
import java.util.LinkedHashMap;
import java.util.Map;
import org.json.JSONException;
import org.json.JSONObject;

/** Всё, что приложение помнит о пользователе. Хранится только на телефоне. */
final class Store {
    private static SharedPreferences p(Context c) { return c.getSharedPreferences("roshiq", Context.MODE_PRIVATE); }

    static long player(Context c) { return p(c).getLong("player", 0); }
    static void player(Context c, long id) { p(c).edit().putLong("player", id).apply(); }

    static boolean notify(Context c) { return p(c).getBoolean("notify", true); }
    static void notify(Context c, boolean on) { p(c).edit().putBoolean("notify", on).apply(); }

    /** Команды, за которыми следят: номер → название. */
    static Map<String, String> teams(Context c) {
        Map<String, String> m = new LinkedHashMap<>();
        try {
            JSONObject o = new JSONObject(p(c).getString("teams", "{}"));
            for (java.util.Iterator<String> i = o.keys(); i.hasNext(); ) { String k = i.next(); m.put(k, o.getString(k)); }
        } catch (JSONException e) { /* повреждённый список считаем пустым */ }
        return m;
    }
    static boolean toggle(Context c, String id, String name) {
        Map<String, String> m = teams(c);
        boolean on = m.remove(id) == null;
        if (on) m.put(id, name);
        p(c).edit().putString("teams", new JSONObject(m).toString()).apply();
        return on;
    }

    /** О каких матчах уже напомнили. */
    static boolean once(Context c, String key) {
        String s = p(c).getString("sent", "");
        if (s.contains("," + key + ",")) return false;
        s = (s.isEmpty() ? "," : s) + key + ",";
        if (s.length() > 1500) s = s.substring(s.indexOf(',', s.length() - 1000));
        p(c).edit().putString("sent", s).apply();
        return true;
    }

    static void clear(Context c) { p(c).edit().clear().apply(); }
}
