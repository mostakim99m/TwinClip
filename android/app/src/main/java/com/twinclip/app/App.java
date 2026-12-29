package com.twinclip.app;

import android.app.Application;

public class App extends Application {
    @Override public void onCreate() {
        super.onCreate();
        Hub.init(this);
        // a crash's details are kept, so the app can show them next time (they help find the cause)
        final Thread.UncaughtExceptionHandler sys = Thread.getDefaultUncaughtExceptionHandler();
        Thread.setDefaultUncaughtExceptionHandler((t, e) -> {
            Hub.keepCrash(t, e);
            if (sys != null) sys.uncaughtException(t, e);
        });
    }
}
