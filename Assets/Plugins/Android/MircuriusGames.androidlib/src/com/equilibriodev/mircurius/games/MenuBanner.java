package com.equilibriodev.mircurius.games;

import android.app.Activity;
import android.os.SystemClock;
import android.util.Log;
import android.view.Gravity;
import android.widget.FrameLayout;

import androidx.annotation.Keep;
import com.google.android.libraries.ads.mobile.sdk.MobileAds;
import com.google.android.libraries.ads.mobile.sdk.banner.AdSize;
import com.google.android.libraries.ads.mobile.sdk.banner.AdView;
import com.google.android.libraries.ads.mobile.sdk.banner.BannerAd;
import com.google.android.libraries.ads.mobile.sdk.banner.BannerAdRequest;
import com.google.android.libraries.ads.mobile.sdk.common.AdLoadCallback;
import com.google.android.libraries.ads.mobile.sdk.common.LoadAdError;
import com.google.android.libraries.ads.mobile.sdk.initialization.InitializationConfig;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;

/** UI-thread owner of the free main-menu banner. Unity reserves its space before display. */
@Keep
public final class MenuBanner {
    private static final String LIVE_UNIT = "ca-app-pub-8632991916046042/3465113924";
    private static final String TEST_UNIT = "ca-app-pub-3940256099942544/6300978111";
    private final Activity activity;
    private final ConsentInformation consent;
    private final String unit;
    private AdView view;
    private boolean requested, disposed, checkingConsent, consentChecked, formChecked, initializing, initialized;
    private volatile boolean loaded, privacyRequired;
    private long retryAfter;

    public MenuBanner(Activity activity, boolean test) {
        this.activity = activity;
        this.unit = test ? TEST_UNIT : LIVE_UNIT;
        consent = UserMessagingPlatform.getConsentInformation(activity);
    }

    public float density() { return activity.getResources().getDisplayMetrics().density; }
    public boolean ready() { return loaded; }
    public boolean needsPrivacyOptions() { return privacyRequired; }

    public void request(boolean enabled) {
        activity.runOnUiThread(() -> {
            if (disposed) return;
            requested = enabled;
            if (enabled) prepare();
            else clearView();
        });
    }

    private void prepare() {
        if (!requested || disposed || activity.isFinishing() || activity.isDestroyed()
                || SystemClock.elapsedRealtime() < retryAfter || checkingConsent) return;
        if (!consentChecked) {
            checkingConsent = true;
            consent.requestConsentInfoUpdate(activity, new ConsentRequestParameters.Builder().build(), () -> {
                checkingConsent = false;
                consentChecked = true;
                privacyRequired = consent.getPrivacyOptionsRequirementStatus()
                        == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                prepare();
            }, error -> {
                checkingConsent = false;
                retryAfter = SystemClock.elapsedRealtime() + 60000;
            });
            return;
        }
        if (!formChecked) {
            checkingConsent = true;
            UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, error -> {
                checkingConsent = false;
                formChecked = error == null;
                if (!formChecked) retryAfter = SystemClock.elapsedRealtime() + 60000;
                prepare();
            });
            return;
        }
        if (!consent.canRequestAds() || initializing || view != null) return;
        if (!initialized) {
            initializing = true;
            new Thread(() -> MobileAds.initialize(activity.getApplicationContext(),
                    new InitializationConfig.Builder(activity.getString(R.string.mircurius_admob_app_id)).build(),
                    status -> activity.runOnUiThread(() -> {
                        initializing = false;
                        initialized = true;
                        prepare();
                    })), "Mircurius-AdMob").start();
            return;
        }
        final AdView pending = new AdView(activity);
        view = pending;
        pending.loadAd(new BannerAdRequest.Builder(unit, AdSize.BANNER).build(), new AdLoadCallback<BannerAd>() {
            @Override public void onAdLoaded(BannerAd ad) {
                activity.runOnUiThread(() -> { if (view == pending) loaded = true; });
            }
            @Override public void onAdFailedToLoad(LoadAdError error) {
                activity.runOnUiThread(() -> {
                    if (view != pending) return;
                    clearView();
                    retryAfter = SystemClock.elapsedRealtime() + 60000;
                    Log.i("Mircurius", "Menu banner unavailable: " + error.getCode());
                });
            }
        });
    }

    public void place(float centerX, float bottomInset) {
        activity.runOnUiThread(() -> {
            if (!requested || !loaded || view == null || disposed) return;
            FrameLayout root = activity.findViewById(android.R.id.content);
            int width = Math.round(320 * density()), height = Math.round(50 * density());
            FrameLayout.LayoutParams p = new FrameLayout.LayoutParams(width, height, Gravity.LEFT | Gravity.BOTTOM);
            p.leftMargin = Math.round(centerX * root.getWidth() - width / 2f);
            p.bottomMargin = Math.round(bottomInset * root.getHeight());
            if (view.getParent() == null) root.addView(view, p);
            else view.setLayoutParams(p);
        });
    }

    public void privacyOptions() {
        activity.runOnUiThread(() -> {
            if (disposed || !privacyRequired || checkingConsent) return;
            clearView();
            UserMessagingPlatform.showPrivacyOptionsForm(activity, error -> {
                if (error != null) Log.i("Mircurius", "Privacy options unavailable: " + error.getErrorCode());
                prepare();
            });
        });
    }

    private void clearView() {
        loaded = false;
        if (view == null) return;
        AdView old = view;
        view = null;
        if (old.getParent() instanceof FrameLayout) ((FrameLayout) old.getParent()).removeView(old);
        old.destroy();
    }

    public void dispose() {
        activity.runOnUiThread(() -> { disposed = true; requested = false; clearView(); });
    }
}
