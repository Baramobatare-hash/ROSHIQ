package ru.roshiq.app;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** После перезагрузки телефона будильники пропадают: ставим их заново по сохранённому расписанию. */
public class BootReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        if (!Intent.ACTION_BOOT_COMPLETED.equals(i.getAction())) return;
        if (Store.teams(c).isEmpty() || !Store.notify(c)) return;
        Context app = c.getApplicationContext();
        PendingResult done = goAsync();
        Net.run(() -> {
            try {
                Agenda.schedule(app);
                Net.Reply r = Net.load(app, Agenda.PATH);
                if (r.text != null) Agenda.remind(app, Agenda.parse(r.text));
            } catch (org.json.JSONException e) { /* сверка раз в час поправит */ }
            finally { done.finish(); }
        });
    }
}
