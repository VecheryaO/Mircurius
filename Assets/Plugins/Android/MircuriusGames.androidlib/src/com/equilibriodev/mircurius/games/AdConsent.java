package com.equilibriodev.mircurius.games;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.os.SystemClock;
import android.util.Log;

import androidx.annotation.Keep;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;

/**
 * Ad consent for the free version (Google UMP). The ads themselves are served by Unity LevelPlay from C#;
 * this class only answers whether ads may be requested and with what GDPR consent.
 * The consent form is only ever shown from the main menu; during a game ads load only with consent already given.
 */
@Keep
public final class AdConsent {
    private final Activity activity;
    private final ConsentInformation consent;
    private boolean checking, infoChecked, formChecked;
    private volatile boolean privacyRequired, changed;
    private long retryAfter;

    public AdConsent(Activity activity) {
        this.activity = activity;
        consent = UserMessagingPlatform.getConsentInformation(activity);
    }

    public float density() { return activity.getResources().getDisplayMetrics().density; }
    public boolean canRequestAds() { return infoChecked && consent.canRequestAds(); }
    public boolean needsPrivacyOptions() { return privacyRequired; }

    /** True once after the consent or privacy options form closed (the choice may have changed). */
    public boolean takeChanged() {
        boolean c = changed;
        changed = false;
        return c;
    }

    /** Refresh consent; the form may be shown only when allowForm (main menu). Repeated calls are cheap. */
    public void check(boolean allowForm) {
        activity.runOnUiThread(() -> {
            if (checking || activity.isFinishing() || activity.isDestroyed()
                    || SystemClock.elapsedRealtime() < retryAfter) return;
            if (!infoChecked) {
                checking = true;
                consent.requestConsentInfoUpdate(activity, new ConsentRequestParameters.Builder().build(), () -> {
                    checking = false;
                    infoChecked = true;
                    privacyRequired = consent.getPrivacyOptionsRequirementStatus()
                            == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                    if (allowForm) check(true);
                }, error -> {
                    checking = false;
                    retryAfter = SystemClock.elapsedRealtime() + 60000;
                    Log.i("Mircurius", "Consent info unavailable: " + error.getErrorCode());
                });
                return;
            }
            if (formChecked || !allowForm) return;
            checking = true;
            UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, error -> {
                checking = false;
                formChecked = error == null;
                if (!formChecked) retryAfter = SystemClock.elapsedRealtime() + 60000;
                changed = true;
                privacyRequired = consent.getPrivacyOptionsRequirementStatus()
                        == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
            });
        });
    }

    /**
     * GDPR consent for the mediation SDK, from the IAB TCF data UMP stores:
     * -1 = GDPR does not apply, 1 = purpose 1 (store/access information on the device) granted, 0 = not granted.
     */
    public int gdprConsent() {
        SharedPreferences p = activity.getSharedPreferences(activity.getPackageName() + "_preferences", Context.MODE_PRIVATE);
        int applies;
        try { applies = p.getInt("IABTCF_gdprApplies", -1); }
        catch (ClassCastException e) { applies = -1; }
        if (applies != 1) return -1;
        String purposes = p.getString("IABTCF_PurposeConsents", "");
        return purposes != null && purposes.length() > 0 && purposes.charAt(0) == '1' ? 1 : 0;
    }

    public void privacyOptions() {
        activity.runOnUiThread(() -> {
            if (!privacyRequired || checking) return;
            checking = true;
            UserMessagingPlatform.showPrivacyOptionsForm(activity, error -> {
                checking = false;
                if (error != null) Log.i("Mircurius", "Privacy options unavailable: " + error.getErrorCode());
                changed = true;
            });
        });
    }
}
