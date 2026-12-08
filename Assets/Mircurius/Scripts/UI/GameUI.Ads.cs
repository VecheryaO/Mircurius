using Mircurius.Services;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
using Unity.Services.LevelPlay;
#endif

namespace Mircurius.UI
{
    public sealed partial class GameUI
    {
        /// <summary>Политика конфиденциальности (та же ссылка, что в Play Console). Пункт меню есть во всех сборках.</summary>
        public const string PrivacyPolicyUrl = "https://equilibra-ai.es/mircurius/privacy/";

        /// <summary>
        /// Unity LevelPlay (Ads Mediation): ключ приложения Android и рекламные блоки из панели LevelPlay.
        /// Пустой ключ — рекламы нет совсем; пустой блок — нет этого вида рекламы.
        /// </summary>
        const string LevelPlayAppKey = "2a58b8ccd";
        const string BannerAdUnitId = "eq3k1gwieznvd8tl";     // «Menu banner»
        const string FullScreenAdUnitId = "fkvlsupybsdg7zzm"; // «Between turns» (Interstitial)

        /// <summary>Бесплатная версия: полноэкранная реклама — не чаще, чем раз в 20 минут игры.</summary>
        const float FullScreenAdEvery = 20f * 60f;
        /// <summary>За сколько до срока начинать загрузку, чтобы реклама была готова к паузе между ходами.</summary>
        const float FullScreenAdPreload = 3f * 60f;
        const string PlayTimePref = "mircurius.adPlayTime";

        VisualElement _bannerSetup;

        /// <summary>Идёт обучение — в нём реклама не показывается и время к ней не копится (задаёт контроллер).</summary>
        public System.Func<bool> InTutorial;
#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
        enum AdsInit { None, Pending, Ready }

        /// <summary>Согласие на рекламу (Google UMP); сама реклама — LevelPlay.</summary>
        AndroidJavaObject _consent;
#if MIRCURIUS_REVIEW_GUEST
        bool _legacyBetaDevice;
#endif
        AdsInit _adsInit;
        LevelPlayBannerAd _banner;
        LevelPlayInterstitialAd _fullAd;
        bool _paused, _bannerLoading, _bannerLoaded, _bannerShown, _fullLoading, _fullLoaded, _fullShowing;
        float _density = 1f, _nextAdsPoll, _initRetryAt, _bannerRetryAt, _fullRetryAt, _nextFullCheck, _playTime = -1f, _playTimeSaveAt;
        Rect _bannerSafe;
        Vector2Int _bannerScreen;

        /// <summary>Java-объект согласия, создаётся при первой надобности.</summary>
        bool EnsureConsent()
        {
            if (_consent != null) return true;
            if (string.IsNullOrEmpty(LevelPlayAppKey)) return false;
#if MIRCURIUS_REVIEW_GUEST
            if (_legacyBetaDevice) return false;
            // Android 12 and earlier do not enforce the AD_ID manifest permission the beta build removes.
            using (var os = new AndroidJavaClass("android.os.Build$VERSION"))
                if (os.GetStatic<int>("SDK_INT") < 33)
                {
                    _legacyBetaDevice = true;
                    return false;
                }
#endif
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            _consent = new AndroidJavaObject("com.equilibriodev.mircurius.games.AdConsent", activity);
            _density = _consent.Call<float>("density");
            return true;
        }

        /// <summary>
        /// Раз в полсекунды: обновить согласие и, когда рекламу можно запрашивать, запустить LevelPlay.
        /// allowForm — окно согласия можно показать (только главное меню, не посреди партии).
        /// </summary>
        void PollAds(bool allowForm)
        {
            if (Time.unscaledTime < _nextAdsPoll || !EnsureConsent()) return;
            _nextAdsPoll = Time.unscaledTime + 0.5f;
            _consent.Call("check", allowForm);
            bool changed = _consent.Call<bool>("takeChanged");
            if (_adsInit != AdsInit.None)
            {
                if (changed) ApplyAdConsent();
                return;
            }
            if (Time.unscaledTime < _initRetryAt || !_consent.Call<bool>("canRequestAds")) return;
            ApplyAdConsent();
            _adsInit = AdsInit.Pending;
            LevelPlay.OnInitSuccess += OnAdsInitSuccess;
            LevelPlay.OnInitFailed += OnAdsInitFailed;
            LevelPlay.Init(LevelPlayAppKey);
        }

        /// <summary>Выбор из окна согласия (IAB TCF) — в LevelPlay; вне зоны GDPR ничего не передаём.</summary>
        void ApplyAdConsent()
        {
            int gdpr = _consent.Call<int>("gdprConsent");
            if (gdpr >= 0) LevelPlayPrivacySettings.SetGDPRConsent(gdpr == 1);
        }

        void OnAdsInitSuccess(LevelPlayConfiguration config) => _adsInit = AdsInit.Ready;

        void OnAdsInitFailed(LevelPlayInitError error)
        {
            Debug.Log($"[Mircurius] LevelPlay init failed: {error.ErrorCode} {error.ErrorMessage}");
            LevelPlay.OnInitSuccess -= OnAdsInitSuccess;
            LevelPlay.OnInitFailed -= OnAdsInitFailed;
            _adsInit = AdsInit.None;
            _initRetryAt = Time.unscaledTime + 60f;
        }

        void UpdateMenuBanner()
        {
            UpdateFullScreenAd();
            var safe = Screen.safeArea;
            bool eligible = !_paused && FullVersion.CanShowMenuBanner && _root?.panel != null
                && _modals.childCount == 1 && _modals[0] == _bannerSetup && !string.IsNullOrEmpty(BannerAdUnitId);
            if (eligible) PollAds(true);
            eligible &= _adsInit == AdsInit.Ready && safe.width >= 320 * _density && safe.height >= 250 * _density;
            if (!eligible)
            {
                if (_banner != null) HideMenuBanner();
                return;
            }
            if (_banner == null)
            {
                if (Time.unscaledTime < _bannerRetryAt) return;
                _banner = new LevelPlayBannerAd(BannerAdUnitId, new LevelPlayBannerAd.Config.Builder()
                    .SetSize(LevelPlayAdSize.BANNER)
                    .SetPosition(LevelPlayBannerPosition.BottomCenter)
                    .SetRespectSafeArea(true)
                    .SetDisplayOnLoad(false)
                    .Build());
                _banner.OnAdLoaded += OnBannerLoaded;
                _banner.OnAdLoadFailed += OnBannerLoadFailed;
                _bannerLoading = true;
                _banner.LoadAd();
            }
            // Пока баннера нет, всё место — игре.
            if (!_bannerLoaded) return;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (_bannerShown && safe == _bannerSafe && screen == _bannerScreen) return;
            _bannerSafe = safe;
            _bannerScreen = screen;
            // Окно новой партии поднимается над баннером (50 dp + зазор).
            float panelHeight = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(0, 58 * _density)).y
                - RuntimePanelUtils.ScreenToPanel(_root.panel, Vector2.zero).y;
            _bannerSetup.style.bottom = panelHeight;
            if (_bannerShown) return;
            _banner.ShowAd();
            _banner.ResumeAutoRefresh();
            _bannerShown = true;
        }

        void OnBannerLoaded(LevelPlayAdInfo info)
        {
            _bannerLoading = false;
            _bannerLoaded = true;
        }

        /// <summary>Не загрузился — баннер убираем (иначе SDK сам повторяет запросы), новая попытка через минуту.</summary>
        void OnBannerLoadFailed(LevelPlayAdError error)
        {
            Debug.Log($"[Mircurius] Menu banner unavailable: {error.ErrorCode}");
            HideMenuBanner();
            _bannerRetryAt = Time.unscaledTime + 60f;
        }

        /// <summary>Баннер только в главном меню: уходя из меню, уничтожаем его — в игре он не загружается и не обновляется.</summary>
        void HideMenuBanner()
        {
            if (_banner != null)
            {
                _banner.OnAdLoaded -= OnBannerLoaded;
                _banner.OnAdLoadFailed -= OnBannerLoadFailed;
                _banner.DestroyAd();
                _banner = null;
            }
            if (_bannerSetup != null) _bannerSetup.style.bottom = StyleKeyword.Null;
            _bannerShown = _bannerLoaded = _bannerLoading = false;
        }

        /// <summary>Идёт обычная партия бесплатной версии (не обучение и не итоги) — время копится к рекламе.</summary>
        bool CountsPlayTime => _game != null && !_game.IsOver && InTutorial?.Invoke() != true && FullVersion.CanShowMenuBanner;

        /// <summary>Каждый кадр: копим время партии (между запусками тоже) и заранее загружаем полноэкранную рекламу.</summary>
        void UpdateFullScreenAd()
        {
            if (_paused || !CountsPlayTime) return;
            if (_playTime < 0f) _playTime = PlayerPrefs.GetFloat(PlayTimePref, 0f);
            // После паузы приложения кадр может быть «длинным» — свёрнутая игра время не копит.
            _playTime += Mathf.Min(Time.unscaledDeltaTime, 0.5f);
            if (Time.unscaledTime >= _playTimeSaveAt) SavePlayTime();
            if (_playTime >= FullScreenAdEvery - FullScreenAdPreload && !string.IsNullOrEmpty(FullScreenAdUnitId)
                && Time.unscaledTime >= _nextFullCheck)
            {
                _nextFullCheck = Time.unscaledTime + 1f;
                PreloadFullScreenAd();
            }
        }

        void PreloadFullScreenAd()
        {
            PollAds(false);
            if (_adsInit != AdsInit.Ready || _fullLoaded || _fullLoading || _fullShowing || Time.unscaledTime < _fullRetryAt) return;
            if (_fullAd == null)
            {
                _fullAd = new LevelPlayInterstitialAd(FullScreenAdUnitId);
                _fullAd.OnAdLoaded += OnFullLoaded;
                _fullAd.OnAdLoadFailed += OnFullLoadFailed;
                _fullAd.OnAdDisplayFailed += OnFullDisplayFailed;
                _fullAd.OnAdClosed += OnFullClosed;
            }
            _fullLoading = true;
            _fullAd.LoadAd();
        }

        void OnFullLoaded(LevelPlayAdInfo info)
        {
            _fullLoading = false;
            _fullLoaded = true;
        }

        void OnFullLoadFailed(LevelPlayAdError error)
        {
            _fullLoading = false;
            _fullRetryAt = Time.unscaledTime + 60f;
            Debug.Log($"[Mircurius] Full-screen ad unavailable: {error.ErrorCode}");
        }

        void OnFullDisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
        {
            Debug.Log($"[Mircurius] Full-screen ad failed to show: {error.ErrorCode}");
            _fullShowing = _fullLoaded = false;
        }

        void OnFullClosed(LevelPlayAdInfo info) => _fullShowing = _fullLoaded = false;

        /// <summary>
        /// Пауза между ходами: если с прошлой рекламы набралось 20 минут игры и реклама загружена — показать её.
        /// Пока она на экране, Android ставит игру на паузу. Не загрузилась — попробуем на следующей паузе.
        /// </summary>
        public void OfferFullScreenAd()
        {
            if (!CountsPlayTime || _playTime < FullScreenAdEvery || _fullAd == null || _fullShowing) return;
            if (!_fullAd.IsAdReady())
            {
                _fullLoaded = false; // истекла или не загрузилась — следующая загрузка в UpdateFullScreenAd
                return;
            }
            _fullShowing = true;
            _fullAd.ShowAd();
            _playTime = 0f;
            SavePlayTime();
            PlayerPrefs.Save();
        }

        void SavePlayTime()
        {
            if (_playTime < 0f) return;
            PlayerPrefs.SetFloat(PlayTimePref, _playTime);
            _playTimeSaveAt = Time.unscaledTime + 15f;
        }

        void OnApplicationPause(bool paused)
        {
            _paused = paused;
            if (paused) { SavePlayTime(); PlayerPrefs.Save(); }
        }

        void OnDisable()
        {
            if (_banner != null) HideMenuBanner();
            SavePlayTime();
        }

        void OnDestroy()
        {
            LevelPlay.OnInitSuccess -= OnAdsInitSuccess;
            LevelPlay.OnInitFailed -= OnAdsInitFailed;
            if (_banner != null)
            {
                _banner.OnAdLoaded -= OnBannerLoaded;
                _banner.OnAdLoadFailed -= OnBannerLoadFailed;
                _banner.DestroyAd();
                _banner = null;
            }
            if (_fullAd != null)
            {
                _fullAd.OnAdLoaded -= OnFullLoaded;
                _fullAd.OnAdLoadFailed -= OnFullLoadFailed;
                _fullAd.OnAdDisplayFailed -= OnFullDisplayFailed;
                _fullAd.OnAdClosed -= OnFullClosed;
                _fullAd.DestroyAd();
                _fullAd = null;
            }
            _consent?.Dispose();
            _consent = null;
        }

        void AddAdPrivacyOptions(VisualElement menu)
        {
            if (_consent?.Call<bool>("needsPrivacyOptions") == true)
                menu.Add(B(T("menu.adPrivacy"), () => _consent.Call("privacyOptions")));
        }
#else
        void UpdateMenuBanner() { }
        public void OfferFullScreenAd() { }
        void AddAdPrivacyOptions(VisualElement menu) { }
#endif
    }
}
