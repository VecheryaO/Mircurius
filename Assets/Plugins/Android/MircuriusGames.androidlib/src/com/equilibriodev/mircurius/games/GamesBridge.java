package com.equilibriodev.mircurius.games;

import android.app.Activity;
import android.content.Intent;

import com.google.android.gms.games.AuthenticationResult;
import com.google.android.gms.games.PlayGames;
import com.google.android.gms.games.PlayGamesSdk;
import com.google.android.gms.tasks.Task;

/**
 * Тонкая прослойка к Play Games Services v2 для Unity (вызывается через AndroidJavaClass).
 * Ответы приходят в Callback, который на стороне C# реализует AndroidJavaProxy.
 */
public final class GamesBridge {
    public interface Callback {
        void onResult(boolean ok, String message);
    }

    private static final int RC_UI = 9001;
    private static boolean initialized;

    private GamesBridge() { }

    /** Инициализация SDK. Вызывать один раз при запуске, только если в games-ids.xml указан проект. */
    public static void init(Activity activity) {
        if (initialized) return;
        PlayGamesSdk.initialize(activity);
        initialized = true;
    }

    /** Вошёл ли игрок (Play Games v2 пытается войти сам при запуске). */
    public static void isAuthenticated(Activity activity, Callback cb) {
        report(PlayGames.getGamesSignInClient(activity).isAuthenticated(), cb);
    }

    /** Ручной вход по кнопке. */
    public static void signIn(Activity activity, Callback cb) {
        report(PlayGames.getGamesSignInClient(activity).signIn(), cb);
    }

    private static void report(Task<AuthenticationResult> task, Callback cb) {
        task.addOnCompleteListener(t -> {
            boolean ok = t.isSuccessful() && t.getResult() != null && t.getResult().isAuthenticated();
            String msg = t.getException() != null ? t.getException().getMessage() : "";
            if (cb != null) cb.onResult(ok, msg == null ? "" : msg);
        });
    }

    public static void unlock(Activity activity, String achievementId) {
        PlayGames.getAchievementsClient(activity).unlock(achievementId);
    }

    public static void submitScore(Activity activity, String leaderboardId, long score) {
        PlayGames.getLeaderboardsClient(activity).submitScore(leaderboardId, score);
    }

    public static void showAchievements(Activity activity, Callback cb) {
        PlayGames.getAchievementsClient(activity).getAchievementsIntent()
            .addOnSuccessListener(intent -> start(activity, intent, cb))
            .addOnFailureListener(e -> { if (cb != null) cb.onResult(false, String.valueOf(e.getMessage())); });
    }

    public static void showLeaderboards(Activity activity, Callback cb) {
        PlayGames.getLeaderboardsClient(activity).getAllLeaderboardsIntent()
            .addOnSuccessListener(intent -> start(activity, intent, cb))
            .addOnFailureListener(e -> { if (cb != null) cb.onResult(false, String.valueOf(e.getMessage())); });
    }

    private static void start(Activity activity, Intent intent, Callback cb) {
        activity.startActivityForResult(intent, RC_UI);
        if (cb != null) cb.onResult(true, "");
    }
}
