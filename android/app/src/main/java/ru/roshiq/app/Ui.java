package ru.roshiq.app;

import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.text.TextUtils;
import android.util.LruCache;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.Calendar;
import java.util.Date;
import java.util.Locale;

/** Внешний вид: чёрный фон, оранжевый акцент — как на сайте. */
final class Ui {
    static final int BG = 0xFF0A0A0B, CARD = 0xFF161617, LINE = 0xFF2A2A2C, TEXT = 0xFFF3F1EE, DIM = 0xFFA7A29B, ACCENT = 0xFFFF8A3D, GREEN = 0xFF5BD98A, RED = 0xFFFF6B5E;
    static final int FILL = ViewGroup.LayoutParams.MATCH_PARENT, WRAP = ViewGroup.LayoutParams.WRAP_CONTENT;
    static final Locale RU = new Locale("ru", "RU");

    static int dp(Context c, float v) { return Math.round(v * c.getResources().getDisplayMetrics().density); }

    static TextView text(Context c, String s, float sp, int color, boolean bold) {
        TextView t = new TextView(c);
        t.setText(s); t.setTextSize(sp); t.setTextColor(color);
        if (bold) t.setTypeface(Typeface.create("sans-serif-medium", Typeface.BOLD));
        return t;
    }
    static TextView line(TextView t) { t.setSingleLine(true); t.setEllipsize(TextUtils.TruncateAt.END); return t; }

    static LinearLayout box(Context c, boolean vertical) {
        LinearLayout l = new LinearLayout(c);
        l.setOrientation(vertical ? LinearLayout.VERTICAL : LinearLayout.HORIZONTAL);
        if (!vertical) l.setGravity(Gravity.CENTER_VERTICAL);
        return l;
    }
    static LinearLayout.LayoutParams lp(int w, int h, float weight) { return new LinearLayout.LayoutParams(w, h, weight); }

    static LinearLayout card(Context c, boolean vertical) {
        LinearLayout l = box(c, vertical);
        int p = dp(c, 14);
        l.setPadding(p, p, p, p);
        l.setBackground(shape(c, CARD, LINE, 16));
        return l;
    }
    static GradientDrawable shape(Context c, int fill, int stroke, float r) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(fill); g.setCornerRadius(dp(c, r));
        if (stroke != 0) g.setStroke(Math.max(1, dp(c, 1)), stroke);
        return g;
    }
    static void tap(View v, View.OnClickListener l) {
        v.setBackground(new RippleDrawable(ColorStateList.valueOf(0x33FF8A3D), v.getBackground(), v.getBackground() == null ? shape(v.getContext(), 0xFFFFFFFF, 0, 12) : null));
        v.setOnClickListener(l);
    }
    static TextView button(Context c, String s, boolean main, View.OnClickListener l) {
        TextView t = text(c, s, 16, main ? 0xFF1A0D04 : TEXT, true);
        t.setGravity(Gravity.CENTER);
        t.setMinHeight(dp(c, 50));
        t.setPadding(dp(c, 18), dp(c, 8), dp(c, 18), dp(c, 8));
        t.setBackground(shape(c, main ? ACCENT : CARD, main ? 0 : LINE, 14));
        tap(t, l);
        return t;
    }
    static void add(LinearLayout to, View v, int top) {
        LinearLayout.LayoutParams p = lp(FILL, WRAP, 0);
        p.topMargin = dp(to.getContext(), top);
        to.addView(v, p);
    }

    static String time(long at) { return new SimpleDateFormat("HH:mm", RU).format(new Date(at)); }
    static String day(long at) {
        Calendar a = Calendar.getInstance(), b = Calendar.getInstance();
        b.setTimeInMillis(at);
        String d = new SimpleDateFormat("d MMMM", RU).format(new Date(at));
        if (same(a, b)) return "Сегодня, " + d;
        a.add(Calendar.DATE, 1);
        if (same(a, b)) return "Завтра, " + d;
        a.add(Calendar.DATE, -2);
        if (same(a, b)) return "Вчера, " + d;
        String w = new SimpleDateFormat("EEEE", RU).format(new Date(at));
        return w.substring(0, 1).toUpperCase(RU) + w.substring(1) + ", " + d;
    }
    private static boolean same(Calendar a, Calendar b) { return a.get(Calendar.YEAR) == b.get(Calendar.YEAR) && a.get(Calendar.DAY_OF_YEAR) == b.get(Calendar.DAY_OF_YEAR); }

    static String plural(long n, String one, String few, String many) {
        long a = n % 10, b = n % 100;
        return n + " " + (a == 1 && b != 11 ? one : a >= 2 && a <= 4 && (b < 12 || b > 14) ? few : many);
    }

    // ---------- картинки с сайта: память, затем диск, затем сеть
    private static final LruCache<String, Bitmap> PICS = new LruCache<>(150);
    static void image(ImageView v, String path) {
        v.setTag(path);
        Bitmap b = PICS.get(path);
        v.setImageBitmap(b);
        if (b != null) return;
        Context c = v.getContext().getApplicationContext();
        Net.run(() -> {
            File f = new File(c.getCacheDir(), "p" + Integer.toHexString(path.hashCode()) + ".png");
            Bitmap got = f.exists() ? BitmapFactory.decodeFile(f.getPath()) : null;
            if (got == null) try {
                byte[] raw = Net.fetch(path);
                got = BitmapFactory.decodeByteArray(raw, 0, raw.length);
                if (got != null) try (OutputStream o = new FileOutputStream(f)) { o.write(raw); }
            } catch (IOException e) { /* без картинки список всё равно читается */ }
            Bitmap ready = got;
            if (ready != null) Net.ui(() -> { PICS.put(path, ready); if (path.equals(v.getTag())) v.setImageBitmap(ready); });
        });
    }
}
