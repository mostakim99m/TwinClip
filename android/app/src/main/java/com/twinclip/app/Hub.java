package com.twinclip.app;

import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.SharedPreferences;
import android.net.ConnectivityManager;
import android.net.NetworkCapabilities;
import android.os.Handler;
import android.os.Looper;
import android.widget.Toast;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONArray;
import org.json.JSONObject;

/** The one place that holds the connection, the settings and the history. Used from the main thread. */
final class Hub {
    static final class Item { String text; boolean mine, pinned; long at; }

    static final int MAX = 200000;
    static Context app;
    static SharedPreferences prefs;
    static final Handler main = new Handler(Looper.getMainLooper());
    static final List<Item> items = new ArrayList<>();
    static Runnable screen;
    static int route;
    private static Link link;
    private static int turn;
    private static long lastSend;
    private static final List<String> early = new ArrayList<>();

    static void init(Context c) {
        if (app != null) return;
        app = c.getApplicationContext();
        prefs = app.getSharedPreferences("twinclip", Context.MODE_PRIVATE);
        try {
            JSONArray a = new JSONArray(prefs.getString("items", "[]"));
            for (int i = 0; i < a.length(); i++) {
                JSONObject o = a.getJSONObject(i);
                Item it = new Item();
                it.text = o.getString("t"); it.mine = o.getBoolean("m"); it.pinned = o.getBoolean("p"); it.at = o.getLong("a");
                items.add(it);
            }
        } catch (Exception ignored) { }
        trim();
    }

    static boolean on(String k, boolean d) { return prefs.getBoolean(k, d); }
    static void set(String k, boolean v) { prefs.edit().putBoolean(k, v).apply(); }
    static boolean paired() { return !prefs.getString("code", "").isEmpty(); }

    // ---------- connection ----------

    static void connect() {
        if (link != null || !paired()) return;
        final int mine = ++turn;
        final String code = prefs.getString("code", ""), relay = relayNow();
        new Thread(() -> {
            try {
                final Crypto c = new Crypto(code); // slow on purpose, so not on the main thread
                main.post(() -> {
                    if (mine != turn || link != null) return;
                    link = new Link(c, relay, events(mine));
                    link.start();
                    for (String t : early) link.sendText(t);
                    early.clear();
                });
            } catch (Exception e) {
                main.post(() -> say("That pairing code could not be used"));
            }
        }).start();
    }

    static void disconnect() {
        turn++;
        if (link != null) link.stop();
        link = null;
        route = Link.OFF;
        refresh();
    }

    private static Link.Events events(final int mine) {
        return new Link.Events() {
            private void ui(Runnable r) { main.post(() -> { if (mine == turn) r.run(); }); }
            public void onText(String t) {
                ui(() -> {
                    add(t, false);
                    setClip(t);
                    if (on("alert", true)) LinkService.arrived(t);
                });
            }
            public void onWant() { ui(() -> Overlay.readClip(app, t -> { if (link != null) link.reply(t); })); }
            public void onStatus(int r) { ui(() -> { route = r; refresh(); LinkService.update(); }); }
            public void onRelay(String u) {
                ui(() -> {
                    if (u.equals(prefs.getString("relay", "")) || !u.startsWith("https://")) return;
                    prefs.edit().putString("relay", u).apply();
                    applyRelay();
                });
            }
            public void onDelivered(String t) {
                ui(() -> { if (System.currentTimeMillis() - lastSend < 8000) say("Delivered to your PC"); });
            }
        };
    }

    /** Relay address to use right now, or empty when the settings say to stay off this network. */
    private static String relayNow() {
        if (!on("net", true) || (cellular() && !on("data", true))) return "";
        return prefs.getString("relay", "");
    }

    static void applyRelay() { if (link != null) link.setRelay(relayNow()); }

    private static boolean cellular() {
        try {
            ConnectivityManager m = (ConnectivityManager) app.getSystemService(Context.CONNECTIVITY_SERVICE);
            NetworkCapabilities c = m.getNetworkCapabilities(m.getActiveNetwork());
            return c != null && c.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR);
        } catch (Exception e) { return false; }
    }

    static void networkChanged() {
        if (link == null) { connect(); return; }
        if (cellular()) link.dropLan();
        applyRelay();
        link.kick();
    }

    /** Screen came on or the wake-up alarm rang. */
    static void poke() {
        if (link == null) connect();
        else if (route == Link.OFF) link.kick();
    }

    static void pair(String code, String relay) {
        disconnect();
        SharedPreferences.Editor e = prefs.edit().putString("code", Crypto.normalize(code));
        if (relay.startsWith("https://")) e.putString("relay", relay);
        e.apply();
        LinkService.start(app);
        connect();
        shareShortcut();
    }

    static void unpair() {
        disconnect();
        early.clear();
        prefs.edit().remove("code").apply();
        LinkService.stop(app);
        shareShortcut();
    }

    // ---------- text ----------

    static boolean send(String t) {
        if (t == null || t.trim().isEmpty()) { say("There is no text to send"); return false; }
        if (t.length() > MAX) { say("That text is too long. The limit is 200,000 characters."); return false; }
        if (!paired()) { say("Connect your PC first"); return false; }
        // the PC already has it when it is the newest text either way (sent from here or come from the PC)
        if (!items.isEmpty() && items.get(0).text.equals(t)) { say("Already on your PC"); return true; }
        add(t, true);
        lastSend = System.currentTimeMillis();
        if (link != null) link.sendText(t); else { early.add(t); LinkService.start(app); connect(); }
        if (route == Link.OFF) say("It will be sent when your PC connects");
        return true;
    }

    static void setClip(String t) {
        try { ((ClipboardManager) app.getSystemService(Context.CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("TwinClip", t)); }
        catch (Exception e) { say("Could not copy. Open TwinClip and copy it from there."); }
    }

    /** Only works while one of our windows has the focus. That is Android's rule. */
    static String getClip(Context c) {
        try {
            ClipData d = ((ClipboardManager) c.getSystemService(Context.CLIPBOARD_SERVICE)).getPrimaryClip();
            if (d == null || d.getItemCount() == 0) return "";
            CharSequence s = d.getItemAt(0).coerceToText(c);
            return s == null ? "" : s.toString();
        } catch (Exception e) { return ""; }
    }

    static void add(String t, boolean mine) {
        Item it = new Item();
        it.text = t; it.mine = mine; it.at = System.currentTimeMillis();
        for (int i = items.size() - 1; i >= 0; i--)
            if (items.get(i).text.equals(t)) { it.pinned |= items.get(i).pinned; items.remove(i); }
        items.add(0, it);
        trim();
        refresh();
    }

    /** How many texts the history keeps (pinned ones always stay). Settings > Keep the last. */
    static int keep() { return prefs.getInt("keep", 100); }

    static void trim() {
        long old = System.currentTimeMillis() - 86400000L;
        int keep = keep();
        for (int i = items.size() - 1; i >= 0; i--)
            if (!items.get(i).pinned && (items.size() > keep || (on("clear", true) && items.get(i).at < old))) items.remove(i);
        save();
    }

    /** "My PC" in the top row of the share sheet (Android 10+), while a PC is paired. */
    static void shareShortcut() {
        if (android.os.Build.VERSION.SDK_INT < 29) return;
        try {
            android.content.pm.ShortcutManager sm = app.getSystemService(android.content.pm.ShortcutManager.class);
            if (!paired()) { sm.removeAllDynamicShortcuts(); return; }
            java.util.Set<String> cat = new java.util.HashSet<>();
            cat.add("com.twinclip.app.category.SEND_TO_PC");
            android.content.pm.ShortcutInfo.Builder b = new android.content.pm.ShortcutInfo.Builder(app, "pc")
                    .setShortLabel("My PC").setLongLabel("Send to my PC")
                    .setIcon(android.graphics.drawable.Icon.createWithResource(app, R.drawable.ic_launcher))
                    .setCategories(cat)
                    .setIntent(new android.content.Intent(android.content.Intent.ACTION_SEND).setClass(app, ClipActivity.class).setType("text/plain"));
            if (android.os.Build.VERSION.SDK_INT >= 30) b.setLongLived(true);
            sm.setDynamicShortcuts(java.util.Collections.singletonList(b.build()));
        } catch (Exception ignored) { }
    }

    static void save() {
        JSONArray a = new JSONArray();
        try {
            for (Item it : items) a.put(new JSONObject().put("t", it.text).put("m", it.mine).put("p", it.pinned).put("a", it.at));
        } catch (Exception ignored) { }
        prefs.edit().putString("items", a.toString()).apply();
    }

    static void refresh() { if (screen != null) screen.run(); }
    /** Toasts only work on the main thread; from any other one this crashed the app. */
    static void say(String s) {
        if (Looper.myLooper() == Looper.getMainLooper()) Toast.makeText(app, s, Toast.LENGTH_SHORT).show();
        else main.post(() -> Toast.makeText(app, s, Toast.LENGTH_SHORT).show());
    }

    static void keepCrash(Thread t, Throwable e) {
        try {
            java.io.StringWriter w = new java.io.StringWriter();
            e.printStackTrace(new java.io.PrintWriter(w));
            String s = "TwinClip " + About.version(app) + ", Android " + android.os.Build.VERSION.RELEASE + ", thread " + t.getName() + "\n" + w;
            prefs.edit().putString("crash", s.length() > 6000 ? s.substring(0, 6000) : s).commit();   // commit: the process ends next
        } catch (Throwable ignored) { }
    }
}
