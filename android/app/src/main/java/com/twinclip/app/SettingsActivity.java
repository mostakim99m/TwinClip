package com.twinclip.app;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.os.PowerManager;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.Switch;

public class SettingsActivity extends Activity {
    private LinearLayout col;

    @Override protected void onCreate(Bundle b) {
        Look.apply(this);
        super.onCreate(b);
        col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        ScrollView s = new ScrollView(this);
        s.setBackgroundColor(Look.bg);
        s.setClipToPadding(false);
        s.addView(col);
        setContentView(s);
        int g = Look.dp(this, 16);
        col.setPadding(g, 0, g, g);
        Look.edges(this, s, false, (t, bot) -> s.setPadding(0, t, 0, bot));
    }

    @Override protected void onResume() {
        super.onResume();
        Hub.screen = this::build;
        build();
    }

    @Override protected void onPause() { Hub.screen = null; super.onPause(); }

    private LinearLayout group;

    private void group() {
        group = new LinearLayout(this);
        group.setOrientation(LinearLayout.VERTICAL);
        group.setBackground(Look.box(this, Look.card, 0, 24));
        int p = Look.dp(this, 18);
        group.setPadding(p, Look.dp(this, 6), p, Look.dp(this, 6));
        col.addView(group, Look.lp(this, -1, -2, 0, 0, 0, 0, 12));
    }

    private void build() {
        col.removeAllViews();
        LinearLayout head = new LinearLayout(this);
        head.setGravity(Gravity.CENTER_VERTICAL);
        head.addView(Look.icon(this, R.drawable.ic_back, "Back", 0, Look.ink, v -> finish()), Look.lp(this, 48, 48, 0, -8, 0, 6, 0));
        head.addView(Look.text(this, "Settings", 24, true, Look.ink));
        col.addView(head, Look.lp(this, -1, -2, 0, 0, 10, 0, 12));

        boolean paired = Hub.paired();
        LinearLayout pc = new LinearLayout(this);
        pc.setGravity(Gravity.CENTER_VERTICAL);
        pc.setBackground(Look.box(this, Look.hero, 0, 24));
        int p = Look.dp(this, 18);
        pc.setPadding(p, p, p, p);
        LinearLayout w = new LinearLayout(this);
        w.setOrientation(LinearLayout.VERTICAL);
        w.addView(Look.text(this, "My PC", 18, true, Color.WHITE));
        w.addView(Look.text(this, !paired ? "Not set up yet" : Hub.route == Link.LAN ? "Connected on the same Wi-Fi" : Hub.route == Link.NET ? "Connected over the internet" : "Not connected", 14, false, Color.WHITE));
        pc.addView(w, Look.lp(this, 0, -2, 1, 0, 0, 10, 0));
        // white on the light theme; a quieter tint of the card on the dark one
        pc.addView(Look.button(this, paired ? "Disconnect" : "Connect", Look.dark ? Look.c(0x1d7a6b) : Color.WHITE, Look.dark ? Color.WHITE : Look.c(0x00594e), 0, v -> {
            if (!Hub.paired()) { startActivity(new Intent(this, PairActivity.class)); return; }
            new AlertDialog.Builder(this).setTitle("Disconnect this PC?").setMessage("You will need to scan the QR code to use it again.")
                    .setPositiveButton("Disconnect", (d, n) -> { Hub.unpair(); build(); }).setNegativeButton("Cancel", null).show();
        }), Look.lp(this, -2, 48, 0, 0, 0, 0, 0));
        col.addView(pc, Look.lp(this, -1, -2, 0, 0, 0, 0, 12));

        group();
        group.addView(Look.text(this, "Theme", 16, true, Look.ink), Look.lp(this, -1, -2, 0, 0, 10, 0, 8));
        LinearLayout th = new LinearLayout(this);
        String[] v = {"system", "light", "dark"}, n = {"System", "Light", "Dark"};
        for (int i = 0; i < 3; i++) {
            final String val = v[i];
            boolean on = Hub.prefs.getString("theme", "system").equals(val);
            th.addView(Look.button(this, n[i], on ? Look.fill : Look.bg, on ? Look.onFill : Look.ink, 0, x -> {
                Hub.prefs.edit().putString("theme", val).apply();
                recreate();
            }), Look.lp(this, 0, 48, 1, i == 0 ? 0 : 6, 0, 0, 0));
        }
        group.addView(th, Look.lp(this, -1, -2, 0, 0, 0, 0, 10));

        group();
        flip("Use the internet when away", "Off means the same Wi-Fi only", "net", Hub::applyRelay);
        flip("Use mobile data", "Only text is sent, so it uses very little", "data", Hub::applyRelay);
        String relay = Hub.prefs.getString("relay", "");
        group.addView(Look.text(this, relay.isEmpty() ? "No relay address yet. Add it in TwinClip on your PC and it arrives here by itself." : "Relay: " + relay, 14, false, Look.sub), Look.lp(this, -1, -2, 0, 0, 4, 0, 12));

        group();
        flip("Notify when text arrives", "It is copied either way", "alert", () -> { });
        flip("Clear history after 24 hours", "Pinned texts stay", "clear", () -> { Hub.trim(); build(); });
        final boolean daily = Hub.on("clear", true);
        final int[] sizes = {25, 50, 100, 200, 500};
        // one rule at a time: with the 24-hour clearing on, the count limit is off
        row("Keep the last", daily ? "Off while Clear history after 24 hours is on" : Hub.keep() + " texts. Older ones are removed, pinned texts stay.", "Change", x -> {
            String[] names = new String[sizes.length];
            int at = 2;
            for (int i = 0; i < sizes.length; i++) { names[i] = sizes[i] + " texts"; if (sizes[i] == Hub.keep()) at = i; }
            new AlertDialog.Builder(this).setTitle("Keep the last").setSingleChoiceItems(names, at, (d, k) -> {
                Hub.prefs.edit().putInt("keep", sizes[k]).apply();
                Hub.trim();
                d.dismiss();
                build();
            }).setNegativeButton("Cancel", null).show();
        });
        if (daily) {
            View keepRow = group.getChildAt(group.getChildCount() - 1);
            keepRow.setAlpha(0.45f);
            ((ViewGroup) keepRow).getChildAt(1).setEnabled(false);
        }

        group();
        boolean over = Settings.canDrawOverlays(this);
        row("Let Alt+V read this phone", over ? "Allowed. Works while the screen is unlocked." : "Experimental. Needs permission to display over other apps.", over ? "Change" : "Allow",
                x -> open(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName()))));
        boolean free = ((PowerManager) getSystemService(POWER_SERVICE)).isIgnoringBatteryOptimizations(getPackageName());
        row("Keep running in the background", free ? "Allowed. The battery saver leaves it alone." : "Without this the connection can drop when the screen is off.", free ? "Change" : "Allow",
                x -> open(free ? new Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)
                        : new Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + getPackageName()))));

        group();
        // Android needs a notification while TwinClip runs in the background; its channel can be hidden.
        row("Status notification", "Android shows it while TwinClip keeps the connection. Turn off \"Connection status\" to hide it.", "Open",
                x -> open(new Intent(Settings.ACTION_CHANNEL_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName())
                        .putExtra(Settings.EXTRA_CHANNEL_ID, "link")));
        row("All notifications", "Turn TwinClip's notifications on or off.", "Open",
                x -> open(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName())));

        col.addView(Look.button(this, "Clear history", Look.card, Look.danger, 0, x ->
                new AlertDialog.Builder(this).setTitle("Clear history?").setMessage("This deletes every text, including pinned ones.")
                        .setPositiveButton("Clear", (d, k) -> { Hub.items.clear(); Hub.save(); }).setNegativeButton("Cancel", null).show()), Look.lp(this, -1, 54, 0, 0, 0, 0, 0));

        // name and version on one line, then the developer
        android.widget.TextView about = Look.text(this, "TwinClip " + About.version(this), 14, true, Look.sub);
        about.setGravity(Gravity.CENTER);
        col.addView(about, Look.lp(this, -1, -2, 0, 0, 22, 0, 2));
        android.widget.TextView dev = Look.text(this, "Developed by Mostakim Alam", 13, false, Look.sub);
        dev.setGravity(Gravity.CENTER);
        col.addView(dev, Look.lp(this, -1, -2, 0, 0, 0, 0, 8));
    }

    private void open(Intent i) { try { startActivity(i); } catch (Exception e) { Hub.say("This phone could not open that screen"); } }

    private void add(String t, String note, View end) {
        LinearLayout r = new LinearLayout(this);
        r.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout w = new LinearLayout(this);
        w.setOrientation(LinearLayout.VERTICAL);
        w.addView(Look.text(this, t, 16, true, Look.ink));
        w.addView(Look.text(this, note, 14, false, Look.sub));
        r.addView(w, Look.lp(this, 0, -2, 1, 0, 11, 12, 11));
        r.addView(end, Look.lp(this, -2, 48, 0, 0, 0, 0, 0));
        group.addView(r);
    }

    private void row(String t, String note, String b, View.OnClickListener on) { add(t, note, Look.button(this, b, Look.bg, Look.ink, 0, on)); }

    private void flip(String t, String note, String key, Runnable then) {
        Switch s = new Switch(this);
        s.setChecked(Hub.on(key, true));
        s.setContentDescription(t);
        int[][] st = {{android.R.attr.state_checked}, {}};
        s.setThumbTintList(new ColorStateList(st, new int[]{Look.main, Look.c(0x9fb0ac)}));
        s.setTrackTintList(new ColorStateList(st, new int[]{Look.fill, Look.sub}));
        s.setOnCheckedChangeListener((x, on) -> { Hub.set(key, on); then.run(); });
        add(t, note, s);
    }
}
