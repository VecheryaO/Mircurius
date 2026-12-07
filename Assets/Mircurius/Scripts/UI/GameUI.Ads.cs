using Mircurius.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    public sealed partial class GameUI
    {
        /// <summary>Политика конфиденциальности (та же ссылка, что в Play Console). Пункт меню есть во всех сборках.</summary>
        public const string PrivacyPolicyUrl = "https://equilibra-ai.es/mircurius/privacy/";

        VisualElement _bannerSetup;
#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
        AndroidJavaObject _menuBanner;
#if MIRCURIUS_REVIEW_GUEST
        bool _legacyBetaDevice;
#endif
        bool _bannerRequested, _bannerPlaced, _bannerPaused;
        float _bannerDensity, _nextBannerPoll;
        Rect _bannerSafe;
        Vector2Int _bannerScreen;

        void UpdateMenuBanner()
        {
#if MIRCURIUS_REVIEW_GUEST
            if (_legacyBetaDevice) return;
#endif
            var safe = Screen.safeArea;
            bool eligible = !_bannerPaused && FullVersion.CanShowMenuBanner && _root?.panel != null
                && _modals.childCount == 1 && _modals[0] == _bannerSetup;
            if (eligible && _menuBanner == null)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
#if MIRCURIUS_REVIEW_GUEST
                const bool test = true;
                // Android 12 and earlier do not enforce the AD_ID manifest permission.
                using var os = new AndroidJavaClass("android.os.Build$VERSION");
                if (os.GetStatic<int>("SDK_INT") < 33)
                {
                    _legacyBetaDevice = true;
                    return;
                }
#else
                bool test = Debug.isDebugBuild;
#endif
                _menuBanner = new AndroidJavaObject("com.equilibriodev.mircurius.games.MenuBanner", activity, test);
                _bannerDensity = _menuBanner.Call<float>("density");
            }
            if (_menuBanner == null) return;
            eligible &= safe.width >= 320 * _bannerDensity && safe.height >= 250 * _bannerDensity;
            if (!eligible)
            {
                if (_bannerRequested) HideMenuBanner();
                return;
            }
            // Poll the asynchronous SDK on the menu only. Failures leave all space to the game.
            var screen = new Vector2Int(Screen.width, Screen.height);
            bool resized = safe != _bannerSafe || screen != _bannerScreen;
            if (_bannerRequested && !resized && Time.unscaledTime < _nextBannerPoll) return;
            _nextBannerPoll = Time.unscaledTime + 0.5f;
            _bannerRequested = true;
            _bannerSafe = safe;
            _bannerScreen = screen;
            _menuBanner.Call("request", true);
            bool ready = _menuBanner.Call<bool>("ready");
            if (ready && (!_bannerPlaced || resized))
            {
                float panelHeight = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(0, 58 * _bannerDensity)).y
                    - RuntimePanelUtils.ScreenToPanel(_root.panel, Vector2.zero).y;
                _bannerSetup.style.bottom = panelHeight;
                _menuBanner.Call("place", safe.center.x / screen.x, safe.yMin / screen.y);
            }
            else if (!ready && _bannerPlaced) _bannerSetup.style.bottom = StyleKeyword.Null;
            _bannerPlaced = ready;
        }

        void HideMenuBanner()
        {
            _menuBanner?.Call("request", false);
            if (_bannerSetup != null) _bannerSetup.style.bottom = StyleKeyword.Null;
            _bannerRequested = _bannerPlaced = false;
        }

        void OnApplicationPause(bool paused)
        {
            _bannerPaused = paused;
            if (paused && _bannerRequested) HideMenuBanner();
        }

        void OnDisable()
        {
            if (_bannerRequested) HideMenuBanner();
        }

        void OnDestroy()
        {
            _menuBanner?.Call("dispose");
            _menuBanner?.Dispose();
        }

        void AddAdPrivacyOptions(VisualElement menu)
        {
            if (_menuBanner?.Call<bool>("needsPrivacyOptions") == true)
                menu.Add(B(T("menu.adPrivacy"), () => _menuBanner.Call("privacyOptions")));
        }
#else
        void UpdateMenuBanner() { }
        void AddAdPrivacyOptions(VisualElement menu) { }
#endif
    }
}
