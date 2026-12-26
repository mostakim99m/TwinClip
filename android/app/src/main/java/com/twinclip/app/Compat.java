package com.twinclip.app;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;

/** The few calls that differ between Android versions. */
final class Compat {
    static NotificationManager manager(Context c) { return (NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE); }

    static void channels(Context c) {
        manager(c).createNotificationChannel(new NotificationChannel("link", "Connection status", NotificationManager.IMPORTANCE_LOW));
        manager(c).createNotificationChannel(new NotificationChannel("text", "Text from your PC", NotificationManager.IMPORTANCE_DEFAULT));
    }

    static Notification.Builder builder(Context c, String channel) { return new Notification.Builder(c, channel); }

    static void startService(Context c, Intent i) { c.startForegroundService(i); }

    static void foreground(Service s, int id, Notification n) {
        if (Build.VERSION.SDK_INT >= 29) s.startForeground(id, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE);
        else s.startForeground(id, n);
    }
}
