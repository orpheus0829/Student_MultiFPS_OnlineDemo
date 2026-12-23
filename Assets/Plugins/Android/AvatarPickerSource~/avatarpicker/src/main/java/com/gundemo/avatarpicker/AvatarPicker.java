package com.gundemo.avatarpicker;

import android.app.Activity;
import android.content.Intent;

import java.io.File;

public final class AvatarPicker {
    static final String EXTRA_GENERATION = "com.gundemo.avatarpicker.generation";

    public static final String PENDING_RESULT = "__gundemo_avatar_picker_pending__";

    private static final Object LOCK = new Object();
    private static boolean sPending;
    private static int sGeneration;
    private static String sResultPath = "";
    private static String sError = "";

    private AvatarPicker() {
    }

    public static boolean open(Activity activity) {
        if (activity == null) {
            return false;
        }
        final int generation;
        synchronized (LOCK) {
            if (sPending) {
                return false;
            }
            sPending = true;
            sGeneration++;
            sResultPath = "";
            sError = "";
            generation = sGeneration;
        }
        try {
            Intent intent = new Intent(activity, AvatarPickerActivity.class);
            intent.putExtra(EXTRA_GENERATION, generation);
            activity.startActivity(intent);
            return true;
        } catch (RuntimeException exception) {
            synchronized (LOCK) {
                if (sGeneration == generation) {
                    sPending = false;
                    sError = exception.toString();
                }
            }
            return false;
        }
    }

    public static String poll() {
        synchronized (LOCK) {
            return sPending ? PENDING_RESULT : sResultPath;
        }
    }

    public static String lastError() {
        synchronized (LOCK) {
            return sError;
        }
    }

    public static void cancelWait() {
        synchronized (LOCK) {
            if (sPending) {
                sPending = false;
                sGeneration++;
                sResultPath = "";
                sError = "";
            }
        }
    }

    static int activeGeneration() {
        synchronized (LOCK) {
            return sGeneration;
        }
    }

    static void complete(int generation, String path, String error) {
        String discardPath = null;
        synchronized (LOCK) {
            if (!sPending || generation != sGeneration) {
                discardPath = path;
            } else {
                sResultPath = path == null ? "" : path;
                sError = error == null ? "" : error;
                sPending = false;
            }
        }
        if (discardPath != null && !discardPath.isEmpty()) {
            try {
                new File(discardPath).delete();
            } catch (RuntimeException ignored) {
            }
        }
    }
}
