package com.twinclip.app;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;

/**
 * Invisible screen that lives for a moment. It takes text from the share sheet or the selection menu,
 * or, opened from the tile, reads the clipboard once it has the focus Android asks for.
 */
public class ClipActivity extends Activity {
    private boolean done;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        Intent i = getIntent();
        CharSequence t = null;
        if (Intent.ACTION_PROCESS_TEXT.equals(i.getAction())) t = i.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT);
        else if (Intent.ACTION_SEND.equals(i.getAction())) t = i.getCharSequenceExtra(Intent.EXTRA_TEXT);
        else return;
        done = true;
        Hub.send(t == null ? "" : t.toString());
        finish();
    }

    @Override public void onWindowFocusChanged(boolean has) {
        super.onWindowFocusChanged(has);
        if (!has || done) return;
        done = true;
        getWindow().getDecorView().post(() -> { Hub.send(Hub.getClip(this)); finish(); });
    }
}
