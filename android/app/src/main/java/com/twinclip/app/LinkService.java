package com.twinclip.app;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkRequest;
import android.net.wifi.WifiManager;
import android.os.IBinder;
import android.os.SystemClock;

/** Keeps the connection alive while the app is not on screen. */
public class LinkService extends Service {
    private static LinkService me;
    private WifiManager.MulticastLock lock;
    private ConnectivityManager.NetworkCallback net;
    private BroadcastReceiver screen;
    private final Runnable changed = Hub::networkChanged;

    static void start(Context c) {
        if (me != null) return;
        // Android refuses this from the background; the connection still runs while the app is open.
        try { Compat.startService(c, new Intent(c, LinkService.class)); } catch (Exception ignored) { }
    }

    static void stop(Context c) { c.stopService(new Intent(c, LinkService.class)); }

    static void update() { if (me != null) Compat.manager(me).notify(1, me.ongoing()); }

    static void arrived(String t) {
        Notification n = Compat.builder(Hub.app, "text").setSmallIcon(R.drawable.ic_twinclip).setContentTitle("New text from your PC")
                .setContentText(t.length() > 200 ? t.substring(0, 200) : t).setAutoCancel(true)
                .setVisibility(Notification.VISIBILITY_PRIVATE).setContentIntent(open(MainActivity.class)).build();
        Compat.manager(Hub.app).notify(2, n);
    }

    private static PendingIntent open(Class<?> c) {
        return PendingIntent.getActivity(Hub.app, 0, new Intent(Hub.app, c).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE);
    }

    private Notification ongoing() {
        int r = Hub.route;
        return Compat.builder(this, "link").setSmallIcon(R.drawable.ic_twinclip).setOngoing(true).setShowWhen(false)
                .setContentTitle(r == Link.LAN ? "PC connected on the same Wi-Fi" : r == Link.NET ? "PC connected over the internet" : "PC not connected")
                .setContentIntent(open(MainActivity.class))
                .addAction(new Notification.Action.Builder(null, "Send copied text", open(ClipActivity.class)).build()).build();
    }

    @Override public void onCreate() {
        super.onCreate();
        me = this;
        Compat.channels(this);
        Compat.foreground(this, 1, ongoing());
        // Without this many phones drop the PC's "who is there" broadcast.
        lock = ((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE)).createMulticastLock("twinclip");
        lock.setReferenceCounted(false);
        lock.acquire();
        net = new ConnectivityManager.NetworkCallback() {
            @Override public void onAvailable(Network n) { soon(); }
            @Override public void onLost(Network n) { soon(); }
        };
        ((ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE)).registerNetworkCallback(
                new NetworkRequest.Builder().addCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET).build(), net);
        screen = new BroadcastReceiver() { @Override public void onReceive(Context c, Intent i) { Hub.poke(); } };
        registerReceiver(screen, new IntentFilter(Intent.ACTION_SCREEN_ON));
        alarm(this);
        Hub.connect();
    }

    private static void soon() {
        Hub.main.post(() -> { if (me != null) { Hub.main.removeCallbacks(me.changed); Hub.main.postDelayed(me.changed, 1000); } });
    }

    /** A nudge now and then, because a sleeping phone does not run timers. */
    static void alarm(Context c) {
        PendingIntent p = PendingIntent.getBroadcast(c, 0, new Intent(c, WakeReceiver.class), PendingIntent.FLAG_IMMUTABLE);
        ((AlarmManager) c.getSystemService(ALARM_SERVICE)).setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + 15 * 60000L, p);
    }

    @Override public int onStartCommand(Intent i, int f, int id) {
        if (!Hub.paired()) stopSelf();
        return START_STICKY;
    }

    /** Swiped away from the recent apps: some phones then stop the service too, so it comes back in a moment. */
    @Override public void onTaskRemoved(Intent root) {
        if (Hub.paired()) {
            PendingIntent p = PendingIntent.getBroadcast(this, 1, new Intent(this, WakeReceiver.class), PendingIntent.FLAG_IMMUTABLE);
            ((AlarmManager) getSystemService(ALARM_SERVICE)).setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + 1500, p);
        }
        super.onTaskRemoved(root);
    }

    @Override public void onDestroy() {
        me = null;
        try { lock.release(); } catch (Exception ignored) { }
        try { ((ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE)).unregisterNetworkCallback(net); } catch (Exception ignored) { }
        try { unregisterReceiver(screen); } catch (Exception ignored) { }
        super.onDestroy();
    }

    @Override public IBinder onBind(Intent i) { return null; }
}
