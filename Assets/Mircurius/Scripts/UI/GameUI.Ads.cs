using System;
using Mircurius.Services;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
using Unity.Services.LevelPlay;
#endif

namespace Mircurius.UI
{
    /// <summary>
    /// Реклама (раскладка как в Encaja): баннер внизу экрана всё время (место под него отведено),
    /// полноэкранная реклама после партии и раз в 20 минут игры между ходами, видео за награду — деньги в партии против ИИ.
    /// С 1.3.6 игра целиком бесплатная; реклама — только Unity LevelPlay + Unity Ads (сеть Google AdMob и Google UMP убраны).
    /// Согласие на персонализированную рекламу спрашиваем сами (один раз, из главного меню) и передаём в LevelPlay.
    /// Рекламы нет только у тех, кто купил полную версию до 1.3.6.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>Политика конфиденциальности (та же ссылка, что в Play Console). Пункт меню есть во всех сборках.</summary>
        public const string PrivacyPolicyUrl = "https://equilibra-ai.es/mircurius/privacy/";

        /// <summary>
        /// Unity LevelPlay (Ads Mediation): ключ приложения Android и рекламные блоки из панели LevelPlay.
        /// Пустой ключ — рекламы нет совсем; пустой блок — нет этого вида рекламы.
        /// </summary>
        const string LevelPlayAppKey = "2a58b8ccd";
        const string BannerAdUnitId = "eq3k1gwieznvd8tl";     // «Menu banner» — с 1.3.4 весь экран игры
        const string FullScreenAdUnitId = "fkvlsupybsdg7zzm"; // «Between turns» (Interstitial)
        const string RewardedAdUnitId = "h8141tx5shkk4ef9";   // «Rewarded video» (с 1.3.4)

        /// <summary>Бесплатная версия: полноэкранная реклама между ходами — не чаще, чем раз в 20 минут игры.</summary>
        const float FullScreenAdEvery = 20f * 60f;
        /// <summary>За сколько до срока начинать загрузку, чтобы реклама была готова к паузе между ходами.</summary>
        const float FullScreenAdPreload = 3f * 60f;
        /// <summary>После партии — не раньше, чем через 3 минуты после прошлой полноэкранной рекламы.</summary>
        const float EndGameAdGap = 3f * 60f;
        const string PlayTimePref = "mircurius.adPlayTime";

        VisualElement _bannerSetup;
        /// <summary>Сколько пикселей экрана снизу отдано баннеру (учитывает ApplySafeArea).</summary>
        float _adInset;

        /// <summary>Идёт обучение — в нём реклама не показывается и время к ней не копится (задаёт контроллер).</summary>
        public Func<bool> InTutorial;

        /// <summary>Согласие на персонализированную рекламу: -1 — ещё не спрашивали, 0 — только обычная реклама, 1 — разрешена.</summary>
        const string AdConsentPref = "mircurius.adConsent";
        static int AdConsentChoice => PlayerPrefs.GetInt(AdConsentPref, -1);

        /// <summary>Видео за награду предлагается: реклама разрешена этому игроку и блок задан.</summary>
        public bool RewardedOffered => FullVersion.CanShowMenuBanner && !string.IsNullOrEmpty(RewardedAdUnitId) && RewardedSupported;

#if UNITY_ANDROID && !UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
        const bool RewardedSupported = true;
        enum AdsInit { None, Pending, Ready }

#if MIRCURIUS_REVIEW_GUEST
        bool _legacyBetaDevice;
#endif
        AdsInit _adsInit;
        LevelPlayBannerAd _banner;
        LevelPlayInterstitialAd _fullAd;
        LevelPlayRewardedAd _rewardAd;
        Action _onReward;
        bool _densityRead, _consentAsking, _paused, _bannerLoading, _bannerLoaded, _bannerShown, _fullLoading, _fullLoaded, _fullShowing, _rewardLoading, _rewardShowing;
        float _density = 1f, _nextAdsPoll, _initRetryAt, _bannerRetryAt, _fullRetryAt, _nextFullCheck, _playTime = -1f, _playTimeSaveAt,
              _rewardRetryAt, _rewardRetryDelay = 15f, _lastFullAt = float.NegativeInfinity;

        /// <summary>Реклама на этом устройстве возможна (ключ задан); заодно один раз читаем плотность экрана.</summary>
        bool AdsAvailable()
        {
            if (string.IsNullOrEmpty(LevelPlayAppKey)) return false;
            if (_densityRead) return true;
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
            using var res = activity.Call<AndroidJavaObject>("getResources");
            using var metrics = res.Call<AndroidJavaObject>("getDisplayMetrics");
            _density = metrics.Get<float>("density");
            _densityRead = true;
            return true;
        }

        /// <summary>
        /// Раз в полсекунды: когда игрок уже выбрал, какую рекламу разрешает, запустить LevelPlay.
        /// allowForm — окно согласия можно показать (только главное меню, не посреди партии).
        /// </summary>
        void PollAds(bool allowForm)
        {
            if (Time.unscaledTime < _nextAdsPoll || !AdsAvailable()) return;
            _nextAdsPoll = Time.unscaledTime + 0.5f;
            if (_adsInit != AdsInit.None) return;
            if (AdConsentChoice < 0)
            {
                if (allowForm && !_consentAsking) AskAdConsent();
                return;
            }
            if (Time.unscaledTime < _initRetryAt) return;
            ApplyAdConsent();
            _adsInit = AdsInit.Pending;
            LevelPlay.OnInitSuccess += OnAdsInitSuccess;
            LevelPlay.OnInitFailed += OnAdsInitFailed;
            LevelPlay.Init(LevelPlayAppKey);
        }

        /// <summary>Выбор игрока — в LevelPlay (сети учитывают его там, где действует GDPR).</summary>
        void ApplyAdConsent() => LevelPlayPrivacySettings.SetGDPRConsent(AdConsentChoice == 1);

        /// <summary>Окно согласия: персонализированная реклама или только обычная. Закрыть без выбора нельзя.</summary>
        void AskAdConsent()
        {
            _consentAsking = true;
            ShowChoice(T("consent.title"), T("consent.text"), false, T("consent.yes"), T("consent.no"), pick =>
            {
                _consentAsking = false;
                PlayerPrefs.SetInt(AdConsentPref, pick == 0 ? 1 : 0);
                PlayerPrefs.Save();
                if (_adsInit != AdsInit.None) ApplyAdConsent();
            });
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

        /// <summary>Не в обучении и есть что показывать: экран настройки (главное меню) или партия.</summary>
        bool AdsScreen => _root?.panel != null && InTutorial?.Invoke() != true
            && (_game != null || (_bannerSetup != null && _bannerSetup.parent != null));

        /// <summary>Каждый кадр: баннер, полноэкранная реклама и видео за награду.</summary>
        void UpdateAds()
        {
            UpdateFullScreenAd();
            UpdateRewarded();
            var safe = Screen.safeArea;
            bool setupOnly = _bannerSetup != null && _bannerSetup.parent != null && _modals.childCount == 1;
            bool eligible = !_paused && FullVersion.CanShowMenuBanner && AdsScreen && !string.IsNullOrEmpty(BannerAdUnitId);
            // Окно согласия — только в главном меню, когда поверх ничего не открыто.
            if (eligible) PollAds(setupOnly);
            eligible &= _adsInit == AdsInit.Ready && safe.width >= 320 * _density && safe.height >= 250 * _density;
            if (!eligible)
            {
                if (_banner != null) HideBanner();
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
            if (!_bannerLoaded || _bannerShown) return;
            // Интерфейс поднимается над баннером (50 dp + зазор) — баннер ничего не закрывает.
            _adInset = 58 * _density;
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
            Debug.Log($"[Mircurius] Banner unavailable: {error.ErrorCode}");
            HideBanner();
            _bannerRetryAt = Time.unscaledTime + 60f;
        }

        /// <summary>Нет баннера (обучение, полная версия, пауза) — уничтожаем его и возвращаем место интерфейсу.</summary>
        void HideBanner()
        {
            if (_banner != null)
            {
                _banner.OnAdLoaded -= OnBannerLoaded;
                _banner.OnAdLoadFailed -= OnBannerLoadFailed;
                _banner.DestroyAd();
                _banner = null;
            }
            _adInset = 0f;
            _bannerShown = _bannerLoaded = _bannerLoading = false;
        }

        /// <summary>Идёт обычная партия бесплатной версии (не обучение и не итоги) — время копится к рекламе.</summary>
        bool CountsPlayTime => _game != null && !_game.IsOver && InTutorial?.Invoke() != true && FullVersion.CanShowMenuBanner;

        /// <summary>Партия окончена (бесплатная версия, не обучение) — после неё можно показать полноэкранную рекламу.</summary>
        bool EndGameAdDue => _game != null && _game.IsOver && InTutorial?.Invoke() != true && FullVersion.CanShowMenuBanner
            && Time.unscaledTime - _lastFullAt >= EndGameAdGap;

        /// <summary>Каждый кадр: копим время партии (между запусками тоже) и заранее загружаем полноэкранную рекламу.</summary>
        void UpdateFullScreenAd()
        {
            if (_paused || string.IsNullOrEmpty(FullScreenAdUnitId)) return;
            bool load = false;
            if (CountsPlayTime)
            {
                if (_playTime < 0f) _playTime = PlayerPrefs.GetFloat(PlayTimePref, 0f);
                // После паузы приложения кадр может быть «длинным» — свёрнутая игра время не копит.
                _playTime += Mathf.Min(Time.unscaledDeltaTime, 0.5f);
                if (Time.unscaledTime >= _playTimeSaveAt) SavePlayTime();
                load = _playTime >= FullScreenAdEvery - FullScreenAdPreload;
            }
            else load = EndGameAdDue;
            if (load && Time.unscaledTime >= _nextFullCheck)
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

        /// <summary>Показать загруженную полноэкранную рекламу; счётчик 20 минут начинается заново.</summary>
        bool ShowFullScreenAd()
        {
            if (_fullAd == null || _fullShowing || _rewardShowing) return false;
            if (!_fullAd.IsAdReady())
            {
                _fullLoaded = false; // истекла или не загрузилась — следующая загрузка в UpdateFullScreenAd
                return false;
            }
            _fullShowing = true;
            _fullAd.ShowAd();
            _lastFullAt = Time.unscaledTime;
            _playTime = 0f;
            SavePlayTime();
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>
        /// Пауза между ходами: если с прошлой рекламы набралось 20 минут игры и реклама загружена — показать её.
        /// Пока она на экране, Android ставит игру на паузу. Не загрузилась — попробуем на следующей паузе.
        /// </summary>
        public void OfferFullScreenAd()
        {
            if (!CountsPlayTime || _playTime < FullScreenAdEvery) return;
            ShowFullScreenAd();
        }

        /// <summary>После партии (кнопки «Ещё раз» и «Новая партия»): полноэкранная реклама, если готова.</summary>
        public void OfferEndGameAd()
        {
            if (EndGameAdDue) ShowFullScreenAd();
        }

        // ── видео за награду ──

        public bool RewardedReady => _rewardAd != null && !_rewardShowing && _rewardAd.IsAdReady();

        /// <summary>Заранее загрузить видео за награду, пока бесплатная версия и реклама запущена.</summary>
        void UpdateRewarded()
        {
            if (_paused || !RewardedOffered || _adsInit != AdsInit.Ready) return;
            if (_rewardLoading || _rewardShowing || Time.unscaledTime < _rewardRetryAt) return;
            if (_rewardAd == null)
            {
                _rewardAd = new LevelPlayRewardedAd(RewardedAdUnitId);
                _rewardAd.OnAdLoaded += OnRewardLoaded;
                _rewardAd.OnAdLoadFailed += OnRewardLoadFailed;
                _rewardAd.OnAdDisplayFailed += OnRewardDisplayFailed;
                _rewardAd.OnAdRewarded += OnRewardEarned;
                _rewardAd.OnAdClosed += OnRewardClosed;
            }
            if (_rewardAd.IsAdReady()) return;
            _rewardLoading = true;
            _rewardAd.LoadAd();
        }

        /// <summary>
        /// Показать видео за награду. false — видео ещё не готово (игроку — «видео недоступно»).
        /// Награда выдаётся один раз и только после досмотра (колбэк SDK), в главном потоке.
        /// </summary>
        public bool ShowRewarded(Action onReward)
        {
            if (!RewardedOffered || !RewardedReady || _fullShowing || onReward == null)
            {
                _rewardRetryAt = 0f; // не готово — сразу новая попытка загрузки
                return false;
            }
            _onReward = onReward;
            _rewardShowing = true;
            try { _rewardAd.ShowAd(); }
            catch (Exception e)
            {
                Debug.Log("[Mircurius] Rewarded ad could not be shown: " + e.Message);
                _onReward = null;
                _rewardShowing = false;
                return false;
            }
            return true;
        }

        void OnRewardLoaded(LevelPlayAdInfo info)
        {
            _rewardLoading = false;
            _rewardRetryDelay = 15f;
        }

        void OnRewardLoadFailed(LevelPlayAdError error)
        {
            _rewardLoading = false;
            _rewardRetryAt = Time.unscaledTime + _rewardRetryDelay;
            _rewardRetryDelay = Mathf.Min(120f, _rewardRetryDelay * 2f);
            Debug.Log($"[Mircurius] Rewarded ad unavailable: {error.ErrorCode}");
        }

        void OnRewardDisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
        {
            Debug.Log($"[Mircurius] Rewarded ad failed to show: {error.ErrorCode}");
            _onReward = null;
            _rewardShowing = false;
            MainThread.Post(() => Toast(T("ad.unavailable"), 3f));
        }

        /// <summary>Награда (иногда приходит уже после закрытия): забираем колбэк, чтобы повтор не выдал её дважды.</summary>
        void OnRewardEarned(LevelPlayAdInfo info, LevelPlayReward reward)
        {
            var grant = _onReward;
            _onReward = null;
            if (grant != null) MainThread.Post(grant);
        }

        void OnRewardClosed(LevelPlayAdInfo info) => _rewardShowing = false;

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
            if (_banner != null) HideBanner();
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
            if (_rewardAd != null)
            {
                _rewardAd.OnAdLoaded -= OnRewardLoaded;
                _rewardAd.OnAdLoadFailed -= OnRewardLoadFailed;
                _rewardAd.OnAdDisplayFailed -= OnRewardDisplayFailed;
                _rewardAd.OnAdRewarded -= OnRewardEarned;
                _rewardAd.OnAdClosed -= OnRewardClosed;
                _rewardAd.DestroyAd();
                _rewardAd = null;
            }
        }

        /// <summary>Меню: изменить выбор по персонализированной рекламе (если реклама этому игроку показывается).</summary>
        void AddAdPrivacyOptions(VisualElement menu)
        {
            if (FullVersion.CanShowMenuBanner && AdsAvailable() && !_consentAsking)
                menu.Add(B(T("menu.adPrivacy"), AskAdConsent));
        }
#elif UNITY_EDITOR && !MIRCURIUS_CLOSED_ALPHA
        // Редактор: рекламы нет, но видео за награду «досматривается» сразу — чтобы проверить пробную партию и деньги.
        const bool RewardedSupported = true;
        void UpdateAds() { }
        public void OfferFullScreenAd() { }
        public void OfferEndGameAd() { }
        public bool RewardedReady => true;
        public bool ShowRewarded(Action onReward) { onReward?.Invoke(); return true; }
        void AddAdPrivacyOptions(VisualElement menu) { }
#else
        const bool RewardedSupported = false;
        void UpdateAds() { }
        public void OfferFullScreenAd() { }
        public void OfferEndGameAd() { }
        public bool RewardedReady => false;
        public bool ShowRewarded(Action onReward) => false;
        void AddAdPrivacyOptions(VisualElement menu) { }
#endif
    }
}
