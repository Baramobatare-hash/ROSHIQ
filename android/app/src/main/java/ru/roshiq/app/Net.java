package ru.roshiq.app;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import java.io.*;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Запросы к roshiq.ru. Каждый удачный ответ сохраняется в кеше телефона, без сети показываем его. */
final class Net {
    static final String SITE = "https://roshiq.ru";
    private static final ExecutorService POOL = Executors.newFixedThreadPool(4);
    private static final Handler UI = new Handler(Looper.getMainLooper());

    static final class Reply {
        final String text;      // null — ни сети, ни сохранённой копии
        final boolean offline;  // показана сохранённая копия
        final long time;        // когда получены данные
        Reply(String text, boolean offline, long time) { this.text = text; this.offline = offline; this.time = time; }
    }
    interface Done { void got(Reply r); }

    static void get(Context c, String path, Done done) {
        Context app = c.getApplicationContext();
        POOL.execute(() -> { Reply r = load(app, path); UI.post(() -> done.got(r)); });
    }

    /** Блокирующий запрос: только из фонового потока. */
    static Reply load(Context c, String path) {
        File f = file(c, path);
        for (int i = 0; i < 2; i++) {
            try {
                byte[] b = fetch(path);
                String s = new String(b, StandardCharsets.UTF_8);
                File t = File.createTempFile("net", null, c.getCacheDir());
                try (OutputStream o = new FileOutputStream(t)) { o.write(b); }
                if (!t.renameTo(f)) t.delete();
                return new Reply(s, false, System.currentTimeMillis());
            } catch (IOException e) { Log.w("ROSHIQ", "net: " + e.getClass().getSimpleName()); /* ещё одна попытка, потом сохранённая копия */ }
        }
        if (!f.exists()) return new Reply(null, true, 0);
        try (InputStream in = new FileInputStream(f)) {
            return new Reply(new String(all(in), StandardCharsets.UTF_8), true, f.lastModified());
        } catch (IOException e) { return new Reply(null, true, 0); }
    }

    static byte[] fetch(String path) throws IOException {
        HttpURLConnection h = (HttpURLConnection) new URL(SITE + path).openConnection();
        h.setConnectTimeout(9000);
        h.setReadTimeout(20000);
        h.setRequestProperty("User-Agent", "RoshiqAndroid/" + BuildInfo.VERSION);
        try {
            if (h.getResponseCode() != 200) throw new IOException("HTTP " + h.getResponseCode());
            try (InputStream in = h.getInputStream()) { return all(in); }
        } finally { h.disconnect(); }
    }

    private static byte[] all(InputStream in) throws IOException {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        byte[] b = new byte[16384];
        for (int n; (n = in.read(b)) > 0; ) {
            o.write(b, 0, n);
            if (o.size() > 12 * 1024 * 1024) throw new IOException("too big");
        }
        return o.toByteArray();
    }

    private static File file(Context c, String path) {
        return new File(c.getCacheDir(), "q" + Integer.toHexString(path.hashCode()) + "_" + path.length() + ".json");
    }

    static void clear(Context c) {
        File[] all = c.getCacheDir().listFiles();
        if (all != null) for (File f : all) if (f.isFile()) f.delete();
    }

    static void run(Runnable r) { POOL.execute(r); }
    static void ui(Runnable r) { UI.post(r); }
}
