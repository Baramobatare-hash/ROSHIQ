package ru.roshiq.app;

import android.app.job.JobParameters;
import android.app.job.JobService;

/** Фоновая сверка расписания турниров. */
public class AgendaJob extends JobService {
    @Override public boolean onStartJob(JobParameters p) {
        Net.run(() -> {
            Net.Reply r = Net.load(this, Agenda.PATH);
            try { if (r.text != null) Agenda.remind(this, Agenda.parse(r.text)); }
            catch (org.json.JSONException e) { /* следующая сверка через час */ }
            jobFinished(p, false);
        });
        return true;
    }
    @Override public boolean onStopJob(JobParameters p) { return true; }
}
