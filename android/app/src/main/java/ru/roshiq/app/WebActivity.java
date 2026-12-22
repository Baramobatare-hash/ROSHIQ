package ru.roshiq.app;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.net.Uri;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.webkit.CookieManager;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebStorage;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;
import java.io.ByteArrayInputStream;
import java.nio.charset.StandardCharsets;
import java.util.Collections;

/** Большие справочные страницы ROSHIQ внутри приложения: без адресной строки, входа, счётчиков и чужих сайтов. */
public class WebActivity extends Activity {
    private static final String HOST = "roshiq.ru";
    // убираем шапку, подвал и всё, что относится к сайту и программе для Windows
    private static final String CSS = "#rqNav,.nav,footer.foot,.skip,.rqInstall,#windows,.returnRow,.returnLink,"
        + "a[href*='/account'],a[href*='/party'],a[href*='contest'],a[href*='event-api'],a[href*='releases/']{display:none!important}"
        + "body{padding-top:8px!important}";
    private WebView web;
    private ProgressBar bar;
    private LinearLayout stub;
    private boolean failed;

    static void open(Context c, String title, String path) {
        c.startActivity(new Intent(c, WebActivity.class).putExtra("title", title).putExtra("path", path));
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        String title = getIntent().getStringExtra("title"), path = getIntent().getStringExtra("path");
        if (path == null || !path.startsWith("/")) { finish(); return; }
        LinearLayout root = Ui.box(this, true);
        root.setBackgroundColor(Ui.BG);
        MainActivity.insets(root);

        LinearLayout head = Ui.box(this, false);
        TextView back = Ui.text(this, "←", 24, Ui.TEXT, false);
        back.setGravity(Gravity.CENTER);
        back.setContentDescription("Назад");
        Ui.tap(back, v -> goBack());
        int s = Ui.dp(this, 52);
        head.addView(back, Ui.lp(s, s, 0));
        head.addView(Ui.line(Ui.text(this, title, 18, Ui.TEXT, true)), Ui.lp(0, Ui.WRAP, 1));
        TextView share = Ui.text(this, "Поделиться", 14, Ui.ACCENT, true);
        share.setGravity(Gravity.CENTER);
        share.setPadding(Ui.dp(this, 14), 0, Ui.dp(this, 14), 0);
        Ui.tap(share, v -> share());
        head.addView(share, Ui.lp(Ui.WRAP, s, 0));
        root.addView(head, Ui.lp(Ui.FILL, s, 0));

        FrameLayout body = new FrameLayout(this);
        web = new WebView(this);
        web.setBackgroundColor(Ui.BG);
        WebSettings w = web.getSettings();
        w.setJavaScriptEnabled(true);
        w.setDomStorageEnabled(true);
        w.setAllowFileAccess(false);
        w.setAllowContentAccess(false);
        w.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        w.setUserAgentString(w.getUserAgentString() + " RoshiqAndroid/" + BuildInfo.VERSION);
        web.setWebViewClient(new Client());
        body.addView(web, new FrameLayout.LayoutParams(Ui.FILL, Ui.FILL));

        bar = new ProgressBar(this);
        body.addView(bar, new FrameLayout.LayoutParams(Ui.WRAP, Ui.WRAP, Gravity.CENTER));

        stub = Ui.box(this, true);
        stub.setGravity(Gravity.CENTER);
        int p = Ui.dp(this, 28);
        stub.setPadding(p, p, p, p);
        TextView no = Ui.text(this, "Нет связи", 22, Ui.TEXT, true);
        no.setGravity(Gravity.CENTER);
        TextView why = Ui.text(this, "Эта страница загружается из интернета. Ваши матчи и расписание турниров открываются и без него.", 16, Ui.DIM, false);
        why.setGravity(Gravity.CENTER);
        Ui.add(stub, no, 0);
        Ui.add(stub, why, 10);
        Ui.add(stub, Ui.button(this, "Повторить", true, v -> { failed = false; stub.setVisibility(View.GONE); web.reload(); }), 22);
        stub.setVisibility(View.GONE);
        body.addView(stub, new FrameLayout.LayoutParams(Ui.FILL, Ui.FILL));

        root.addView(body, Ui.lp(Ui.FILL, 0, 1));
        setContentView(root);
        web.setVisibility(View.INVISIBLE);
        if (state != null) web.restoreState(state); else web.loadUrl(russian(path));
    }

    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); if (web != null) web.saveState(b); }
    @Override protected void onPause() { super.onPause(); if (web != null) web.onPause(); }
    @Override protected void onResume() { super.onResume(); if (web != null) web.onResume(); }
    @Override protected void onDestroy() { if (web != null) web.destroy(); super.onDestroy(); }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() { goBack(); }
    private void goBack() { if (web != null && web.canGoBack() && !failed) web.goBack(); else finish(); }

    private void share() {
        String u = web.getUrl() == null ? Net.SITE : web.getUrl();
        startActivity(Intent.createChooser(new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, u), "Поделиться"));
    }

    /** Приложение на русском, а сайт выбирает язык по телефону: просим русский явно. */
    private static String russian(String path) {
        return russian(Uri.parse(Net.SITE + path));
    }
    private static String russian(Uri u) {
        return u.getQueryParameter("lang") != null ? u.toString() : u.buildUpon().appendQueryParameter("lang", "ru").build().toString();
    }

    /** Удаляет то, что страницы сохранили на телефоне. */
    static void clear() {
        WebStorage.getInstance().deleteAllData();
        CookieManager.getInstance().removeAllCookies(null);
    }

    private final class Client extends WebViewClient {
        @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
            Uri u = r.getUrl();
            String path = u.getPath() == null ? "/" : u.getPath();
            if (HOST.equals(u.getHost()) && "https".equals(u.getScheme())) {
                // вход, пати и конкурс есть только на сайте
                if (path.startsWith("/event-api") || path.startsWith("/account") || path.startsWith("/party") || path.startsWith("/contest")) return true;
                // ссылки внутри страниц тоже открываем на русском; переход по якорю той же страницы не трогаем
                String now = v.getUrl() == null ? "" : v.getUrl();
                if (!r.isForMainFrame() || u.getQueryParameter("lang") != null || path.equals(Uri.parse(now).getPath())) return false;
                v.loadUrl(russian(u));
                return true;
            }
            if ("https".equals(u.getScheme()) || "http".equals(u.getScheme()) || "mailto".equals(u.getScheme()))
                try { startActivity(new Intent(Intent.ACTION_VIEW, u)); } catch (ActivityNotFoundException e) { /* нечем открыть */ }
            return true;
        }
        @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) {
            Uri u = r.getUrl();
            String h = u.getHost() == null ? "" : u.getHost(), p = u.getPath() == null ? "" : u.getPath();
            // счётчики посещений и вход в приложении не работают
            boolean counter = h.equals("mc.yandex.ru") || h.endsWith(".mc.yandex.ru") || h.equals("mc.yandex.com") || h.equals("yastatic.net");
            if (counter) return empty(204, "No Content", "");
            if (h.equals(HOST) && p.startsWith("/event-api/")) return empty(401, "Unauthorized", "{}");
            return null;
        }
        private WebResourceResponse empty(int code, String reason, String body) {
            return new WebResourceResponse("application/json", "utf-8", code, reason, Collections.<String, String>emptyMap(), new ByteArrayInputStream(body.getBytes(StandardCharsets.UTF_8)));
        }
        @Override public void onPageStarted(WebView v, String url, Bitmap icon) { bar.setVisibility(View.VISIBLE); }
        @Override public void onPageCommitVisible(WebView v, String url) { dress(v); }
        @Override public void onPageFinished(WebView v, String url) { dress(v); }
        private void dress(WebView v) {
            v.evaluateJavascript("(function(){if(!document.getElementById('rqApp')){var s=document.createElement('style');s.id='rqApp';s.textContent=\"" + CSS + "\";document.head.appendChild(s)}})()",
                x -> { bar.setVisibility(View.GONE); if (!failed) v.setVisibility(View.VISIBLE); });
        }
        /** Если системе не хватило памяти на страницу, закрываем только её, а не всё приложение. */
        @Override public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) {
            if (web != null) { ((FrameLayout) web.getParent()).removeView(web); web.destroy(); web = null; }
            if (!isFinishing()) finish();
            return true;
        }
        @Override public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e) {
            if (!r.isForMainFrame()) return;
            failed = true;
            v.setVisibility(View.INVISIBLE);
            bar.setVisibility(View.GONE);
            stub.setVisibility(View.VISIBLE);
        }
    }
}
