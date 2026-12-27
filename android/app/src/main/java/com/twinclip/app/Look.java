package com.twinclip.app;

import android.app.Activity;
import android.content.Context;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Colours and small building blocks, in a light and a dark set. */
final class Look {
    static boolean dark;
    static int bg, card, ink, sub, line, main, on, hero, danger;
    /** Filled buttons and on/off states: a deeper accent with white text, calm in dark mode too (main stays for accent text). */
    static int fill, onFill;

    static void apply(Activity a) {
        String t = Hub.prefs.getString("theme", "system");
        dark = t.equals("dark") || (t.equals("system")
                && (a.getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES);
        a.setTheme(dark ? android.R.style.Theme_Material_NoActionBar : android.R.style.Theme_Material_Light_NoActionBar);
        bg = c(dark ? 0x0b1514 : 0xe4efec);
        card = c(dark ? 0x172524 : 0xffffff);
        ink = c(dark ? 0xe6f2ef : 0x0f2421);
        sub = c(dark ? 0x9db8b3 : 0x466660);
        line = c(dark ? 0x263836 : 0xd9e6e3);
        main = c(dark ? 0x4fd6bd : 0x00695c);
        on = c(dark ? 0x05201b : 0xffffff);
        hero = c(dark ? 0x0f5a4f : 0x00695c);
        danger = c(dark ? 0xff9d94 : 0xb3261e);
        fill = c(dark ? 0x14463f : 0x00695c);   // dark: a dim tint with the light accent, like the other apps
        onFill = dark ? main : c(0xffffff);
    }

    static int c(int rgb) { return 0xff000000 | rgb; }
    /** Teal on Wi-Fi, orange over the internet, grey when the PC is away. */
    static int dot(int r) { return r == Link.LAN ? main : c(r == Link.NET ? (dark ? 0xff9d5c : 0xb04a0c) : (dark ? 0x7d918d : 0x7a8c88)); }

    static int dp(Context x, float v) { return Math.round(v * x.getResources().getDisplayMetrics().density); }

    static TextView text(Context x, String s, float sp, boolean bold, int color) {
        TextView t = new TextView(x);
        t.setText(s);
        t.setTextSize(sp);
        t.setTextColor(color);
        if (bold) t.setTypeface(Typeface.DEFAULT_BOLD);
        return t;
    }

    static GradientDrawable box(Context x, int fill, int stroke, float radius) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(fill);
        d.setCornerRadius(dp(x, radius));
        if (stroke != 0) d.setStroke(dp(x, 1.5f), stroke);
        return d;
    }

    static void paint(Button b, int fill, int fore, int stroke) {
        b.setTextColor(fore);
        b.setBackground(new RippleDrawable(ColorStateList.valueOf((fore & 0xffffff) | 0x33000000),
                box(b.getContext(), fill, stroke, 24), box(b.getContext(), Color.WHITE, 0, 24)));
    }

    static Button button(Context x, String s, int fill, int fore, int stroke, View.OnClickListener on) {
        Button b = new Button(x);
        b.setText(s);
        b.setAllCaps(false);
        b.setTextSize(16);
        b.setTypeface(Typeface.DEFAULT_BOLD);
        b.setStateListAnimator(null);
        b.setMinWidth(0); b.setMinimumWidth(0);
        b.setPadding(dp(x, 14), 0, dp(x, 14), 0);
        paint(b, fill, fore, stroke);
        b.setOnClickListener(on);
        return b;
    }

    /** Round button that shows only an icon; the name is read out by screen readers. */
    static ImageButton icon(Context x, int res, String name, int fill, int fore, View.OnClickListener on) {
        ImageButton b = new ImageButton(x);
        b.setImageResource(res);
        b.setImageTintList(ColorStateList.valueOf(fore));
        b.setScaleType(ImageView.ScaleType.CENTER);
        b.setPadding(0, 0, 0, 0);
        b.setContentDescription(name);
        b.setBackground(new RippleDrawable(ColorStateList.valueOf((fore & 0xffffff) | 0x33000000), box(x, fill, 0, 30), box(x, Color.WHITE, 0, 30)));
        b.setOnClickListener(on);
        return b;
    }

    static EditText field(Context x, String hint) {
        EditText e = new EditText(x);
        e.setHint(hint);
        e.setTextSize(16);
        e.setTextColor(ink);
        e.setHintTextColor(sub);
        e.setBackground(box(x, card, 0, 24));
        e.setPadding(dp(x, 18), dp(x, 10), dp(x, 18), dp(x, 10));
        e.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
        return e;
    }

    static LinearLayout.LayoutParams lp(Context x, int w, int h, float weight, float l, float t, float r, float b) {
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w > 0 ? dp(x, w) : w, h > 0 ? dp(x, h) : h, weight);
        p.setMargins(dp(x, l), dp(x, t), dp(x, r), dp(x, b));
        return p;
    }

    /** Draws behind the system bars and hands their sizes to the caller. */
    interface Bars { void size(int top, int bottom); }
    static void edges(Activity a, View root, boolean darkTop, Bars on) {
        a.getWindow().setStatusBarColor(Color.TRANSPARENT);
        a.getWindow().setNavigationBarColor(bg);
        a.getWindow().setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(bg));
        int f = View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN;
        if (!dark) f |= 0x10; // dark icons on the navigation bar
        if (!dark && !darkTop) f |= View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
        a.getWindow().getDecorView().setSystemUiVisibility(f);
        root.setOnApplyWindowInsetsListener((v, i) -> {
            int bottom = i.getSystemWindowInsetBottom();
            // the keyboard counts as well, so a field being typed in is not covered by it
            if (android.os.Build.VERSION.SDK_INT >= 30)
                bottom = Math.max(bottom, i.getInsets(android.view.WindowInsets.Type.ime() | android.view.WindowInsets.Type.navigationBars()).bottom);
            on.size(i.getSystemWindowInsetTop(), bottom);
            return i.consumeSystemWindowInsets();
        });
    }

    static String ago(long at) {
        long m = Math.max(0, System.currentTimeMillis() - at) / 60000;
        return m < 1 ? "just now" : m < 60 ? m + " min ago" : m < 1440 ? m / 60 + " hr ago" : m / 1440 + (m < 2880 ? " day ago" : " days ago");
    }
}
