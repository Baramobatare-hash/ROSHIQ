package ru.roshiq.app;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

public class MatchAlarm extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        String t = i.getStringExtra("title"), e = i.getStringExtra("event");
        String[] teams = i.getStringArrayExtra("teams");
        if (t != null && teams != null) Agenda.show(c, i.getLongExtra("id", 0), t, e == null ? "" : e, i.getLongExtra("at", 0), teams);
    }
}
