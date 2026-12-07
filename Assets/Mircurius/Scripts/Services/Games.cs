using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using UnityEngine;

namespace Mircurius.Services
{
    /// <summary>
    /// Достижения и рекорды. Всегда хранятся на устройстве (PlayerPrefs) — так они работают без входа в Google.
    /// Если настроен проект Play Games (GamesIds.Configured) и игрок вошёл, то же самое уходит в Play Games:
    /// открытые раньше достижения отправляются при входе.
    /// </summary>
    public static class Games
    {
        const string PrefAch = "mircurius.ach.", PrefScenarios = "mircurius.ach.scenarios", PrefBest = "mircurius.best.";

        /// <summary>Новое достижение открыто (id) — интерфейс показывает уведомление.</summary>
        public static event Action<string> Unlocked;
        /// <summary>Изменилось состояние входа в Play Games.</summary>
        public static event Action SignInChanged;

        public static bool SignedIn { get; private set; }
        public static bool Available => GamesIds.Configured && Application.platform == RuntimePlatform.Android;

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaClass _bridge;
        static AndroidJavaObject Activity =>
            new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");

        sealed class Callback : AndroidJavaProxy
        {
            readonly Action<bool, string> _done;
            public Callback(Action<bool, string> done) : base("com.equilibriodev.mircurius.games.GamesBridge$Callback") { _done = done; }
            // Вызывается из Java-потока: дальше работаем через очередь главного потока.
            public void onResult(bool ok, string message) => MainThread.Post(() => _done(ok, message));
        }
#endif

        /// <summary>При запуске: инициализация Play Games и проверка автоматического входа.</summary>
        public static void Init()
        {
            MainThread.Ensure();
            if (!Available) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                _bridge = new AndroidJavaClass("com.equilibriodev.mircurius.games.GamesBridge");
                _bridge.CallStatic("init", Activity);
                _bridge.CallStatic("isAuthenticated", Activity, new Callback((ok, _) => SetSignedIn(ok)));
            }
            catch (Exception e) { Debug.LogWarning("[Mircurius] Play Games init failed: " + e.Message); _bridge = null; }
#endif
        }

        /// <summary>Вход по кнопке в меню.</summary>
        public static void SignIn(Action<bool> done = null)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_bridge == null) { done?.Invoke(false); return; }
            _bridge.CallStatic("signIn", Activity, new Callback((ok, msg) =>
            {
                if (!ok) Debug.Log("[Mircurius] Play Games sign-in: " + msg);
                SetSignedIn(ok);
                done?.Invoke(ok);
            }));
#else
            done?.Invoke(false);
#endif
        }

        static void SetSignedIn(bool ok)
        {
            SignedIn = ok;
            if (ok) SyncAll();
            SignInChanged?.Invoke();
        }

        // ───────────────────────── достижения ─────────────────────────

        public static bool IsUnlocked(string id) => PlayerPrefs.GetInt(PrefAch + id, 0) == 1;
        public static int UnlockedCount => Achievements.All.Count(IsUnlocked);

        public static void Unlock(string id)
        {
            if (IsUnlocked(id)) return;
            PlayerPrefs.SetInt(PrefAch + id, 1);
            PlayerPrefs.Save();
            SendUnlock(id);
            Unlocked?.Invoke(id);
        }

        static void SendUnlock(string id)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_bridge != null && SignedIn && GamesIds.Achievements.TryGetValue(id, out var pgs))
                try { _bridge.CallStatic("unlock", Activity, pgs); } catch (Exception e) { Debug.LogWarning(e.Message); }
#endif
        }

        /// <summary>Проверить достижения человека в партии (после хода и в конце партии).</summary>
        public static void Check(Game g)
        {
            foreach (var c in g.Companies.Where(c => !c.IsAI))
            {
                foreach (var id in Achievements.Earned(g, c)) Unlock(id);
                if (Achievements.ScenarioCompleted(g, c)) AddScenario(g.Settings.Scenario);
            }
        }

        static void AddScenario(Scenario s)
        {
            var done = new HashSet<string>(PlayerPrefs.GetString(PrefScenarios, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            done.Add(s.ToString());
            PlayerPrefs.SetString(PrefScenarios, string.Join(",", done));
            int all = Enum.GetValues(typeof(Scenario)).Length - 1;   // без Scenario.None
            if (done.Count >= all) Unlock(Achievements.AllScenarios);
        }

        public static int ScenariosCompleted =>
            PlayerPrefs.GetString(PrefScenarios, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Length;

        // ───────────────────────── рекорды ─────────────────────────

        /// <summary>Итоги партии: рекорды на устройстве и в Play Games.</summary>
        public static void SubmitScores(Game g)
        {
            foreach (var c in g.Companies.Where(c => !c.IsAI))
                foreach (var kv in Achievements.Scores(g, c))
                {
                    bool lowerBetter = kv.Key != Achievements.BoardWorth;
                    long best = BestScore(kv.Key);
                    if (best == 0 || (lowerBetter ? kv.Value < best : kv.Value > best))
                        PlayerPrefs.SetString(PrefBest + kv.Key, kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
#if UNITY_ANDROID && !UNITY_EDITOR
                    if (_bridge != null && SignedIn && GamesIds.Leaderboards.TryGetValue(kv.Key, out var pgs))
                        try { _bridge.CallStatic("submitScore", Activity, pgs, kv.Value); } catch (Exception e) { Debug.LogWarning(e.Message); }
#endif
                }
            PlayerPrefs.Save();
        }

        public static long BestScore(string board) =>
            long.TryParse(PlayerPrefs.GetString(PrefBest + board, "0"), out var v) ? v : 0;

        /// <summary>После входа отправить всё, что открыто на устройстве, и лучшие результаты.</summary>
        static void SyncAll()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_bridge == null) return;
            foreach (var id in Achievements.All.Where(IsUnlocked)) SendUnlock(id);
            foreach (var b in Achievements.Boards)
            {
                long v = BestScore(b);
                if (v > 0 && GamesIds.Leaderboards.TryGetValue(b, out var pgs))
                    try { _bridge.CallStatic("submitScore", Activity, pgs, v); } catch (Exception e) { Debug.LogWarning(e.Message); }
            }
#endif
        }

        // ───────────────────────── экраны Play Games ─────────────────────────

        public static void ShowAchievements() => ShowNative("showAchievements");
        public static void ShowLeaderboards() => ShowNative("showLeaderboards");

        static void ShowNative(string method)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_bridge == null) return;
            _bridge.CallStatic(method, Activity, new Callback((ok, msg) => { if (!ok) Debug.Log("[Mircurius] " + method + ": " + msg); }));
#endif
        }
    }
}
