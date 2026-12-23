package com.gundemo.avatarpicker;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Matrix;
import android.media.ExifInterface;
import android.net.Uri;
import android.os.Bundle;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.Locale;

public final class AvatarPickerActivity extends Activity {
    private static final int REQUEST_PICK = 41237;
    private static final String CACHE_FOLDER = "avatar_picker";
    private static final int MAX_AVATAR_DIMENSION = 1024;

    private int _generation;
    private boolean _pickerStarted;
    private boolean _handled;
    private boolean _completed;
    private boolean _leftForeground;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        _generation = getIntent() == null
                ? AvatarPicker.activeGeneration()
                : getIntent().getIntExtra(AvatarPicker.EXTRA_GENERATION,
                        AvatarPicker.activeGeneration());
        if (savedInstanceState != null) {
            finishWith("", "");
            return;
        }
        if (!launchPicker(false)) {
            finishWith("", "image picker unavailable");
        }
    }

    private boolean launchPicker(boolean document) {
        Intent intent = new Intent(document ? Intent.ACTION_OPEN_DOCUMENT : Intent.ACTION_GET_CONTENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("image/*");
        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        try {
            startActivityForResult(intent, REQUEST_PICK);
            _pickerStarted = true;
            return true;
        } catch (ActivityNotFoundException exception) {
            if (!document) {
                return launchPicker(true);
            }
            return false;
        } catch (RuntimeException exception) {
            return false;
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_PICK || _handled) {
            return;
        }
        _handled = true;
        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            finishWith("", "");
            return;
        }
        final Uri uri = data.getData();
        final int generation = _generation;
        Thread worker = new Thread(new Runnable() {
            @Override
            public void run() {
                String path = "";
                String error = "";
                try {
                    path = copyToCache(uri);
                } catch (Exception exception) {
                    error = exception.getMessage() == null
                            ? exception.toString() : exception.getMessage();
                }
                final String resultPath = path;
                final String resultError = error;
                runOnUiThread(new Runnable() {
                    @Override
                    public void run() {
                        finishWith(resultPath, resultError);
                    }
                });
            }
        }, "AvatarPickerCopy");
        worker.setDaemon(true);
        worker.start();
    }

    private void finishWith(String path, String error) {
        if (_completed) {
            return;
        }
        _completed = true;
        AvatarPicker.complete(_generation, path, error);
        finish();
    }

    @Override
    protected void onStop() {
        super.onStop();
        if (_pickerStarted && !_completed) {
            _leftForeground = true;
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (_leftForeground && _pickerStarted && !_handled && !_completed) {
            finishWith("", "");
        }
    }

    @Override
    public void onBackPressed() {
        if (!_handled) {
            _handled = true;
            finishWith("", "");
            return;
        }
        super.onBackPressed();
    }

    @Override
    protected void onDestroy() {
        if (!_completed) {
            _completed = true;
            if (!_handled) {
                AvatarPicker.complete(_generation, "", "picker closed");
            } else {
                AvatarPicker.complete(_generation, "", "");
            }
        }
        super.onDestroy();
    }

    private String copyToCache(Uri uri) throws IOException {
        File directory = new File(getCacheDir(), CACHE_FOLDER);
        if (!directory.exists() && !directory.mkdirs()) {
            throw new IOException("cannot create avatar cache directory");
        }
        File[] staleFiles = directory.listFiles();
        if (staleFiles != null) {
            for (File stale : staleFiles) {
                stale.delete();
            }
        }
        Bitmap bitmap = decodeAvatarBitmap(uri);
        boolean png = "image/png".equals(resolveMime(uri));
        File target = File.createTempFile("avatar_", png ? ".png" : ".jpg", directory);
        boolean copied = false;
        try {
            OutputStream output = new FileOutputStream(target);
            try {
                Bitmap.CompressFormat format = png ? Bitmap.CompressFormat.PNG : Bitmap.CompressFormat.JPEG;
                if (!bitmap.compress(format, png ? 100 : 90, output)) {
                    throw new IOException("cannot encode selected image");
                }
                output.flush();
            } finally {
                output.close();
            }
            if (target.length() <= 0) {
                throw new IOException("selected image is empty");
            }
            copied = true;
            return target.getAbsolutePath();
        } finally {
            bitmap.recycle();
            if (!copied) {
                target.delete();
            }
        }
    }

    private Bitmap decodeAvatarBitmap(Uri uri) throws IOException {
        BitmapFactory.Options bounds = new BitmapFactory.Options();
        bounds.inJustDecodeBounds = true;
        InputStream probe = getContentResolver().openInputStream(uri);
        if (probe == null) {
            throw new IOException("cannot open selected image");
        }
        try {
            BitmapFactory.decodeStream(probe, null, bounds);
        } finally {
            probe.close();
        }
        if (bounds.outWidth <= 0 || bounds.outHeight <= 0) {
            throw new IOException("unsupported image format");
        }
        int sample = 1;
        while (bounds.outWidth / (sample * 2) >= MAX_AVATAR_DIMENSION ||
                bounds.outHeight / (sample * 2) >= MAX_AVATAR_DIMENSION) {
            sample *= 2;
        }
        BitmapFactory.Options options = new BitmapFactory.Options();
        options.inSampleSize = sample;
        options.inPreferredConfig = Bitmap.Config.ARGB_8888;
        InputStream input = getContentResolver().openInputStream(uri);
        if (input == null) {
            throw new IOException("cannot open selected image");
        }
        Bitmap decoded;
        try {
            decoded = BitmapFactory.decodeStream(input, null, options);
        } finally {
            input.close();
        }
        if (decoded == null) {
            throw new IOException("cannot decode selected image");
        }
        int width = decoded.getWidth();
        int height = decoded.getHeight();
        int rotation = readRotation(uri);
        float scale = 1f;
        int longest = Math.max(width, height);
        if (longest > MAX_AVATAR_DIMENSION) {
            scale = (float) MAX_AVATAR_DIMENSION / (float) longest;
        }
        Matrix matrix = new Matrix();
        if (scale < 1f) {
            matrix.postScale(scale, scale);
        }
        if (rotation != 0) {
            matrix.postRotate(rotation);
        }
        if (scale >= 1f && rotation == 0) {
            return decoded;
        }
        Bitmap result = Bitmap.createBitmap(decoded, 0, 0, width, height, matrix, true);
        if (result != decoded) {
            decoded.recycle();
        }
        return result;
    }

    private String resolveMime(Uri uri) {
        try {
            String mime = getContentResolver().getType(uri);
            if (mime != null) {
                return mime.toLowerCase(Locale.US);
            }
        } catch (RuntimeException ignored) {
        }
        return "";
    }

    private int readRotation(Uri uri) {
        InputStream input = null;
        try {
            input = getContentResolver().openInputStream(uri);
            if (input == null) {
                return 0;
            }
            ExifInterface exif = new ExifInterface(input);
            int orientation = exif.getAttributeInt(ExifInterface.TAG_ORIENTATION,
                    ExifInterface.ORIENTATION_NORMAL);
            if (orientation == ExifInterface.ORIENTATION_ROTATE_90) {
                return 90;
            }
            if (orientation == ExifInterface.ORIENTATION_ROTATE_180) {
                return 180;
            }
            if (orientation == ExifInterface.ORIENTATION_ROTATE_270) {
                return 270;
            }
            return 0;
        } catch (IOException | RuntimeException ignored) {
            return 0;
        } finally {
            if (input != null) {
                try {
                    input.close();
                } catch (IOException ignored) {
                }
            }
        }
    }
}
