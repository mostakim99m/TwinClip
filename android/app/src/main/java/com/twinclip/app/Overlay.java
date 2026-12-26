package com.twinclip.app;

import android.content.Context;
import android.graphics.PixelFormat;
import android.os.PowerManager;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;

/**
 * Answers Alt+V. Android lets an app read the clipboard only while it has the focus, so with the user's
 * overlay permission a one-pixel window takes it for a moment. Anything else gives an empty answer, and
 * the PC then pastes the last text the phone sent.
 */
final class Overlay {
    interface Got { void text(String t); }

    static void readClip(Context c, Got got) {
        PowerManager pm = (PowerManager) c.getSystemService(Context.POWER_SERVICE);
        android.app.KeyguardManager km = (android.app.KeyguardManager) c.getSystemService(Context.KEYGUARD_SERVICE);
        if (!Settings.canDrawOverlays(c) || !pm.isInteractive() || km.isKeyguardLocked()) { got.text(""); return; }
        final WindowManager wm = (WindowManager) c.getSystemService(Context.WINDOW_SERVICE);
        final boolean[] done = {false};
        final View[] v = new View[1];
        v[0] = new View(c) {
            @Override public void onWindowFocusChanged(boolean has) {
                super.onWindowFocusChanged(has);
                if (has) post(() -> end(Hub.getClip(getContext())));
            }
            void end(String t) {
                if (done[0]) return;
                done[0] = true;
                try { wm.removeView(this); } catch (Exception ignored) { }
                got.text(t.length() > Hub.MAX ? "" : t);
            }
        };
        WindowManager.LayoutParams p = new WindowManager.LayoutParams(1, 1, 2038 /* TYPE_APPLICATION_OVERLAY */,
                WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL | WindowManager.LayoutParams.FLAG_ALT_FOCUSABLE_IM, PixelFormat.TRANSLUCENT);
        p.gravity = Gravity.TOP | Gravity.START;
        try { wm.addView(v[0], p); } catch (Exception e) { done[0] = true; got.text(""); return; }
        Hub.main.postDelayed(() -> {
            if (done[0]) return;
            done[0] = true;
            try { wm.removeView(v[0]); } catch (Exception ignored) { }
            got.text("");
        }, 500);
    }
}
