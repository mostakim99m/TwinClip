package com.twinclip.app;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.os.Build;
import android.os.Bundle;
import android.text.Editable;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.HorizontalScrollView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

/** The newest text on a large card, the rest below it, and a box at the bottom to send from. */
public class MainActivity extends Activity {
    private static final String[] FILTERS = {"All", "From PC", "From phone", "Pinned"};
    private LinearLayout rows;
    private TextView status;
    private View dot;
    private EditText msg, find;
    private final Button[] chips = new Button[4];
    private int filter;
    private String theme;
    private Hub.Item copied;

    @Override protected void onCreate(Bundle b) {
        Look.apply(this);
        super.onCreate(b);
        theme = Hub.prefs.getString("theme", "system");
        if (b != null) filter = b.getInt("filter");
        int g = Look.dp(this, 16);
        LinearLayout page = new LinearLayout(this);
        page.setOrientation(LinearLayout.VERTICAL);
        page.setBackgroundColor(Look.bg);

        LinearLayout head = new LinearLayout(this);
        head.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout names = new LinearLayout(this);
        names.setOrientation(LinearLayout.VERTICAL);
        names.addView(Look.text(this, "My PC", 22, true, Look.ink));
        LinearLayout st = new LinearLayout(this);
        st.setGravity(Gravity.CENTER_VERTICAL);
        dot = new View(this);
        st.addView(dot, Look.lp(this, 8, 8, 0, 0, 1, 7, 0));
        status = Look.text(this, "", 14, false, Look.sub);
        st.addView(status);
        names.addView(st);
        head.addView(names, Look.lp(this, 0, -2, 1, 4, 0, 8, 0));
        head.addView(Look.icon(this, R.drawable.ic_find, "Search", 0, Look.ink, v -> toggleFind()), Look.lp(this, 48, 48, 0, 0, 0, 0, 0));
        head.addView(Look.icon(this, R.drawable.ic_settings, "Settings", 0, Look.ink, v -> startActivity(new Intent(this, SettingsActivity.class))), Look.lp(this, 48, 48, 0, 0, 0, 0, 0));
        page.addView(head, Look.lp(this, -1, -2, 0, 16, 12, 8, 0));

        find = Look.field(this, "Search");
        find.setSingleLine(true);
        find.setVisibility(View.GONE);
        find.addTextChangedListener(new TextWatcher() {
            public void beforeTextChanged(CharSequence s, int a, int c, int d) { }
            public void onTextChanged(CharSequence s, int a, int c, int d) { }
            public void afterTextChanged(Editable e) { if (rows != null) fill(); }
        });
        page.addView(find, Look.lp(this, -1, 50, 0, 16, 10, 16, 0));

        LinearLayout bar = new LinearLayout(this);
        bar.setPadding(g, 0, g, 0);
        for (int i = 0; i < 4; i++) {
            final int n = i;
            chips[i] = Look.button(this, FILTERS[i], Look.card, Look.ink, 0, v -> { filter = n; paintChips(); fill(); });
            chips[i].setTextSize(15);
            bar.addView(chips[i], Look.lp(this, -2, 46, 0, 0, 0, 8, 0));
        }
        paintChips();
        HorizontalScrollView hs = new HorizontalScrollView(this);
        hs.setHorizontalScrollBarEnabled(false);
        hs.addView(bar);
        page.addView(hs, Look.lp(this, -1, -2, 0, 0, 14, 0, 14));

        rows = new LinearLayout(this);
        rows.setOrientation(LinearLayout.VERTICAL);
        rows.setPadding(g, 0, g, Look.dp(this, 6));
        ScrollView s = new ScrollView(this);
        s.setVerticalScrollBarEnabled(false);
        s.addView(rows);
        page.addView(s, Look.lp(this, -1, 0, 1, 0, 0, 0, 0));

        LinearLayout send = new LinearLayout(this);
        send.setGravity(Gravity.CENTER_VERTICAL);
        send.setBackground(Look.box(this, Look.card, 0, 32));
        send.setElevation(Look.dp(this, 4));
        int p = Look.dp(this, 6);
        send.setPadding(p, p, p, p);
        msg = Look.field(this, "Type, or send copied text");
        msg.setBackground(null);
        msg.setMaxLines(5);
        send.addView(msg, Look.lp(this, 0, -2, 1, 0, 0, 0, 0));
        send.addView(Look.icon(this, R.drawable.ic_send, "Send to PC", Look.fill, Look.onFill, v -> send()), Look.lp(this, 52, 52, 0, 4, 0, 0, 0));
        page.addView(send, Look.lp(this, -1, -2, 0, 16, 8, 16, 14));

        setContentView(page);
        Look.edges(this, page, false, (t, bot) -> page.setPadding(0, t, 0, bot));
        page.setFocusableInTouchMode(true); // so the keyboard stays away until it is wanted
        page.requestFocus();
        if (!Hub.paired() && b == null) startActivity(new Intent(this, PairActivity.class));
    }

    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putInt("filter", filter); }

    @Override protected void onResume() {
        super.onResume();
        if (!theme.equals(Hub.prefs.getString("theme", "system"))) { recreate(); return; }
        Hub.screen = this::show;
        showCrash();
        if (Hub.paired()) { LinkService.start(this); Hub.poke(); Hub.shareShortcut(); }
        if (Hub.paired()) About.firstRun(this);   // after pairing, not behind the pairing screen
        Hub.trim();
        show();
        if (Build.VERSION.SDK_INT >= 33 && Hub.paired() && !Hub.on("asked", false)
                && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED) {
            Hub.set("asked", true);
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 1);
        }
    }

    /** After a crash: what happened, with a button to copy it for the developer. */
    private void showCrash() {
        final String c = Hub.prefs.getString("crash", "");
        if (c.isEmpty()) return;
        Hub.prefs.edit().remove("crash").apply();
        new android.app.AlertDialog.Builder(this).setTitle("TwinClip had a problem")
                .setMessage("Copy these details and send them to the developer, so the cause can be fixed.\n\n" + (c.length() > 1500 ? c.substring(0, 1500) + "…" : c))
                .setPositiveButton("Copy details", (d, w) -> { Hub.setClip(c); Hub.say("Copied"); })
                .setNegativeButton("Close", null).show();
    }

    @Override protected void onPause() { Hub.screen = null; super.onPause(); }

    /** With nothing typed, the arrow sends what was copied last. */
    private void send() {
        String t = msg.getText().toString();
        if (t.trim().isEmpty()) Hub.send(Hub.getClip(this));
        else if (Hub.send(t)) msg.setText("");
    }

    private void toggleFind() {
        InputMethodManager im = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
        if (find.getVisibility() == View.VISIBLE) {
            find.setText("");
            find.setVisibility(View.GONE);
            im.hideSoftInputFromWindow(find.getWindowToken(), 0);
        } else {
            find.setVisibility(View.VISIBLE);
            find.requestFocus();
            im.showSoftInput(find, 0);
        }
    }

    private void paintChips() {
        for (int i = 0; i < 4; i++) {
            Look.paint(chips[i], i == filter ? Look.ink : Look.card, i == filter ? Look.bg : Look.ink, 0);
            chips[i].setSelected(i == filter);
        }
    }

    private void show() {
        int r = Hub.route;
        dot.setBackground(Look.box(this, Look.dot(r), 0, 4));
        status.setText(!Hub.paired() ? "Not set up yet" : r == Link.LAN ? "Connected on the same Wi-Fi" : r == Link.NET ? "Connected over the internet" : "Not connected");
        fill();
    }

    private void fill() {
        rows.removeAllViews();
        String q = find.getText().toString().toLowerCase(Locale.ROOT);
        boolean large = q.isEmpty() && filter != 3;
        List<Hub.Item> l = new ArrayList<>(), pinned = new ArrayList<>(), rest = new ArrayList<>();
        for (Hub.Item i : Hub.items) {
            if ((filter == 1 && i.mine) || (filter == 2 && !i.mine) || (filter == 3 && !i.pinned) || !i.text.toLowerCase(Locale.ROOT).contains(q)) continue;
            if (large && l.isEmpty()) l.add(i); // the newest one
            else (i.pinned ? pinned : rest).add(i);
        }
        l.addAll(pinned);
        l.addAll(rest);
        if (l.isEmpty()) {
            boolean setUp = Hub.paired();
            TextView t = Look.text(this, !setUp ? "Connect your PC to start." : !q.isEmpty() ? "No text matches your search." : filter == 3 ? "Pin a text to keep it here."
                    : "Nothing here yet. On your PC, select text and press Alt+C.", 16, false, Look.sub);
            int p = Look.dp(this, 20);
            t.setPadding(p, p, p, p);
            t.setBackground(Look.box(this, Look.card, 0, 24));
            rows.addView(t, Look.lp(this, -1, -2, 0, 0, 0, 0, 10));
            if (!setUp) rows.addView(Look.button(this, "Scan QR code", Look.fill, Look.onFill, 0, v -> startActivity(new Intent(this, PairActivity.class))), Look.lp(this, -1, 54, 0, 0, 0, 0, 0));
            return;
        }
        for (int n = 0; n < l.size(); n++) rows.addView(card(l.get(n), large && n == 0), Look.lp(this, -1, -2, 0, 0, 0, 0, 10));
    }

    private View card(final Hub.Item i, boolean large) {
        int ink = large ? Color.WHITE : Look.ink, sub = large ? Color.WHITE : Look.sub;
        LinearLayout c = new LinearLayout(this);
        c.setOrientation(LinearLayout.VERTICAL);
        c.setBackground(Look.box(this, large ? Look.hero : Look.card, 0, 24));
        c.setPadding(Look.dp(this, 18), Look.dp(this, 14), Look.dp(this, 18), Look.dp(this, 4));
        LinearLayout top = new LinearLayout(this);
        top.addView(Look.text(this, i.mine ? "From phone" : "From PC", 14, true, ink), Look.lp(this, 0, -2, 1, 0, 0, 0, 0));
        top.addView(Look.text(this, Look.ago(i.at), 14, false, sub));
        c.addView(top);
        TextView t = Look.text(this, i.text.length() > 600 ? i.text.substring(0, 600) : i.text, large ? 23 : 17, large, ink);
        t.setMaxLines(large ? 5 : 2);
        t.setEllipsize(TextUtils.TruncateAt.END);
        c.addView(t, Look.lp(this, -1, -2, 0, 0, 5, 0, 2));
        LinearLayout act = new LinearLayout(this);
        act.addView(action(copied == i ? "Copied" : "Copy", R.drawable.ic_copy, ink, v -> {
            Hub.setClip(i.text);
            copied = i;
            ((Button) v).setText("Copied");
            Hub.main.postDelayed(() -> { if (copied == i) copied = null; ((Button) v).setText("Copy"); }, 1200);
        }), Look.lp(this, -2, 48, 0, -12, 0, 4, 0));
        act.addView(action(i.pinned ? "Unpin" : "Pin", i.pinned ? R.drawable.ic_pinned : R.drawable.ic_pin, ink, v -> { i.pinned = !i.pinned; Hub.save(); fill(); }), Look.lp(this, -2, 48, 0, 0, 0, 0, 0));
        c.addView(act);
        c.setOnLongClickListener(v -> { menu(i); return true; });
        c.setOnClickListener(v -> menu(i));
        return c;
    }

    private Button action(String name, int icon, int color, View.OnClickListener on) {
        Button b = Look.button(this, name, 0, color, 0, on);
        b.setTextSize(15);
        b.setPadding(Look.dp(this, 12), 0, Look.dp(this, 12), 0);
        android.graphics.drawable.Drawable d = getDrawable(icon).mutate();
        d.setTint(color);
        int z = Look.dp(this, 18);
        d.setBounds(0, 0, z, z);
        b.setCompoundDrawables(d, null, null, null);
        b.setCompoundDrawablePadding(Look.dp(this, 8));
        return b;
    }

    private void menu(final Hub.Item i) {
        new AlertDialog.Builder(this).setItems(new String[]{"Read all of it", "Send to PC again", "Delete"}, (d, n) -> {
            if (n == 0) {
                AlertDialog a = new AlertDialog.Builder(this).setMessage(i.text).setPositiveButton("Copy", (x, k) -> Hub.setClip(i.text)).setNegativeButton("Close", null).show();
                TextView t = (TextView) a.findViewById(android.R.id.message);
                if (t != null) t.setTextIsSelectable(true);
            } else if (n == 1) Hub.send(i.text);
            else { Hub.items.remove(i); Hub.save(); fill(); }
        }).show();
    }
}
