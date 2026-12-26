package com.setu.app;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** Phone restarted, app updated, or the periodic nudge. */
public class WakeReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        Hub.init(c);
        if (!Hub.paired()) return;
        SetuService.start(c);
        SetuService.alarm(c);
        Hub.trim();
        Hub.poke();
    }
}
