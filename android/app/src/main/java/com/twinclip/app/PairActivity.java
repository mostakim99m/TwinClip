package com.twinclip.app;

import android.app.Activity;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.hardware.Camera;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;

/** Scans the code on the PC, or takes it typed in. */
@SuppressWarnings("deprecation") // The old camera API keeps the app free of camera libraries.
public class PairActivity extends Activity implements SurfaceHolder.Callback, Camera.PreviewCallback {
    private Camera cam;
    private SurfaceView view;
    private FrameLayout box;
    private Button scan;
    private TextView hint;
    private boolean ready, done;
    private volatile boolean busy;

    @Override protected void onCreate(Bundle b) {
        Look.apply(this);
        super.onCreate(b);
        LinearLayout col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        int g = Look.dp(this, 20);
        int blue = Look.c(Look.dark ? 0x0b3b34 : 0x00695c);
        col.addView(Look.text(this, "Scan the QR code on your PC", 28, true, Color.WHITE));
        hint = Look.text(this, "Open TwinClip on your PC and it shows the code. You only do this once.", 16, false, Color.WHITE);
        col.addView(hint, Look.lp(this, -1, -2, 0, 0, 8, 0, 18));

        box = new FrameLayout(this);
        box.setBackground(Look.box(this, Look.c(0x00332d), 0, 24));
        box.setClipToOutline(true);
        view = new SurfaceView(this);
        view.setVisibility(View.GONE);
        view.getHolder().addCallback(this);
        box.addView(view, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        scan = Look.button(this, "Scan QR code", Color.WHITE, blue, 0, v -> askCamera());
        scan.setTextColor(Look.c(0x00594e));
        box.addView(scan, new FrameLayout.LayoutParams(-2, Look.dp(this, 52), Gravity.CENTER));
        col.addView(box, Look.lp(this, -1, 360, 0, 0, 0, 0, 0));

        col.addView(Look.text(this, "Or type the 16-letter code shown on your PC", 16, false, Color.WHITE), Look.lp(this, -1, -2, 0, 0, 20, 0, 8));
        final EditText code = Look.field(this, "ABCD-EFGH-JKLM-NPQR");
        code.setSingleLine(true);
        code.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        col.addView(code, Look.lp(this, -1, 52, 0, 0, 0, 0, 10));
        Button ok = Look.button(this, "Connect", Color.WHITE, Look.c(0x00594e), 0, v -> {
            if (Crypto.normalize(code.getText().toString()).length() != 16) { Hub.say("The code has 16 letters and numbers"); return; }
            finishWith(code.getText().toString(), "");
        });
        col.addView(ok, Look.lp(this, -1, 54, 0, 0, 0, 0, 0));

        ScrollView s = new ScrollView(this);
        s.setBackgroundColor(blue);
        s.addView(col);
        setContentView(s);
        Look.edges(this, s, true, (t, bot) -> {
            col.setPadding(g, t + g, g, bot + g);
            if (code.hasFocus()) s.post(() -> s.smoothScrollTo(0, col.getHeight()));   // keyboard opened: show the field and Connect
        });
        code.setOnFocusChangeListener((v, has) -> { if (has) s.postDelayed(() -> s.smoothScrollTo(0, col.getHeight()), 350); });
    }

    private void askCamera() {
        if (checkSelfPermission("android.permission.CAMERA") == PackageManager.PERMISSION_GRANTED) openCamera();
        else requestPermissions(new String[]{"android.permission.CAMERA"}, 2);
    }

    @Override public void onRequestPermissionsResult(int code, String[] p, int[] r) {
        if (r.length > 0 && r[0] == PackageManager.PERMISSION_GRANTED) openCamera();
        else hint.setText("Without the camera you can still type the code below.");
    }

    private void openCamera() { scan.setVisibility(View.GONE); view.setVisibility(View.VISIBLE); }

    private void startCamera(SurfaceHolder h) {
        try {
            cam = Camera.open();
            Camera.Parameters p = cam.getParameters();
            Camera.Size best = null;
            for (Camera.Size z : p.getSupportedPreviewSizes())
                if (best == null || Math.abs(z.width * z.height - 1280 * 720) < Math.abs(best.width * best.height - 1280 * 720)) best = z;
            p.setPreviewSize(best.width, best.height);
            if (p.getSupportedFocusModes().contains(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE)) p.setFocusMode(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE);
            cam.setParameters(p);
            Camera.CameraInfo info = new Camera.CameraInfo();
            Camera.getCameraInfo(0, info);
            cam.setDisplayOrientation(info.orientation % 360); // the screen is locked to portrait
            // Keep the picture's shape: fill the width and let the height run past the box.
            view.getLayoutParams().height = Math.round(box.getWidth() * (float) best.width / best.height);
            view.requestLayout();
            cam.setPreviewDisplay(h);
            cam.setPreviewCallback(this);
            cam.startPreview();
        } catch (Exception e) {
            stopCamera();
            view.setVisibility(View.GONE);
            scan.setVisibility(View.VISIBLE);
            hint.setText("The camera did not open. Type the code below instead.");
        }
    }

    private void stopCamera() {
        if (cam == null) return;
        cam.setPreviewCallback(null);
        cam.stopPreview();
        cam.release();
        cam = null;
    }

    @Override public void surfaceCreated(SurfaceHolder h) { ready = true; if (cam == null) startCamera(h); }
    @Override public void surfaceChanged(SurfaceHolder h, int f, int w, int t) { }
    @Override public void surfaceDestroyed(SurfaceHolder h) { ready = false; stopCamera(); }

    @Override public void onPreviewFrame(byte[] data, Camera c) {
        if (busy || done) return;
        busy = true;
        final Camera.Size z = c.getParameters().getPreviewSize();
        new Thread(() -> {
            try {
                String t = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(
                        new PlanarYUVLuminanceSource(data, z.width, z.height, 0, 0, z.width, z.height, false)))).getText();
                String[] p = t.split(";", 3);
                if (p.length == 3 && p[0].equals("TWC1") && p[1].length() == 16) runOnUiThread(() -> finishWith(p[1], p[2]));
                else runOnUiThread(() -> hint.setText("That is not a TwinClip code. Point at the one TwinClip shows on your PC."));
            } catch (Exception none) { /* no code in this frame */ }
            busy = false;
        }).start();
    }

    private void finishWith(String code, String relay) {
        if (done) return;
        done = true;
        stopCamera();
        Hub.pair(code, relay);
        Hub.say("Code saved. Looking for your PC.");
        finish();
    }

    @Override protected void onPause() { stopCamera(); super.onPause(); }
    @Override protected void onResume() { super.onResume(); if (ready && cam == null && view.getVisibility() == View.VISIBLE) startCamera(view.getHolder()); }
}
