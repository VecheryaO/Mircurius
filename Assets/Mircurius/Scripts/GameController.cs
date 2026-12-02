using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mircurius.Core;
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
        [SerializeField] float _secondsPerNode = 0.16f;

        const string PrefAiSpeed = "mircurius.aiSpeed", PrefAutoEnd = "mircurius.autoEnd",
            PrefTutorial = "mircurius.tutorialSeen", PrefCoachDone = "mircurius.coachDone",
            PrefVibrate = "mircurius.vibrate";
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
        Coroutine _loop;
        bool _endRequested, _confirmRequested, _rollRequested;
        int _keyChoice = -1, _forcedChoice = -1;

        int AiSpeed => Mathf.Clamp(PlayerPrefs.GetInt(PrefAiSpeed, 1), 1, 4);
        bool AutoEnd => PlayerPrefs.GetInt(PrefAutoEnd, 1) == 1;
        static string SavePath => Path.Combine(Application.persistentDataPath, "mircurius_save.txt");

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
            _cam.FocusAnchor = _ui.FreeAreaAnchor;

            _ui.OnRoll += HumanRoll;
            _ui.OnEndTurn += () => _endRequested = true;
            _ui.OnConfirmMove += () => _confirmRequested = true;
            _ui.OnTake += c =>
            {
                if (_game == null || _game.Active.IsAI || (_phase != TurnPhase.PreRoll && _phase != TurnPhase.PostMove)) return;
                if (_game.TakeContract(_game.ActiveShip, c)) { Sfx.Play(SfxKind.Take); _ui.ClearPreview(); RefreshAll(); }
            };
            _ui.OnReroll += () => { _game.BrokerReroll(_game.ActiveShip); _ui.ClearPreview(); RefreshAll(); };
            _ui.OnFleet += OpenFleet;
            _ui.OnPreviewContract += c => UpdateRoutes(c);
            _ui.OnMenu += OpenMenu;
            _ui.OnShowResults += () => _ui.ShowGameOver(Rematch, ShowSetupScreen);
            _ui.OnRematch += Rematch;
            _ui.OnNewGame += ShowSetupScreen;
            _ui.OnLanguageChanged += ChangeLanguage;
        }

        void Start()
        {
            // Фон-превью карты за экраном настройки.
            var preview = new Game(new GameSettings { Players = { new PlayerSetup { Name = "-", IsAI = true } } });
            _map.Build(preview);
            _camera.orthographicSize = IsTouchDevice ? 6.5f : 7.5f;
            _camera.transform.position = new Vector3(4f, 1.5f, -10f);
            ShowSetupScreen();
            if (PlayerPrefs.GetInt(PrefTutorial, 0) == 0) ShowRules();
        }

        // ───────────────────────── экраны и меню ─────────────────────────

        void ShowSetupScreen()
        {
            StopGame();
            Music.PlayMenu();
            _ui.ShowSetup(StartGame, File.Exists(SavePath) ? ContinueGame : (Action)null, ShowRules, OpenMenu, StartDaily, DailyInfo());
        }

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
                    if (_game.BuyUpgrade(_game.ActiveShip, u)) { Sfx.Play(SfxKind.Take); RefreshAll(); _ui.Toast(Loc.F("toast.upgrade", Loc.T("upg." + u))); }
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
                    if (s != null) { SpawnShipView(s); SettleSlots(); RefreshAll(); Sfx.Play(SfxKind.Horn, 0.6f); _ui.Toast(Loc.F("toast.newShip", s.Name)); }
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
            if (_loop != null) StopCoroutine(_loop);
            _loop = null;
            foreach (var v in _ships.Values) if (v) Destroy(v.gameObject);
            _ships.Clear();
            _ui.Unbind();
            _game = null;
            if (_map != null) _map.ClearMoves();
        }

        void StartGame(GameSettings settings)
        {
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
            var copy = new GameSettings
            {
                Mode = s.Mode, Rounds = s.Rounds, Events = s.Events, Specialization = s.Specialization,
                Deadlines = s.Deadlines, Broker = s.Broker, Fees = s.Fees,
                // «Партия дня» переигрывается той же самой раскладкой — можно улучшить свой результат.
                Seed = s.Daily ? s.Seed : Environment.TickCount, Daily = s.Daily,
                PassPorts = s.PassPorts, AiLevel = s.AiLevel, Scenario = s.Scenario, Finance = s.Finance,
                Players = s.Players.Select(p => new PlayerSetup { Name = p.Name, IsAI = p.IsAI, StartClass = p.StartClass, AiLevel = p.AiLevel }).ToList()
            };
            StopGame();
            StartGame(copy);
        }

        void Begin(Game g)
        {
            StopGame();
            _game = g;
            _map.Build(_game);
            _shipMat = new Material(Shader.Find("Mircurius/Unlit Vertex Color"));
            _shipMat.SetFloat("_Intensity", 1.8f);
            foreach (var c in _game.Companies) foreach (var s in c.Ships) SpawnShipView(s);
            SettleSlots();

            _ui.BindGame(_game);
            _ui.SoloRecordLine = null;
            Music.PlaySea();
            _ui.Coach = PlayerPrefs.GetInt(PrefCoachDone, 0) == 0 && _game.Companies.Any(c => !c.IsAI);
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
        void UpdateRoutes(Contract focus)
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
            }
            _map.ShowCargoRoutes(holds, focusPath, Palette.Company(ship.Owner));
        }

        // ───────────────────────── главный цикл ─────────────────────────

        IEnumerator GameLoop()
        {
            int lastRound = _game.Round;
            int newsSeen = _game.Log.Count;
            while (!_game.IsOver)
            {
                var comp = _game.Active;
                var ship = _game.ActiveShip;
                foreach (var kv in _ships) kv.Value.SetSelected(kv.Key == ship);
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
                    lastRound = _game.Round;
                    var newsEntries = _game.Log.Skip(newsSeen).Where(e => e.Company == -1).ToList();
                    var news = newsEntries.Select(e => e.Text.ToString()).ToList();
                    if (news.Count > 0 && _game.Companies.Any(c => !c.IsAI))
                    {
                        bool closed = false;
                        Sfx.Play(SfxKind.News);
                        var art = newsEntries.Select(e => Art.ForKey(e.Text.Key)).FirstOrDefault(t => t != null);
                        _ui.ShowMessage(Loc.F("news.window", _game.DateLabel), string.Join("\n\n", news), false, Loc.T("btn.ok"), () => closed = true, art);
                        while (!closed) yield return null;
                    }
                }
                newsSeen = _game.Log.Count;

                _cam.FlyTo(_map.NodePos(ship.Node));
                var begin = new StepReport();
                bool canAct = _game.BeginShipTurn(begin);
                _report.AddRange(begin.Lines);
                RefreshPhase(comp.IsAI ? TurnPhase.Ai : TurnPhase.PreRoll);
                ShowDeliveries(ship, begin);   // порт назначения открылся, пока судно ждало в нём

                if (!canAct)
                {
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

            _rollRequested = false;
            while (!_rollRequested) yield return null;

            _ui.ClearPreview();
            Sfx.Play(SfxKind.Dice);
            yield return AnimateDice();
            _roll = _game.RollDice();
            _moves = _game.Destinations(ship, _roll);
            if (_moves.Count == 0)
            {
                _report.Add(new LocText("rep.noMoves"));
                RefreshPhase(TurnPhase.PostMove);
                yield return WaitEnd();
                yield break;
            }
            RefreshPhase(TurnPhase.Choose);
            // Показываем все варианты хода: камера отдаляется, чтобы кольца не прятались под фишкой.
            FrameMoves(ship);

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
                    _cam.FlyTo(_map.NodePos(_selected.End));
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
            yield return DoMove(ship, chosen, false);

            bool inPort = _game.Map.Nodes[ship.Node].Port >= 0;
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
                yield break;
            }
            RefreshPhase(TurnPhase.PostMove);
            yield return WaitEnd();
        }

        /// <summary>Подогнать камеру, чтобы были видны судно и все варианты хода.</summary>
        void FrameMoves(Ship ship)
        {
            var from = _map.NodePos(ship.Node);
            var pts = _moves.Select(m => MapView.NearX(_map.NodePos(m.End), from.x)).ToList();
            pts.Add(from);
            float minX = pts.Min(p => p.x), maxX = pts.Max(p => p.x), minY = pts.Min(p => p.y), maxY = pts.Max(p => p.y);
            var center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            // Свободная от панелей часть экрана — примерно половина ширины.
            float needH = Mathf.Max((maxY - minY) * 0.5f + 0.8f, ((maxX - minX) * 0.5f + 0.8f) / (_camera.aspect * 0.5f));
            float size = Mathf.Clamp(Mathf.Max(needH, _ui.Touch ? 2.6f : 2.2f), _cam.MinSize, 6f);
            _cam.FlyTo(center, size);
        }

        void Select(MapGraph.Move m)
        {
            if (_selected == m) return;
            _selected = m;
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
            float radius = (_ui.Touch ? 0.8f : 0.45f) * Mathf.Max(1f, _camera.orthographicSize / 4f);
            return _map.PickMove(w, _moves, radius);
        }

        IEnumerator DoMove(Ship ship, MapGraph.Move move, bool ai)
        {
            RefreshPhase(TurnPhase.Moving);
            var view = _ships[ship];
            view.SetOffsetSlot(0);
            yield return view.MoveAlong(_map, _game, move.Path, _secondsPerNode / (ai ? AiSpeed : 1));
            var rep = _game.ApplyMove(ship, move);
            _report.AddRange(rep.Lines);
            SettleSlots();
            RefreshAll();
            bool human = HumanWatching();
            if (!ShowDeliveries(ship, rep) && _game.Map.Nodes[ship.Node].Port >= 0 && human) Sfx.Play(SfxKind.Horn, 0.5f);
            if (rep.EventIsBad && human) Vibrate();

            if (rep.Choice != null)
            {
                int pick = -1;
                if (human)
                {
                    Sfx.Play(rep.EventIsBad ? SfxKind.Bad : SfxKind.News);
                    var id = rep.Choice.Id;
                    _ui.ShowChoice(rep.EventTitle.ToString(), rep.EventText.ToString(), rep.EventIsBad,
                        Loc.T($"ev.{id}.opt0"), Loc.T($"ev.{id}.opt1"), i => pick = i, Art.Event(id));
                    while (pick < 0) yield return null;
                }
                else pick = _game.AiChoice(ship, rep.Choice);
                var res = _game.ResolveChoice(ship, rep.Choice, pick);
                _report.AddRange(res.Lines);
                RefreshAll();
                if (human)
                {
                    bool closed = false;
                    _ui.ShowMessage(res.EventTitle.ToString(), $"{res.EventText}\n\n<color=#8FA6B2>{res.Lines.LastOrDefault()}</color>",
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
                    _ui.ShowMessage(rep.EventTitle.ToString(), $"{rep.EventText}\n\n<color=#8FA6B2>{rep.Lines.LastOrDefault()}</color>",
                        rep.EventIsBad, Loc.T("btn.accept"), () => closed = true, Art.ForKey(rep.EventTitle.Key));
                }
                while (!closed) yield return null;
            }
            RefreshAll();
        }

        /// <summary>
        /// Доставка (в том числе с опозданием — тогда строка склеена из частей): «+N $» над портом и звон монет.
        /// Возвращает true, если что-то доставлено.
        /// </summary>
        bool ShowDeliveries(Ship ship, StepReport rep)
        {
            var delivered = rep.Lines.Select(l => l.Key == "rep.delivered" ? l : l.Parts?.FirstOrDefault(p => p?.Key == "rep.delivered"))
                .Where(l => l != null).ToList();
            foreach (var l in delivered)
                if (l.Args != null && l.Args.Length > 2 && l.Args[2] is Cash pay)
                    _ui.FloatText(_map.NodePos(ship.Node), _camera, "+" + pay, Palette.Accent);
            if (delivered.Count > 0) Sfx.Play(SfxKind.Coins);
            return delivered.Count > 0;
        }

        bool HumanWatching() => !_game.Active.IsAI;

        /// <summary>Кубик «катится» полсекунды: грани мелькают и замедляются.</summary>
        IEnumerator AnimateDice()
        {
            float[] waits = { 0.05f, 0.05f, 0.06f, 0.07f, 0.08f, 0.1f, 0.12f };
            int last = 0;
            foreach (var w in waits)
            {
                int face; do { face = UnityEngine.Random.Range(1, 7); } while (face == last);
                last = face;
                _ui.SetDiceFace(face, true);
                yield return new WaitForSeconds(w);
            }
        }

        void Vibrate()
        {
#if UNITY_ANDROID || UNITY_IOS
            if (Application.isMobilePlatform && PlayerPrefs.GetInt(PrefVibrate, 1) == 1) Handheld.Vibrate();
#endif
        }

        /// <summary>Итоги партии в статистику за всё время (учитываются партии, где играл человек).</summary>
        void RecordStats()
        {
            var humans = _game.Companies.Where(c => !c.IsAI).ToList();
            if (humans.Count == 0) return;
            PlayerPrefs.SetInt(StGames, PlayerPrefs.GetInt(StGames, 0) + 1);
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

            if (AiSpeed == 1 && _game.Companies.Any(c => !c.IsAI)) yield return AnimateDice();
            _roll = _game.RollDice();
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
                    tip = NodeTip(_hover.End) + "\n" + Loc.F("tip.moveHere", _hover.Path.Count - 1);
                else
                {
                    int n = _map.PickNode(w, 0.2f * Mathf.Max(1f, _camera.orthographicSize / 4f));
                    if (n >= 0) tip = NodeTip(n);
                }
            }
            // Касание: у пальца нет «наведения», поэтому подсказка по узлу показывается по тапу.
            else if (pointer != null && mouse == null && pointer.press.wasReleasedThisFrame && !_cam.DraggedThisPress
                     && !_ui.IsPointerOverUI(mp) && !_ui.ModalOpen && !(_phase == TurnPhase.Choose && PickAt(mp) != null))
            {
                int n = _map.PickNode(_cam.ScreenToWorld(mp), 0.35f * Mathf.Max(1f, _camera.orthographicSize / 4f));
                if (n >= 0) _ui.ShowTapTip(NodeTip(n), mp);
            }
            _ui.UpdateMapOverlay(_camera, tip, mp);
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
            }
            foreach (var sh in _ships.Keys.Where(sh => sh.Node == id && !sh.Sunk))
                s += "\n" + Loc.F("tip.shipLine", sh.Name, _game.Companies[sh.Owner].Name);
            return s;
        }
    }
}
