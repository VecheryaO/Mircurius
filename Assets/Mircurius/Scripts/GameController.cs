using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mircurius.Core;
using Mircurius.Services;
using Mircurius.UI;
using Mircurius.View;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mircurius
{
    /// <summary>Дирижёр партии: очередь ходов, ввод игрока, ИИ, анимации, сохранение, связь модели с картой и UI.</summary>
    public sealed class GameController : MonoBehaviour
    {
        [SerializeField] float _aiStepDelay = 0.45f;
        // Шаг фишки по карте: человек видит каждый шаг (со звуком и счётчиком), ИИ — быстрее.
        const float HumanStepSeconds = 0.3f, AiStepSeconds = 0.2f;

        const string PrefAiSpeed = "mircurius.aiSpeed", PrefAutoEnd = "mircurius.autoEnd",
            PrefTutorial = "mircurius.tutorialSeen", PrefCoachDone = "mircurius.coachDone",
            PrefVibrate = "mircurius.vibrate", PrefXp = "mircurius.xp", PrefGuideDone = "mircurius.guideDone";
        static string MissionPref(int i) => "mircurius.mission." + Campaign.Missions[i].Id;
        static int MissionStars(int i) => i >= 0 && i < Campaign.Missions.Length ? Mathf.Clamp(PlayerPrefs.GetInt(MissionPref(i), 0), 0, 3) : 0;
        // Статистика за всё время (только на этом устройстве).
        const string StGames = "mircurius.stats.games", StWins = "mircurius.stats.wins",
            StBest = "mircurius.stats.best", StDeliv = "mircurius.stats.deliveries",
            StSoloBest = "mircurius.stats.soloBest", StDailyPrefix = "mircurius.daily.";

        Game _game;
        GameSettings _lastSettings;
        MapView _map;
        GameUI _ui;
        MapCamera _cam;
        Camera _camera;
        Material _shipMat;
        readonly Dictionary<Ship, ShipView> _ships = new Dictionary<Ship, ShipView>();

        TurnPhase _phase;
        int _roll;
        List<MapGraph.Move> _moves;
        MapGraph.Move _hover, _selected;
        readonly List<LocText> _report = new List<LocText>();
        Coroutine _loop, _portRouteReveal;
        bool _endRequested, _confirmRequested, _rollRequested;
        int _keyChoice = -1, _forcedChoice = -1;

        /// <summary>Собрать карту в текущем стиле и подстроить под него свечение, фишки и подписи.</summary>
        void BuildMap(Game g)
        {
            _map.Build(g);
            ApplyMapLook();
        }

        void ApplyMapLook()
        {
            PostFx.Refresh();
            _ui.SetMapLook(_map.Look);
            if (_shipMat != null) _shipMat.SetFloat("_Intensity", ShipGlow);
        }

        float ShipGlow => _map.Look.Light ? 1f : 1.8f;

        void ChangeMapStyle(int style)
        {
            ViewPrefs.MapStyle = (MapTheme)style;
            // Перерисовываются только слои карты: фишки судов и идущий ход не трогаем.
            _map.Restyle();
            ApplyMapLook();
            if (_game != null) RefreshAll();
        }

        int AiSpeed => Mathf.Clamp(PlayerPrefs.GetInt(PrefAiSpeed, 1), 1, 4);
        bool AutoEnd => PlayerPrefs.GetInt(PrefAutoEnd, 1) == 1;
        static string SavePath
        {
            get
            {
#if MIRCURIUS_REVIEW_GUEST
                if (FullVersion.GuestSession)
                    return Path.Combine(Application.persistentDataPath, "mircurius_review_save.txt");
#endif
                return Path.Combine(Application.persistentDataPath, "mircurius_save.txt");
            }
        }

        // PlayerPrefs "mircurius.touchUi" = 1 включает мобильный интерфейс на ПК (для проверки раскладки).
        static bool IsTouchDevice => Application.isMobilePlatform || PlayerPrefs.GetInt("mircurius.touchUi", 0) == 1
            || (Touchscreen.current != null && Mouse.current == null);

        void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
            LocBootstrap.Init();

            _camera = Camera.main;
            _cam = _camera.GetComponent<MapCamera>() ?? _camera.gameObject.AddComponent<MapCamera>();
            Sfx.Init(_camera.gameObject);
            Music.Init(_camera.gameObject);
            PostFx.Init(_camera);

            var mapGo = new GameObject("Map");
            _map = mapGo.AddComponent<MapView>();

            var uiGo = new GameObject("UI");
            _ui = uiGo.AddComponent<GameUI>();
            _ui.Init(IsTouchDevice);
            _cam.PointerOverUI = () => Pointer.current != null && (_ui.IsPointerOverUI(Pointer.current.position.ReadValue()) || _ui.ModalOpen);
            _cam.FreeViewport = _ui.FreeMapViewport;
            _ui.ActiveShipPos = () =>
                _game != null && !_game.IsOver && _ships.TryGetValue(_game.ActiveShip, out var sv) && sv != null && sv.gameObject.activeSelf
                    ? (Vector2)sv.transform.position : (Vector2?)null;

            _ui.OnRoll += HumanRoll;
            _ui.OnEndTurn += () => _endRequested = true;
            _ui.OnConfirmMove += () => _confirmRequested = true;
            _ui.OnTake += c =>
            {
                if (_game == null || _game.Active.IsAI || (_phase != TurnPhase.PreRoll && _phase != TurnPhase.PostMove)) return;
                if (_game.TakeContract(_game.ActiveShip, c))
                {
                    Sfx.Play(SfxKind.Take);
                    _ui.ClearPreview();
                    if (_guide && _ui.GuideStep == "take") GuideAfterTake();
                    RefreshAll();
                }
            };
            _ui.OnReroll += () => { _game.BrokerReroll(_game.ActiveShip); _ui.ClearPreview(); RefreshAll(); };
            _ui.OnFleet += OpenFleet;

            // v1.3 «Живое море»: карты, терминалы, слежка за выгодным фрахтом, опасности на карте.
            _ui.OnPlayCard += t =>
            {
                if (!HumanCanAct()) return;
                if (_game.PlayCard(_game.ActiveShip, t))
                {
                    Sfx.Play(SfxKind.Take);
                    _ui.Toast(Loc.F("toast.card", Loc.T("card." + t)));
                    RefreshAll();
                }
            };
            _ui.OnBuyTerminal += () =>
            {
                if (!HumanCanAct()) return;
                if (_game.BuyTerminal(_game.Active))
                {
                    Sfx.Play(SfxKind.Coins);
                    _ui.Toast(Loc.T("toast.terminal"), 3f);
                    RefreshAll();
                    Games.Check(_game);
                }
            };
            _ui.OnWatch += c =>
            {
                var me = _ui.HumanCompany;
                if (_game == null || me == null) return;
                _game.ToggleWatch(me, c);
                if (me.WatchId == c.Id) _ui.Toast(Loc.T("toast.watch"));
                RefreshAll();
            };
            _map.HazardAt = n => _game?.HazardAt(n);
            _ui.GuideWorld = () => _guideTarget;
            _ui.InTutorial = () => _guide;

            // v1.2: полная версия (Google Play Billing) и достижения (на устройстве + Play Games).
            _ui.FullOwned = () => FullVersion.Unlocked;
            _ui.TrialPending = () => FullVersion.TrialPending;
            _ui.OnUpsell += ShowUpsell;
            _ui.OnAdBonus += WatchAdBonus;
            FullVersion.Changed += OnFullVersionChanged;
            FullVersion.Failed += code => _ui.Toast(Loc.T(code == "deferred" ? "full.deferred" : code == "unavailable" ? "full.unavailable" : "full.failed"), 3f);
            Games.Unlocked += id =>
            {
                Sfx.Play(SfxKind.Coins, 0.7f);
                _ui.Toast(Loc.F("toast.achievement", Loc.T("ach." + id + ".title")), 3f);
            };
            _wasOwned = FullVersion.Owned;
            FullVersion.Init();
            Games.Init();
            _ui.OnPreviewContract += c => UpdateRoutes(c, framePreview: true);
            _ui.OnMenu += OpenMenu;
            _ui.OnFocusShip += FocusMyShip;
            _ui.OnShowResults += () => _ui.ShowGameOver(Rematch, ShowSetupScreen);
            _ui.OnRematch += Rematch;
            _ui.OnNewGame += ShowSetupScreen;
            _ui.OnLanguageChanged += ChangeLanguage;
        }

        void Start()
        {
            // Фон-превью карты за экраном настройки.
            var preview = new Game(new GameSettings { Players = { new PlayerSetup { Name = "-", IsAI = true } } });
            BuildMap(preview);
            _camera.orthographicSize = IsTouchDevice ? 6.5f : 7.5f;
            _camera.transform.position = new Vector3(4f, 1.5f, -10f);
            ShowSetupScreen();
            // Первый запуск: предложить обучение «Первый рейс» (или карточки правил).
            if (PlayerPrefs.GetInt(PrefTutorial, 0) == 0)
                _ui.ShowChoice(Loc.T("guide.offer.title"), Loc.T("guide.offer.text"), false, Loc.T("guide.offer.yes"), Loc.T("guide.offer.no"), pick =>
                {
                    PlayerPrefs.SetInt(PrefTutorial, 1);
                    PlayerPrefs.Save();
                    if (pick == 0) StartGuide(Loc.T("setup.defaultName"));
                    else ShowRules();
                }, Art.MenuBackground());
        }

        // ───────────────────────── экраны и меню ─────────────────────────

        void ShowSetupScreen()
        {
            StopGame();
            Music.PlayMenu();
            _ui.CampaignData = new CampaignInfo
            {
                StarsOf = MissionStars,
                Xp = PlayerPrefs.GetInt(PrefXp, 0),
                OnPlay = StartMission,
                OnGuide = StartGuide,
            };
            _ui.ShowSetup(StartGame, File.Exists(SavePath) ? ContinueGame : (Action)null, ShowRules, OpenMenu, StartDaily, DailyInfo());
        }

        // ───────────────────────── полная версия и достижения ─────────────────────────

        bool _wasOwned;   // задаётся в Awake (PlayerPrefs нельзя читать в инициализаторе поля MonoBehaviour)

        void OnFullVersionChanged()
        {
            if (_ui.UpsellOpen) ShowUpsell();
            bool owned = FullVersion.Owned;
            if (owned && _game != null) _game.Settings.FullVersion = true;   // купили посреди партии — третье судно сразу
            if (owned != _wasOwned)
            {
                _wasOwned = owned;
                if (owned) _ui.Toast(Loc.T("full.thanks"), 3f);
                if (_game == null && !_ui.UpsellOpen) ShowSetupScreen();      // снять замки на экране настройки
            }
        }

        void ShowUpsell() => _ui.ShowUpsell(new UpsellModel
        {
            Owned = FullVersion.Owned, Busy = FullVersion.Busy, Ready = FullVersion.Ready, Price = FullVersion.Price,
            OnBuy = FullVersion.Buy, OnRestore = FullVersion.Restore,
            Trial = FullVersion.TrialPending, Video = _ui.RewardedOffered, OnVideo = WatchTrialVideo,
        });

        /// <summary>Бесплатная версия: видео за одну партию в платном режиме («Соло», сценарий, сильный ИИ, партия дня).</summary>
        void WatchTrialVideo()
        {
            if (FullVersion.Owned || FullVersion.TrialPending) return;
            bool shown = _ui.ShowRewarded(() =>
            {
                FullVersion.GrantTrial();
                Sfx.Play(SfxKind.Coins);
                _ui.Toast(Loc.T("full.trialReady"), 4f);
                // Снять замки на экране настройки; в партии — обновить открытое окно.
                if (_game == null) ShowSetupScreen();
                else if (_ui.UpsellOpen) ShowUpsell();
            });
            if (!shown) _ui.Toast(Loc.T("ad.unavailable"), 3f);
        }

        /// <summary>Бесплатная версия, партия против ИИ: деньги за видео раз в несколько раундов.</summary>
        void WatchAdBonus()
        {
            if (!HumanCanAct() || !_game.CanTakeAdBonus(_game.Active)) return;
            var game = _game;
            var me = game.Active;
            bool shown = _ui.ShowRewarded(() =>
            {
                // Награда приходит после видео: партия и ход должны быть те же.
                if (_game != game || !game.TakeAdBonus(me)) return;
                Sfx.Play(SfxKind.Coins);
                _ui.Toast(Loc.F("toast.adBonus", Money.Fmt(Rules.AdBonus)), 3f);
                RefreshAll();
            });
            if (!shown) _ui.Toast(Loc.T("ad.unavailable"), 3f);
        }

        /// <summary>Партия использует то, что есть только в полной версии (или в пробной партии за видео).</summary>
        static bool NeedsFull(GameSettings s)
        {
            if (s.Mission >= 0) return s.Mission < Campaign.Missions.Length && !Campaign.Missions[s.Mission].Free;
            return s.Mode == VictoryMode.Solo || s.Daily || s.Scenario != Scenario.None || s.AiLevel >= 2;
        }

        void ShowAchievements() => _ui.ShowAchievements(new AchievementsModel
        {
            IsUnlocked = Games.IsUnlocked,
            ScenariosDone = Games.ScenariosCompleted,
            ScenariosTotal = Enum.GetValues(typeof(Scenario)).Length - 1,
            BestSolo = Games.BestScore(Achievements.BoardSolo),
            BestWorth = Games.BestScore(Achievements.BoardWorth),
            GamesAvailable = Games.Available,
            SignedIn = Games.SignedIn,
            OnSignIn = () => Games.SignIn(ok => { if (ok) ShowAchievements(); else _ui.Toast(Loc.T("ach.signInFailed"), 3f); }),
            OnShowAchievements = Games.ShowAchievements,
            OnShowLeaderboards = Games.ShowLeaderboards,
        });

        /// <summary>«Партия дня»: «Соло» с общим для всех seed и сценарием по дате.</summary>
        void StartDaily(string playerName) => StartGame(Game.DailySettings(DateTime.Today, playerName));

        string DailyInfo()
        {
            int best = PlayerPrefs.GetInt(StDailyPrefix + Game.DailyKey(DateTime.Today), 0);
            var s = Game.DailySettings(DateTime.Today, "-");
            string scen = Loc.T("scen." + s.Scenario);
            return best > 0 ? Loc.F("setup.dailyBest", scen, best) : Loc.F("setup.dailyHint", scen, Money.Fmt(Rules.SoloTarget), s.Rounds);
        }

        // ───────────────────────── флот и финансы ─────────────────────────

        void OpenFleet()
        {
            if (_game == null || _game.IsOver || _game.Active.IsAI) return;
            if (_phase != TurnPhase.PreRoll && _phase != TurnPhase.PostMove && _phase != TurnPhase.Skipped) return;
            _ui.ShowFleet(new FleetActions
            {
                Upgrade = u =>
                {
                    if (_game.BuyUpgrade(_game.ActiveShip, u)) { Sfx.Play(SfxKind.Take); RefreshAll(); Games.Check(_game); _ui.Toast(Loc.F("toast.upgrade", Loc.T("upg." + u))); }
                },
                Repair = () =>
                {
                    if (_game.Repair(_game.ActiveShip)) { Sfx.Play(SfxKind.Take); RefreshAll(); _ui.Toast(Loc.T("toast.repair")); }
                },
                Sell = s =>
                {
                    if (_game.SellShip(s) <= 0) return;
                    if (_ships.TryGetValue(s, out var v)) { Destroy(v.gameObject); _ships.Remove(s); }
                    SettleSlots(); RefreshAll(); Sfx.Play(SfxKind.Coins);
                },
                Buy = cls =>
                {
                    var s = _game.BuyShip(_game.Active, cls);
                    if (s != null) { SpawnShipView(s); SettleSlots(); RefreshAll(); Games.Check(_game); Sfx.Play(SfxKind.Horn, 0.6f); _ui.Toast(Loc.F("toast.newShip", s.Name)); }
                },
                Borrow = () => { _game.Borrow(_game.Active); Sfx.Play(SfxKind.Coins); RefreshAll(); },
                Repay = () => { _game.Repay(_game.Active); RefreshAll(); },
                Insure = on => { _game.SetInsured(_game.Active, on); RefreshAll(); },
            });
        }

        void ShowRules()
        {
            _ui.ShowTutorial(() => { PlayerPrefs.SetInt(PrefTutorial, 1); PlayerPrefs.Save(); });
        }

        void OpenMenu()
        {
            var m = new MenuModel
            {
                InGame = _game != null,
                Sound = Sfx.Enabled,
                AutoEnd = AutoEnd,
                Vibrate = PlayerPrefs.GetInt(PrefVibrate, 1) == 1,
                OnVibrate = on => { PlayerPrefs.SetInt(PrefVibrate, on ? 1 : 0); PlayerPrefs.Save(); },
                Stats = StatsText(),
                AiSpeed = AiSpeed,
                OnRules = ShowRules,
                OnSound = on => Sfx.Enabled = on,
                OnAutoEnd = on => { PlayerPrefs.SetInt(PrefAutoEnd, on ? 1 : 0); PlayerPrefs.Save(); },
                OnAiSpeed = v => { PlayerPrefs.SetInt(PrefAiSpeed, v); PlayerPrefs.Save(); },
                OnLanguage = ChangeLanguage,
                Music = Music.Enabled,
                OnMusic = on => Music.Enabled = on,
                Glow = PostFx.Enabled,
                OnGlow = on => PostFx.Enabled = on,
                OnMapStyle = ChangeMapStyle,
                FullOwned = FullVersion.Owned,
                OnFullVersion = ShowUpsell,
#if MIRCURIUS_REVIEW_GUEST
                OnGuestSignIn = FullVersion.SignInGuest,
#endif
                OnAchievements = ShowAchievements,
                OnNewGame = () => _ui.ShowConfirm(Loc.T("menu.newGame"), Loc.T("menu.newGameConfirm"), Loc.T("btn.yes"), Loc.T("btn.no"), ShowSetupScreen),
            };
            // Выход из приложения есть только там, где он уместен (Android, ПК-сборка).
            if (!Application.isEditor && Application.platform != RuntimePlatform.WebGLPlayer)
                m.OnQuit = () => _ui.ShowConfirm(Loc.T("menu.quit"), Loc.T(_game != null ? "menu.quitSaved" : ""), Loc.T("btn.yes"), Loc.T("btn.no"), Application.Quit);
            _ui.ShowMenu(m);
        }

        void ChangeLanguage(string code)
        {
            LocBootstrap.SetLanguage(code);
            if (_game == null) { ShowSetupScreen(); return; }
            // В партии: пересобираем интерфейс на новом языке, ход продолжается.
            _ui.BindGame(_game);
            RefreshAll();
        }

        void StopGame()
        {
            StopPortRouteReveal();
            if (_loop != null) StopCoroutine(_loop);
            _loop = null;
            foreach (var v in _ships.Values) if (v) Destroy(v.gameObject);
            _ships.Clear();
            _ui.Unbind();
            _game = null;
            _guide = false;
            _guideTarget = null;
            _ui.GuideStep = null;
            _ui.GuideContract = null;
            _ui.Career = null;
            if (_map != null) _map.ClearMoves();
        }

        bool HumanCanAct() => _game != null && !_game.IsOver && !_game.Active.IsAI
            && (_phase == TurnPhase.PreRoll || _phase == TurnPhase.PostMove || _phase == TurnPhase.Skipped);

        // ───────────────────────── кампания и обучение ─────────────────────────

        void StartMission(int index, string playerName)
        {
            if (index < 0 || index >= Campaign.Missions.Length) return;
            var m = Campaign.Missions[index];
            if (!m.Free && !FullVersion.Unlocked) { ShowUpsell(); return; }
            StartGame(m.Build(string.IsNullOrEmpty(playerName) ? Loc.T("setup.defaultName") : playerName, Environment.TickCount, index));
        }

        bool _guide, _guidePending;
        Vector2? _guideTarget;
        int _guideTurns;

        /// <summary>
        /// Обучение «Первый рейс»: короткая партия против лёгкого соперника, стрелки ведут по первому
        /// рейсу — взять груз, бросить кубик, выбрать ход, завершить ход — до первой доставки.
        /// </summary>
        void StartGuide(string playerName)
        {
            var s = new GameSettings
            {
                Mode = VictoryMode.Capital, Rounds = 20, Events = true, Deadlines = true, Broker = false, Fees = true,
                Finance = false, Specialization = false, AiLevel = 0, Terminals = true, Tactics = true, Hazards = true, Wear = false,
                Seed = 20261203,
            };
            s.Players.Add(new PlayerSetup { Name = string.IsNullOrEmpty(playerName) ? Loc.T("setup.defaultName") : playerName, IsAI = false });
            s.Players.Add(new PlayerSetup { Name = Loc.T("co.1"), IsAI = true, AiLevel = 0 });
            _guidePending = true;
            StartGame(s);
        }

        /// <summary>Лучший для обучения контракт в порту судна (короткий доступный рейс, при равенстве — наибольшая чистая выгода).</summary>
        Contract GuideBestContract(Ship ship)
        {
            int port = _game.Map.Nodes[ship.Node].Port;
            if (port < 0 || _game.PortClosed(port) || ship.FreeHolds == 0) return null;
            Contract best = null;
            int bestDistance = int.MaxValue;
            long bestNet = long.MinValue;
            foreach (var c in _game.Market[port])
            {
                if (_game.TakeCost(ship, c, out _) != 0) continue;
                var est = _game.EstimateDelivery(ship, c);
                if (est.TooLate) continue;
                if (est.Distance < bestDistance || (est.Distance == bestDistance && est.Net > bestNet))
                {
                    bestDistance = est.Distance;
                    bestNet = est.Net;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>Шаг обучения в порту: предложить груз, если есть что взять, иначе — следующий шаг.</summary>
        void GuidePortStep(Ship ship, string otherwise)
        {
            var c = ship.HasCargo && ship.FreeHolds == 0 ? null : GuideBestContract(ship);
            // Один груз уже взят — дальше не настаиваем, чтобы не забить трюмы попутными грузами.
            if (c != null && !ship.HasCargo) { _ui.GuideContract = c; _ui.GuideStep = "take"; }
            else { _ui.GuideContract = null; _ui.GuideStep = otherwise; }
        }

        void GuideAfterTake()
        {
            _ui.GuideContract = null;
            _ui.GuideStep = _phase == TurnPhase.PreRoll ? "roll" : "end";
        }

        void GuideFinish(bool delivered)
        {
            _guide = false;
            _guideTarget = null;
            _ui.GuideStep = null;
            _ui.GuideContract = null;
            if (!delivered) return;
            PlayerPrefs.SetInt(PrefGuideDone, 1);
            PlayerPrefs.SetInt(PrefCoachDone, 1);
            PlayerPrefs.Save();
            var receipt = _report.Where(line => DeliveryEntry(line) != null).Select(line => line.ToString());
            string message = string.Join("\n\n", receipt.Append(Loc.T("guide.done.text")));
            _ui.ShowMessage(Loc.T("guide.done.title"), message, false, Loc.T("btn.ok"), null);
        }

        void StartGame(GameSettings settings)
        {
            // Пробная партия за видео расходуется только партией в платном режиме и открывает её целиком (и третье судно).
            bool trial = !FullVersion.Owned && FullVersion.TrialPending && NeedsFull(settings);
            if (trial) FullVersion.ConsumeTrial();
            settings.FullVersion = FullVersion.Owned || trial;
            DeleteSave();
            _lastSettings = settings;
            Begin(new Game(settings));
        }

        void ContinueGame()
        {
            Game g = null;
            try { g = Game.Deserialize(File.ReadAllText(SavePath)); }
            catch (Exception e) { Debug.LogWarning("[Mircurius] Save read failed: " + e.Message); }
            if (g == null)
            {
                DeleteSave();
                ShowSetupScreen();
                _ui.Toast(Loc.T("toast.saveBroken"), 3f);
                return;
            }
            _lastSettings = g.Settings;
            Begin(g);
        }

        void Rematch()
        {
            var s = _lastSettings ?? _game?.Settings;
            if (s == null) { ShowSetupScreen(); return; }
            // Задание кампании переигрывается тем же заданием (с новой раскладкой).
            if (s.Mission >= 0 && s.Players.Count > 0) { StartMission(s.Mission, s.Players[0].Name); return; }
            var copy = new GameSettings
            {
                Mode = s.Mode, Rounds = s.Rounds, Events = s.Events, Specialization = s.Specialization,
                Deadlines = s.Deadlines, Broker = s.Broker, Fees = s.Fees,
                // «Партия дня» переигрывается той же самой раскладкой — можно улучшить свой результат.
                Seed = s.Daily ? s.Seed : Environment.TickCount, Daily = s.Daily,
                PassPorts = s.PassPorts, AiLevel = s.AiLevel, Scenario = s.Scenario, Finance = s.Finance,
                Terminals = s.Terminals, Tactics = s.Tactics, Hazards = s.Hazards, Wear = s.Wear,
                Players = s.Players.Select(p => new PlayerSetup { Name = p.Name, IsAI = p.IsAI, StartClass = p.StartClass, AiLevel = p.AiLevel }).ToList()
            };
            // Пробная партия кончилась — платный режим снова за покупку или новое видео.
            if (NeedsFull(copy) && !FullVersion.Unlocked) { ShowUpsell(); return; }
            StopGame();
            StartGame(copy);
        }

        void Begin(Game g)
        {
            StopGame();
            _game = g;
            BuildMap(_game);
            _shipMat = new Material(Shader.Find("Mircurius/Unlit Vertex Color"));
            _shipMat.SetFloat("_Intensity", ShipGlow);
            foreach (var c in _game.Companies) foreach (var s in c.Ships) SpawnShipView(s);
            SettleSlots();

            _ui.BindGame(_game);
            _ui.SoloRecordLine = null;
            Music.PlaySea();
            _guide = _guidePending && !g.IsOver;
            _guidePending = false;
            _guideTurns = 0;
            _ui.Coach = !_guide && PlayerPrefs.GetInt(PrefCoachDone, 0) == 0 && _game.Companies.Any(c => !c.IsAI);
            Debug.Log($"[Mircurius] Game: {g.Companies.Count} companies, round {g.Round}/{g.Settings.Rounds}, lang={Loc.Current}, touch={IsTouchDevice}");
            _loop = StartCoroutine(GameLoop());
        }

        void SaveGame()
        {
            if (_game == null || _game.IsOver) return;
            try { File.WriteAllText(SavePath, _game.Serialize()); }
            catch (Exception e) { Debug.LogWarning("[Mircurius] Save failed: " + e.Message); }
        }

        static void DeleteSave()
        {
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch (Exception) { }
        }

        void SpawnShipView(Ship s)
        {
            int slot = _game.Companies.SelectMany(c => c.Ships).ToList().IndexOf(s);
            var v = ShipView.Create(_map.transform, s, Palette.Company(s.Owner), _shipMat, slot);
            v.Snap(_map.NodePos(s.Node));
            _ships[s] = v;
        }

        void RefreshAll()
        {
            if (_game == null) return;
            _ui.RefreshTop();
            _ui.RefreshCompanies();
            _ui.RenderTurn(_phase, _roll, _report, _selected);
            _map.RefreshPortState();
            UpdateRoutes(_ui.Previewed);
        }

        /// <summary>Маршруты грузов на карте и подписи важных портов.</summary>
        void UpdateRoutes(Contract focus, bool framePreview = false)
        {
            _ui.HotPorts.Clear();
            if (_game == null || _game.IsOver || _game.Active.IsAI) { _map.ShowCargoRoutes(null, null, Color.clear); return; }
            var ship = _game.ActiveShip;
            var holds = new List<MapGraph.Move>();
            foreach (var h in ship.Holds)
            {
                if (h == null) continue;
                _ui.HotPorts.Add(h.To);
                holds.Add(_game.Map.ShortestPath(ship.Node, _game.Map.PortNode[h.To], _game.EdgeBlocked)
                          ?? _game.Map.ShortestPath(ship.Node, _game.Map.PortNode[h.To], null));
            }
            int port = _game.Map.Nodes[ship.Node].Port;
            if (port >= 0 && (_phase == TurnPhase.PreRoll || _phase == TurnPhase.PostMove))
                foreach (var c in _game.Market[port]) _ui.HotPorts.Add(c.To);
            MapGraph.Move focusPath = null;
            if (focus != null)
            {
                _ui.HotPorts.Add(focus.To);
                focusPath = _game.EstimateDelivery(ship.Node, focus).Path;
                if (framePreview && focusPath != null) _cam.FrameRoutes(_map, new[] { focusPath }, _cam.MinSize);
            }
            _map.ShowCargoRoutes(holds, focusPath, Palette.Company(ship.Owner));
        }

        // ───────────────────────── главный цикл ─────────────────────────

        IEnumerator GameLoop()
        {
            int lastRound = _game.Round;
            int newsSeen = _game.Log.Count;
            bool humans = _game.Companies.Any(c => !c.IsAI);
            long[] worthAtRound = _game.Companies.Select(c => c.NetWorth).ToArray();
            while (!_game.IsOver)
            {
                var comp = _game.Active;
                var ship = _game.ActiveShip;
                if (comp.IsAI) _ui.GuideStep = null;
                foreach (var kv in _ships) kv.Value.SetSelected(kv.Key == ship);
                _ui.ClosePortCard();
                _report.Clear();
                _roll = 0;
                _moves = null; _hover = null; _selected = null;
                _ui.ClearPreview();
                _map.ClearMoves();

                // Автосохранение в начале каждого хода: Android может выгрузить свёрнутую игру.
                SaveGame();

                // Сначала обновляем панели (дата, чей ход), потом показываем новости.
                _phase = comp.IsAI ? TurnPhase.Ai : TurnPhase.PreRoll;
                RefreshAll();

                if (_game.Round != lastRound)
                {
                    int finished = lastRound;
                    lastRound = _game.Round;
                    // В окно новостей — только новости; шторма, пираты и выгодные фрахты идут в ленту внизу карты.
                    var newsEntries = _game.Log.Skip(newsSeen).Where(e => e.Company == -1 && e.Kind == LogKind.News).ToList();
                    var news = newsEntries.Select(e => e.Text.ToString()).ToList();
                    // Окно — только если включено в настройках; иначе события видны плашками вверху и в журнале.
                    if (news.Count > 0 && humans && ViewPrefs.NewsWindow)
                    {
                        bool closed = false;
                        Sfx.Play(SfxKind.News);
                        var art = newsEntries.Select(e => Art.ForKey(e.Text.Key)).FirstOrDefault(t => t != null);
                        _ui.ShowMessage(Loc.F("news.window", _game.DateLabel), string.Join("\n\n", news), false, Loc.T("btn.ok"), () => closed = true, art, card: true);
                        while (!closed) yield return null;
                    }
                    // Итоги раунда: кто сколько заработал (если окно включено в настройках).
                    if (humans && ViewPrefs.RoundSummary) _ui.ShowRoundSummary(finished, worthAtRound);
                    worthAtRound = _game.Companies.Select(c => c.NetWorth).ToArray();
                }
                newsSeen = _game.Log.Count;

                // Кадр на раскладку панелей: иначе в первом ходу свободная область карты ещё не известна
                // и судно может остаться под верхней панелью.
                yield return null;
                _cam.AutoFocus(_map.NodePos(ship.Node));
                var begin = new StepReport();
                bool canAct = _game.BeginShipTurn(begin);
                _report.AddRange(begin.Lines);
                RefreshPhase(comp.IsAI ? TurnPhase.Ai : TurnPhase.PreRoll);
                ShowDeliveries(ship, begin, !comp.IsAI || AiSpeed == 1);   // порт назначения открылся, пока судно ждало в нём

                if (!canAct)
                {
                    if (_guide && !comp.IsAI) _ui.GuideStep = "end";
                    RefreshPhase(comp.IsAI ? TurnPhase.Ai : TurnPhase.Skipped);
                    if (comp.IsAI) yield return new WaitForSeconds(_aiStepDelay * 2 / AiSpeed);
                    else yield return WaitEnd();
                }
                else if (comp.IsAI) yield return AiTurn(ship);
                else yield return HumanTurn(comp, ship);

                bool newRound = _game.EndShipTurn();
                if (newRound) _map.RefreshPortState();
            }

            DeleteSave();
            RecordStats();
            Games.Check(_game);
            Games.SubmitScores(_game);
            _phase = TurnPhase.Over;
            _report.Clear();
            foreach (var v in _ships.Values) v.SetSelected(false);
            _map.ClearMoves();
            RefreshAll();
            Sfx.Play(SfxKind.Horn);
            _ui.ShowGameOver(Rematch, ShowSetupScreen);
        }

        void RefreshPhase(TurnPhase p)
        {
            _ui.ClosePortCard();
            _phase = p;
            RefreshAll();
        }

        IEnumerator WaitEnd()
        {
            _endRequested = false;
            while (!_endRequested) yield return null;
        }

        // ───────────────────────── ход человека ─────────────────────────

        IEnumerator HumanTurn(Company comp, Ship ship)
        {
            if (_game.Companies.Count(c => !c.IsAI) > 1)
                _ui.Toast(Loc.F("toast.turn", comp.Name));

            if (_guide)
            {
                _guideTurns++;
                GuidePortStep(ship, "roll");
                RefreshAll();
            }

            _rollRequested = false;
            while (!_rollRequested) yield return null;

            _ui.ClearPreview();
            if (_guide) { _ui.GuideStep = null; _ui.GuideContract = null; }
            _roll = _game.RollDice();
            yield return AnimateDice(Palette.Company(comp.Index), false);
            _moves = _game.Destinations(ship, _roll);
            if (_moves.Count == 0)
            {
                _report.Add(new LocText("rep.noMoves"));
                if (_guide) _ui.GuideStep = "end";
                RefreshPhase(TurnPhase.PostMove);
                yield return WaitEnd();
                yield break;
            }
            if (_guide)
            {
                // Стрелка над лучшим ходом — тем, что выбрал бы ИИ.
                var best = AiPlanner.ChooseMove(_game, ship, _moves);
                _guideTarget = best != null ? _map.NodePos(best.End) : (Vector2?)null;
                _ui.GuideStep = "sail";
            }
            RefreshPhase(TurnPhase.Choose);
            // Показываем все варианты хода (масштаб меняется, только если так задано в настройках камеры).
            _cam.AutoFrame(_map, _moves, _ui.Touch ? 2.6f : 2.2f);

            MapGraph.Move chosen = null;
            _keyChoice = -1;
            _forcedChoice = -1;
            _confirmRequested = false;
            _selected = null;
            if (_moves.Count == 1 && _ui.Touch) Select(_moves[0]);
            var pointer = Pointer.current;
            Vector2 lastPos = pointer != null ? pointer.position.ReadValue() : Vector2.zero;
            while (chosen == null)
            {
                pointer = Pointer.current;
                var kb = Keyboard.current;
                bool isMouse = pointer is Mouse;
                Vector2 pos = pointer != null ? pointer.position.ReadValue() : lastPos;

                if (kb != null && kb.tabKey.wasPressedThisFrame && !_ui.ModalOpen)
                {
                    _keyChoice = (_keyChoice + 1) % _moves.Count;
                    Select(_moves[_keyChoice]);
                }
                if (isMouse && (pos - lastPos).sqrMagnitude > 4f) _keyChoice = -1;
                lastPos = pos;

                _hover = isMouse && _keyChoice < 0 && !_ui.ModalOpen ? PickAt(pos) : null;

                bool released = pointer != null && pointer.press.wasReleasedThisFrame;
                if (released && !_cam.DraggedThisPress && !_ui.ModalOpen && !_ui.IsPointerOverUI(pos))
                {
                    var tapped = PickAt(pos);
                    if (tapped != null)
                    {
                        // Мышь: клик сразу отправляет судно. Касание: первый тап выбирает, второй — подтверждает.
                        if (isMouse || (_selected != null && _selected.End == tapped.End)) chosen = tapped;
                        else Select(tapped);
                    }
                }
                if (kb != null && !_ui.ModalOpen && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                    chosen = _selected ?? _hover ?? (_moves.Count == 1 ? _moves[0] : null);
                if (_confirmRequested && _selected != null) chosen = _selected;
                _confirmRequested = false;
                if (_forcedChoice >= 0 && _forcedChoice < _moves.Count) chosen = _moves[_forcedChoice];

                float ringScale = Mathf.Clamp(_camera.orthographicSize / 4f, 1f, 2.2f);
                _map.ShowMoves(_moves, _hover ?? _selected, Palette.Company(comp.Index), Mathf.Sin(Time.time * 5f) * 0.5f + 0.5f, ringScale);
                yield return null;
            }
            _selected = null;
            _map.ClearMoves();
            if (_guide) { _ui.GuideStep = null; _guideTarget = null; }
            yield return DoMove(ship, chosen, false);

            bool inPort = _game.Map.Nodes[ship.Node].Port >= 0;
            if (_guide)
            {
                if (comp.Delivered + comp.DeliveredLate > 0) GuideFinish(true);
                else if (_guideTurns >= 12) GuideFinish(false);
                else if (inPort) GuidePortStep(ship, "end");
                else _ui.GuideStep = AutoEnd ? null : "end";
            }
            if (comp.Delivered + comp.DeliveredLate > 0 && _ui.Coach)
            {
                _ui.Coach = false;
                PlayerPrefs.SetInt(PrefCoachDone, 1);
                PlayerPrefs.Save();
            }
            // В открытом море после хода делать нечего — ход завершается сам (настройка в меню).
            if (!inPort && AutoEnd && !_ui.Coach)
            {
                RefreshPhase(TurnPhase.PostMove);
                yield return new WaitForSeconds(0.6f);
                // Ход завершился сам — та же пауза между ходами, что и кнопка «Завершить ход».
                _ui.OfferFullScreenAd();
                yield break;
            }
            RefreshPhase(TurnPhase.PostMove);
            yield return WaitEnd();
        }

        void Select(MapGraph.Move m)
        {
            if (_selected == m) return;
            _selected = m;
            _cam.AutoFrame(_map, new[] { m }, _cam.MinSize);
            RefreshAll();
        }

        void HumanRoll() { if (_phase == TurnPhase.PreRoll) _rollRequested = true; }

        /// <summary>Выбрать вариант хода по номеру (для автотестов и отладки).</summary>
        public int MoveOptions => _phase == TurnPhase.Choose && _moves != null ? _moves.Count : 0;
        public void ChooseMove(int index) => _forcedChoice = index;

        /// <summary>Показать (без подтверждения) самый длинный вариант хода — для скриншотов и отладки.</summary>
        public string PreviewLongestMove()
        {
            if (_phase != TurnPhase.Choose || _moves == null || _moves.Count == 0) return "not choosing";
            var m = _moves.OrderByDescending(x => x.Path.Count).First();
            Select(m);
            return "previewing " + _game.Map.Nodes[m.End].Name;
        }
        public TurnPhase Phase => _phase;
        public Game CurrentGame => _game;
        public GameUI UI => _ui;

        MapGraph.Move PickAt(Vector2 screen)
        {
            if (_moves == null) return null;
            var w = _cam.ScreenToWorld(screen);
            return _map.PickMove(w, _moves, TapRadius(_ui.Touch ? 0.8f : 0.45f, 7f));
        }

        /// <summary>
        /// Радиус попадания по узлу в мировых единицах. На телефоне — не меньше mm миллиметров на экране,
        /// иначе на мелком масштабе по узлу трудно попасть пальцем.
        /// </summary>
        float TapRadius(float world, float mm)
        {
            float r = world * Mathf.Max(1f, _camera.orthographicSize / 4f);
            if (!_ui.Touch) return r;
            float dpi = Screen.dpi > 0 ? Screen.dpi : 320f;
            float perPixel = 2f * _camera.orthographicSize / Mathf.Max(1, Screen.height);
            return Mathf.Max(r, mm / 25.4f * dpi * perPixel);
        }

        IEnumerator DoMove(Ship ship, MapGraph.Move move, bool ai)
        {
            RefreshPhase(TurnPhase.Moving);
            var view = _ships[ship];
            Color routeColor = Palette.Company(ship.Owner);
            bool watched = !ai || (AiSpeed == 1 && _game.Companies.Any(c => !c.IsAI));
            _cam.AutoFrame(_map, new[] { move }, _cam.MinSize);
            if (!ai)
            {
                _map.ShowTravel(move, move.Path.Count - 1, routeColor);
                yield return new WaitForSeconds(0.22f);
            }
            var before = ship.Holds.Where(h => h != null).ToList();
            float perStep = ai ? AiStepSeconds / AiSpeed : HumanStepSeconds;
            yield return view.MoveAlong(_map, move.Path, perStep, left =>
            {
                _ui.StepsLeft = left;
                if (left > 0) _map.ShowTravel(move, left, routeColor);
                if (left < move.Path.Count - 1 && watched) Sfx.Play(SfxKind.Step, 0.45f);
            });
            _ui.StepsLeft = 0;
            _map.ClearMoves();
            var rep = _game.ApplyMove(ship, move);
            _report.AddRange(rep.Lines);
            Games.Check(_game);
            // Сумма компании докрутится, когда к ней долетят монеты доставки.
            bool flyFx = watched && ViewPrefs.FlyFx;
            if (flyFx && DeliveredLines(rep).Count > 0) _ui.HoldMoney(ship.Owner, 1.2f);
            SettleSlots();
            RefreshAll();
            bool human = HumanWatching();
            // Доставленные грузы «выпрыгивают» из фишки над портом (эффект включается в настройках).
            int popped = 0;
            if (flyFx)
                foreach (var h in before)
                    if (Array.IndexOf(ship.Holds, h) < 0) _ui.CargoPop(_map.NodePos(ship.Node), _camera, h.Cargo, popped++);
            int arrived = _game.Map.Nodes[ship.Node].Port;
            if (arrived >= 0 && human && ViewPrefs.PortBanner) _ui.ShowPortBanner(arrived);
            if (!ShowDeliveries(ship, rep, watched) && arrived >= 0 && human) Sfx.Play(SfxKind.Horn, 0.5f);
            if (rep.EventIsBad && human) Vibrate();

            if (rep.Choice != null)
            {
                int pick = -1;
                if (human)
                {
                    Sfx.Play(rep.EventIsBad ? SfxKind.Bad : SfxKind.News);
                    var id = rep.Choice.Id;
                    _ui.ShowChoice(rep.EventTitle.ToString(), rep.EventText.ToString(), rep.EventIsBad,
                        Loc.T($"ev.{id}.opt0"), Loc.T($"ev.{id}.opt1"), i => pick = i, Art.Event(id), card: true);
                    while (pick < 0) yield return null;
                }
                else pick = _game.AiChoice(ship, rep.Choice);
                var res = _game.ResolveChoice(ship, rep.Choice, pick);
                _report.AddRange(res.Lines);
                RefreshAll();
                if (human)
                {
                    bool closed = false;
                    _ui.ShowMessage(res.EventTitle.ToString(), $"{res.EventText}\n\n<color=#75603F>{res.Lines.LastOrDefault()}</color>",
                        res.EventIsBad, Loc.T("btn.ok"), () => closed = true,
                        res.EventText?.Key == "ev.pirateThreat.lucky" ? Art.Event("piratesGone") : Art.Event(rep.Choice.Id));
                    while (!closed) yield return null;
                }
            }
            else if (rep.EventTitle != null)
            {
                bool closed = !human;
                if (!closed)
                {
                    Sfx.Play(rep.EventIsBad ? SfxKind.Bad : SfxKind.News);
                    _ui.ShowMessage(rep.EventTitle.ToString(), $"{rep.EventText}\n\n<color=#75603F>{rep.Lines.LastOrDefault()}</color>",
                        rep.EventIsBad, Loc.T("btn.accept"), () => closed = true, Art.ForKey(rep.EventTitle.Key), card: true);
                }
                while (!closed) yield return null;
            }
            RefreshAll();
        }

        /// <summary>
        /// Доставка (в том числе с опозданием — тогда строка склеена из частей): «+N $» над портом и звон монет.
        /// Если ход видно — монеты летят от порта к деньгам компании; у игрока ещё и короткая вибрация.
        /// Возвращает true, если что-то доставлено.
        /// </summary>
        bool ShowDeliveries(Ship ship, StepReport rep, bool watched)
        {
            var delivered = DeliveredLines(rep);
            bool fx = ViewPrefs.FlyFx;
            if (fx)
                foreach (var l in delivered)
                    if (l.Args != null && l.Args.Length > 2 && l.Args[2] is Cash pay)
                        _ui.FloatText(_map.NodePos(ship.Node), _camera, "+" + pay, Palette.Accent);
            if (delivered.Count > 0)
            {
                Sfx.Play(SfxKind.Coins);
                if (watched && fx) _ui.CoinsFly(_map.NodePos(ship.Node), _camera, ship.Owner, Mathf.Clamp(4 + 2 * delivered.Count, 6, 10));
                if (HumanWatching()) Haptic(70, 200);
            }
            return delivered.Count > 0;
        }

        static List<LocText> DeliveredLines(StepReport rep) =>
            rep.Lines.Select(DeliveryEntry).Where(line => line != null).ToList();

        static LocText DeliveryEntry(LocText line) => line.Key == "rep.delivered" ? line
            : line.Parts?.FirstOrDefault(part => part?.Key == "rep.delivered");

        bool HumanWatching() => !_game.Active.IsAI;

        /// <summary>
        /// Бросок уже сделан (_game.LastDie и бонусы известны). Большой кубик посреди карты катится,
        /// подпрыгивает, грани мелькают и замедляются; ложится на выпавшую грань; затем фишки-бонусы
        /// («+1 двигатель», «+1 событие») и итог. ИИ — короче.
        /// </summary>
        IEnumerator AnimateDice(Color tint, bool fast)
        {
            int die = _game.LastDie, engine = _game.LastEngineBonus, bonus = _game.LastEventBonus, line = _game.LastClassBonus;
            Sfx.Play(SfxKind.Dice);
            if (!ViewPrefs.BigDice)
            {
                // Без кубика посреди карты: грани мелькают только на кубике в панели хода.
                float shortDur = fast ? 0.3f : 0.5f, step = 0.05f;
                int f0 = UnityEngine.Random.Range(1, 7);
                for (float s = 0; s < shortDur; s += step)
                {
                    int f; do { f = UnityEngine.Random.Range(1, 7); } while (f == f0);
                    f0 = f;
                    _ui.SetDiceFace(f0, true);
                    yield return new WaitForSeconds(step);
                    step *= 1.15f;
                }
                Sfx.Play(SfxKind.Land);
                if (!fast && HumanWatching()) Haptic(30, 150);
                _ui.SetDiceFace(_roll, false);
                yield return new WaitForSeconds(fast ? 0.1f : 0.2f);
                yield break;
            }
            _ui.DiceShow(tint);
            float dur = fast ? 0.5f : 0.85f;
            float t = 0, nextFace = 0, faceStep = 0.04f;
            int face = UnityEngine.Random.Range(1, 7);
            while (t < dur)
            {
                float p = t / dur;
                if (t >= nextFace)
                {
                    int f; do { f = UnityEngine.Random.Range(1, 7); } while (f == face);
                    face = f;
                    nextFace = t + faceStep;
                    faceStep *= 1.18f;   // грани сменяются всё реже — кубик «замедляется»
                }
                float bounce = Mathf.Abs(Mathf.Sin(p * Mathf.PI * 3f)) * (1f - p);
                _ui.DiceFrame(face, (1f - p) * (1f - p) * 540f, 1f + 0.18f * bounce, 70f * bounce);
                _ui.SetDiceFace(face, true);
                t += Time.deltaTime;
                yield return null;
            }
            Sfx.Play(SfxKind.Land);
            if (!fast && HumanWatching()) Haptic(30, 150);   // кубик «стукнул» о стол
            for (float k = 0; k < 0.18f; k += Time.deltaTime)
            {
                _ui.DiceFrame(die, 0, Mathf.Lerp(1.25f, 1f, k / 0.18f), 0);
                yield return null;
            }
            _ui.DiceFrame(die, 0, 1f, 0);
            _ui.SetDiceFace(_roll, false);
            if (engine != 0 || bonus != 0 || line != 0)
            {
                yield return new WaitForSeconds(fast ? 0.1f : 0.2f);
                if (engine != 0) { _ui.DiceChip(engine, Loc.T("dice.engine")); Sfx.Play(SfxKind.Take, 0.5f); yield return new WaitForSeconds(fast ? 0.15f : 0.3f); }
                if (line != 0) { _ui.DiceChip(line, Loc.T("dice.line")); Sfx.Play(SfxKind.Take, 0.5f); yield return new WaitForSeconds(fast ? 0.15f : 0.3f); }
                if (bonus != 0) { _ui.DiceChip(bonus, Loc.T("dice.event")); Sfx.Play(bonus > 0 ? SfxKind.Take : SfxKind.Bad, 0.5f); yield return new WaitForSeconds(fast ? 0.15f : 0.3f); }
                _ui.DiceTotal(_roll);
            }
            yield return new WaitForSeconds(fast ? 0.3f : 0.55f);
            _ui.DiceHide();
        }

        void Vibrate()
        {
#if UNITY_ANDROID || UNITY_IOS
            if (Application.isMobilePlatform && PlayerPrefs.GetInt(PrefVibrate, 1) == 1) Handheld.Vibrate();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject _vibrator;
        bool _hapticsBroken;
#endif

        /// <summary>
        /// Короткий тактильный отклик (бросок кубика, доставка): ms миллисекунд, сила 1–255.
        /// Обычная Handheld.Vibrate слишком длинная для этого; на Android — VibrationEffect (API 26+).
        /// </summary>
        void Haptic(long ms, int amplitude)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_hapticsBroken || !Application.isMobilePlatform || PlayerPrefs.GetInt(PrefVibrate, 1) != 1) return;
            try
            {
                if (_vibrator == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator == null) { _hapticsBroken = true; return; }
                using var effects = new AndroidJavaClass("android.os.VibrationEffect");
                using var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", ms, Mathf.Clamp(amplitude, 1, 255));
                _vibrator.Call("vibrate", effect);
            }
            catch (Exception e)
            {
                _hapticsBroken = true;
                Debug.LogWarning("[Mircurius] Haptics unavailable: " + e.Message);
            }
#endif
        }

        /// <summary>Итоги партии в статистику за всё время (учитываются партии, где играл человек).</summary>
        void RecordStats()
        {
            var humans = _game.Companies.Where(c => !c.IsAI).ToList();
            _ui.Career = null;
            if (humans.Count == 0) return;
            PlayerPrefs.SetInt(StGames, PlayerPrefs.GetInt(StGames, 0) + 1);

            // Карьера капитана: опыт за партию, звёзды задания кампании (лучший результат).
            var mission = Campaign.Of(_game);
            int stars = mission != null ? Campaign.Stars(mission, _game.MissionRound) : 0;
            int xpBefore = PlayerPrefs.GetInt(PrefXp, 0);
            int gained = Captain.GameXp(_game, stars);
            int xpAfter = xpBefore + gained;
            PlayerPrefs.SetInt(PrefXp, xpAfter);
            int bestStars = 0;
            if (mission != null)
            {
                bestStars = Math.Max(MissionStars(_game.Settings.Mission), stars);
                PlayerPrefs.SetInt(MissionPref(_game.Settings.Mission), bestStars);
            }
            _ui.Career = new CareerResult
            {
                XpGained = gained, XpTotal = xpAfter, RankBefore = Captain.Rank(xpBefore), RankAfter = Captain.Rank(xpAfter),
                Stars = mission != null ? stars : -1, BestStars = bestStars,
            };
            if (!_game.Winner().IsAI) PlayerPrefs.SetInt(StWins, PlayerPrefs.GetInt(StWins, 0) + 1);
            long best = long.TryParse(PlayerPrefs.GetString(StBest, "0"), out var b) ? b : 0;
            best = Math.Max(best, humans.Max(c => c.NetWorth));
            PlayerPrefs.SetString(StBest, best.ToString(System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.SetInt(StDeliv, PlayerPrefs.GetInt(StDeliv, 0) + humans.Sum(c => c.Delivered + c.DeliveredLate));

            // «Соло» и «Партия дня»: рекорд — наименьшее число раундов до цели.
            _ui.SoloRecordLine = null;
            if (_game.Settings.Mode == VictoryMode.Solo && _game.SoloRound > 0)
            {
                string key = _game.Settings.Daily ? StDailyPrefix + (_game.Settings.Seed - 17) / 7919 : StSoloBest;
                int bestRounds = PlayerPrefs.GetInt(key, 0);
                bool record = bestRounds == 0 || _game.SoloRound < bestRounds;
                if (record) PlayerPrefs.SetInt(key, _game.SoloRound);
                _ui.SoloRecordLine = record ? Loc.T(_game.Settings.Daily ? "over.dailyRecord" : "over.soloRecord")
                                            : Loc.F("over.soloBest", bestRounds);
            }
            PlayerPrefs.Save();
        }

        static string StatsText()
        {
            int games = PlayerPrefs.GetInt(StGames, 0);
            long best = long.TryParse(PlayerPrefs.GetString(StBest, "0"), out var b) ? b : 0;
            int solo = PlayerPrefs.GetInt(StSoloBest, 0);
            return Loc.F("stats.line1", games, PlayerPrefs.GetInt(StWins, 0)) + "\n" +
                   Loc.F("stats.line2", Money.Fmt(best), PlayerPrefs.GetInt(StDeliv, 0)) +
                   (solo > 0 ? "\n" + Loc.F("stats.line3", solo) : "");
        }

        /// <summary>Разводит фишки, стоящие в одном узле.</summary>
        void SettleSlots()
        {
            foreach (var group in _ships.Keys.Where(s => !s.Sunk).GroupBy(s => s.Node))
            {
                int i = 0;
                foreach (var s in group)
                {
                    var v = _ships[s];
                    v.SetOffsetSlot(i++);
                    if (!v.Moving) v.Snap(_map.NodePos(s.Node));
                }
            }
        }

        // ───────────────────────── ход ИИ ─────────────────────────

        IEnumerator AiTurn(Ship ship)
        {
            float d = _aiStepDelay / AiSpeed;
            yield return new WaitForSeconds(d);
            AiPlanner.PortActions(_game, ship);
            foreach (var s in _game.Active.Ships) if (!_ships.ContainsKey(s)) SpawnShipView(s);
            RefreshAll();
            yield return new WaitForSeconds(d);

            _roll = _game.RollDice();
            if (AiSpeed == 1 && _game.Companies.Any(c => !c.IsAI)) yield return AnimateDice(Palette.Company(ship.Owner), true);
            var moves = _game.Destinations(ship, _roll);
            RefreshAll();
            var move = AiPlanner.ChooseMove(_game, ship, moves);
            if (move != null)
            {
                _map.ShowMoves(new[] { move }, move, Palette.Company(ship.Owner), 0.5f);
                yield return new WaitForSeconds(d * 0.6f);
                _map.ClearMoves();
                yield return DoMove(ship, move, true);
                RefreshPhase(TurnPhase.Ai);
                if (_game.Map.Nodes[ship.Node].Port >= 0)
                {
                    yield return new WaitForSeconds(d * 0.5f);
                    AiPlanner.PortActions(_game, ship);
                    foreach (var s in _game.Active.Ships) if (!_ships.ContainsKey(s)) SpawnShipView(s);
                    RefreshAll();
                }
            }
            yield return new WaitForSeconds(d);
        }

        // ───────────────────────── кадр ─────────────────────────

        void Update()
        {
            var kb = Keyboard.current;
            // Escape на ПК и кнопка «Назад» на Android: закрыть окно или открыть меню.
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (!_ui.HandleBack() && _game != null) OpenMenu();
            }

            var pointer = Pointer.current;
            bool busy = _phase == TurnPhase.Moving || _phase == TurnPhase.Choose || _phase == TurnPhase.Ai
                        || (pointer != null && pointer.press.isPressed);
            // Пошаговая игра: на телефоне в покое хватает 30 кадров/с — бережём батарею.
            Application.targetFrameRate = _ui.Touch && !busy ? 30 : 60;

            if (_game == null) { _ui.UpdateMapOverlay(_camera, null, default); return; }

            if (kb != null && kb.spaceKey.wasPressedThisFrame && !_game.IsOver)
                _cam.FlyTo(_map.NodePos(_game.ActiveShip.Node));
            if (kb != null && kb.rKey.wasPressedThisFrame && _phase == TurnPhase.PreRoll && !_game.Active.IsAI && !_ui.ModalOpen) HumanRoll();

            string tip = null;
            var mouse = pointer as Mouse;
            Vector2 mp = pointer != null ? pointer.position.ReadValue() : Vector2.zero;
            if (mouse != null && !_ui.Touch && !_ui.IsPointerOverUI(mp) && !_ui.ModalOpen)
            {
                var w = _cam.ScreenToWorld(mp);
                if (_phase == TurnPhase.Choose && _hover != null)
                {
                    tip = NodeTip(_hover.End) + "\n" + Loc.F("tip.moveHere", _hover.Path.Count - 1);
                    string risk = GameUI.HazardWarning(_game, _game.ActiveShip, _hover);
                    if (risk != null) tip += "\n" + risk;
                }
                else
                {
                    int n = _map.PickNode(w, 0.2f * Mathf.Max(1f, _camera.orthographicSize / 4f));
                    if (n >= 0) tip = NodeTip(n);
                }
            }
            if (pointer != null && pointer.press.wasReleasedThisFrame && !_cam.DraggedThisPress
                && !_ui.IsPointerOverUI(mp) && !_ui.ModalOpen && !(_phase == TurnPhase.Choose && PickAt(mp) != null))
            {
                int n = _map.PickNode(_cam.ScreenToWorld(mp), TapRadius(0.35f, 5f));
                if (n >= 0 && _game.Map.Nodes[n].Port >= 0 && HumanCanAct()) InspectPort(n);
                else if (n >= 0 && _ui.Touch) _ui.ShowTapTip(NodeTip(n), mp);
            }
            _ui.UpdateMapOverlay(_camera, tip, mp);
        }

        /// <summary>Кнопка «Моё судно»: камера к судну игрока (в ход соперника — к первому судну человека), без смены масштаба.</summary>
        void FocusMyShip()
        {
            if (_game == null || _game.IsOver) return;
            var ship = !_game.Active.IsAI ? _game.ActiveShip
                : _game.Companies.Where(c => !c.IsAI).SelectMany(c => c.Ships).FirstOrDefault(s => !s.Sunk);
            _cam.FlyTo(_map.NodePos((ship ?? _game.ActiveShip).Node));
        }

        void StopPortRouteReveal()
        {
            if (_portRouteReveal != null) StopCoroutine(_portRouteReveal);
            _portRouteReveal = null;
        }

        void InspectPort(int node)
        {
            var ship = _game.ActiveShip;
            int port = _game.Map.Nodes[node].Port;
            var route = _game.Map.ShortestPath(ship.Node, node, _game.EdgeBlocked);
            var origin = _game.Map.Nodes[ship.Node];
            string routeLine = route == null || ship.Node == node ? null : Loc.F("market.line",
                (origin.Port >= 0 ? Game.PortName(origin.Port) : ship.Name) + " → " + Game.PortName(port), route.Path.Count - 1);
            string fee = _game.Settings.Fees ? Loc.F("tip.fee", Money.Fmt(WorldData.Ports[port].Fee))
                + (WorldData.Ports[port].Eu ? Loc.T("tip.ets") : "") : null;
            StopPortRouteReveal();
            if (route != null)
            {
                _cam.FrameRoutes(_map, new[] { route }, _cam.MinSize);
                _portRouteReveal = StartCoroutine(RevealPortRoute(route, Palette.Company(ship.Owner)));
            }
            _ui.ShowPortCard(port, routeLine, fee, _game.PortClosed(port), () =>
            {
                StopPortRouteReveal();
                UpdateRoutes(_ui.Previewed);
            });
        }

        IEnumerator RevealPortRoute(MapGraph.Move route, Color color)
        {
            var visible = new MapGraph.Move { End = route.End, Path = new List<int> { route.Path[0] } };
            float elapsed = 0f;
            _map.ShowCargoRoutes(null, visible, color);
            while (visible.Path.Count < route.Path.Count)
            {
                elapsed += Time.unscaledDeltaTime;
                int count = 1 + Mathf.FloorToInt(Mathf.Clamp01(elapsed / 0.55f) * (route.Path.Count - 1));
                if (visible.Path.Count < count)
                {
                    while (visible.Path.Count < count) visible.Path.Add(route.Path[visible.Path.Count]);
                    _map.ShowCargoRoutes(null, visible, color);
                }
                yield return null;
            }
            _portRouteReveal = null;
        }

        string NodeTip(int id)
        {
            var n = _game.Map.Nodes[id];
            string kind = n.Kind switch
            {
                NodeKind.Port => Loc.T("tip.port"),
                NodeKind.Event => Loc.T("tip.event"),
                NodeKind.Strait => Loc.T("tip.strait"),
                _ => Loc.T("tip.sea")
            };
            string s = $"{n.Name}\n{kind}";
            if (n.Port >= 0)
            {
                var pd = WorldData.Ports[n.Port];
                s += "\n" + Loc.F("tip.fee", Money.Fmt(pd.Fee)) + (pd.Eu ? Loc.T("tip.ets") : "");
                if (_game.PortClosed(n.Port)) s += "\n" + Loc.T("tip.closed");
                int owner = _game.Settings.Terminals ? _game.TerminalOwner[n.Port] : -1;
                if (owner >= 0) s += "\n" + Loc.F("tip.terminal", _game.Companies[owner].Name, Money.Fmt(Game.TerminalFee(n.Port)));
            }
            var hz = _game.HazardAt(id);
            if (hz != null) s += "\n" + Loc.F("tip.hazard", Loc.T("hz." + hz.Value), Game.HazardChance(hz.Value));
            foreach (var sh in _ships.Keys.Where(sh => sh.Node == id && !sh.Sunk))
                s += "\n" + Loc.F("tip.shipLine", sh.Name, _game.Companies[sh.Owner].Name);
            return s;
        }
    }
}
