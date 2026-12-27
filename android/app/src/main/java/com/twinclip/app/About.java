package com.twinclip.app;

import android.app.Activity;
import android.app.Dialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.view.Gravity;
import android.view.Window;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

/** The About card: once on the first start, in the app's own colours. */
final class About {
    static String version(Context c) {
        try { return c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionName; }
        catch (Exception e) { return ""; }
    }

    static void firstRun(Activity a) {
        if (Hub.on("aboutShown", false)) return;
        Hub.set("aboutShown", true);
        show(a);
    }

    static void show(Activity a) {
        Dialog d = new Dialog(a);
        d.requestWindowFeature(Window.FEATURE_NO_TITLE);
        LinearLayout box = new LinearLayout(a);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setGravity(Gravity.CENTER_HORIZONTAL);
        box.setBackground(Look.box(a, Look.card, 0, 28));
        int p = Look.dp(a, 24);
        box.setPadding(p, p, p, Look.dp(a, 18));

        ImageView logo = new ImageView(a);
        logo.setImageResource(R.drawable.ic_launcher);
        box.addView(logo, Look.lp(a, 72, 72, 0, 0, 0, 0, 12));
        TextView name = Look.text(a, "TwinClip", 24, true, Look.ink);
        box.addView(name);
        TextView ver = Look.text(a, "Version " + version(a), 14, false, Look.sub);
        box.addView(ver, Look.lp(a, -2, -2, 0, 0, 2, 0, 14));
        TextView what = Look.text(a, "Copy text between this phone and your Windows PC: directly on the same Wi-Fi, over the internet when away.", 15, false, Look.ink);
        what.setGravity(Gravity.CENTER);
        box.addView(what, Look.lp(a, -1, -2, 0, 0, 0, 0, 14));
        TextView dev = Look.text(a, "Developed by Mostakim Alam", 15, true, Look.main);
        box.addView(dev, Look.lp(a, -2, -2, 0, 0, 0, 0, 18));
        box.addView(Look.button(a, "OK", Look.fill, Look.onFill, 0, v -> d.dismiss()), Look.lp(a, -1, 50, 0, 0, 0, 0, 0));

        d.setContentView(box);
        Window w = d.getWindow();
        if (w != null) {
            w.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            w.setLayout(Math.min(a.getResources().getDisplayMetrics().widthPixels - Look.dp(a, 48), Look.dp(a, 380)), -2);
        }
        d.show();
    }
}
