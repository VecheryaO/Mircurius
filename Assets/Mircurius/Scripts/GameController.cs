using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using Mircurius.UI;
using Mircurius.View;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mircurius
{
    /// <summary>Дирижёр партии: очередь ходов, ввод игрока, ИИ, анимации, связь модели с картой и UI.</summary>
    public sealed class GameController : MonoBehaviour
    {
        [SerializeField] float _aiStepDelay = 0.45f;
        [SerializeField] float _secondsPerNode = 0.16f;

        Game _game;
        MapView _map;
        GameUI _ui;
        MapCamera _cam;
        Camera _camera;
        Material _shipMat;
        readonly Dictionary<Ship, ShipView> _ships = new Dictionary<Ship, ShipView>();

        TurnPhase _phase;
        int _roll;
        List<MapGraph.Move> _moves;
        MapGraph.Move _hover;
        readonly List<string> _report = new List<string>();
        Coroutine _loop;
        bool _endRequested;

        void Awake()
        {
            Application.targetFrameRate = 60;
            _camera = Camera.main;
            _cam = _camera.GetComponent<MapCamera>() ?? _camera.gameObject.AddComponent<MapCamera>();

            var mapGo = new GameObject("Map");
            _map = mapGo.AddComponent<MapView>();

            var uiGo = new GameObject("UI");
            _ui = uiGo.AddComponent<GameUI>();
            _ui.Init();
            _cam.PointerOverUI = () => Mouse.current != null && (_ui.IsPointerOverUI(Mouse.current.position.ReadValue()) || _ui.ModalOpen);

            _ui.OnRoll += HumanRoll;
            _ui.OnEndTurn += () => _endRequested = true;
            _ui.OnTake += c => { if (_game.TakeContract(_game.ActiveShip, c)) RefreshAll(); };
            _ui.OnReroll += () => { _game.BrokerReroll(_game.ActiveShip); RefreshAll(); };
            _ui.OnBuyShip += cls =>
            {
                var s = _game.BuyShip(_game.Active, cls);
                if (s != null) { SpawnShipView(s); RefreshAll(); _ui.Toast($"Новое судно «{s.Name}» в строю"); }
            };
        }

        void Start()
        {
            // Фон-превью карты за экраном настройки.
            var preview = new Game(new GameSettings { Players = { new PlayerSetup { Name = "-", IsAI = true } } });
            _map.Build(preview);
            _camera.orthographicSize = 8.5f;
            _camera.transform.position = new Vector3(4f, 1.5f, -10f);
            _ui.ShowSetup(StartGame);
        }

        void StartGame(GameSettings settings)
        {
            if (_loop != null) StopCoroutine(_loop);
            foreach (var v in _ships.Values) if (v) Destroy(v.gameObject);
            _ships.Clear();
            _ui.Unbind();

            _game = new Game(settings);
            _map.Build(_game);
            _shipMat = new Material(Shader.Find("Mircurius/Unlit Vertex Color"));
            _shipMat.SetFloat("_Intensity", 1.8f);
            foreach (var c in _game.Companies) foreach (var s in c.Ships) SpawnShipView(s);

            _ui.BindGame(_game);
            Debug.Log($"[Mircurius] Новая партия: {settings.Players.Count} компаний, узлов {_game.Map.Nodes.Count}, рёбер {_game.Map.Edges.Count}");
            _loop = StartCoroutine(GameLoop());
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
            _ui.RenderTurn(_phase, _roll, _report, true);
            _map.RefreshPortState();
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
                _moves = null; _hover = null;
                _map.ClearMoves();

                // Новости раунда — показываем людям окном.
                if (_game.Round != lastRound)
                {
                    lastRound = _game.Round;
                    var news = _game.Log.Skip(newsSeen).Where(e => e.Company == -1).Select(e => e.Text).ToList();
                    if (news.Count > 0 && _game.Companies.Any(c => !c.IsAI))
                    {
                        bool closed = false;
                        _ui.ShowMessage($"Новости · {_game.DateLabel}", string.Join("\n\n", news), false, "Понятно", () => closed = true);
                        while (!closed) yield return null;
                    }
                }
                newsSeen = _game.Log.Count;

                _cam.FlyTo(_map.NodePos(ship.Node));
                bool canAct = _game.BeginShipTurn(_report_ForBegin());
                RefreshPhase(comp.IsAI ? TurnPhase.Ai : TurnPhase.PreRoll);

                if (!canAct)
                {
                    RefreshPhase(comp.IsAI ? TurnPhase.Ai : TurnPhase.Skipped);
                    if (comp.IsAI) yield return new WaitForSeconds(_aiStepDelay * 2);
                    else yield return WaitEnd();
                }
                else if (comp.IsAI) yield return AiTurn(ship);
                else yield return HumanTurn(comp, ship);

                bool newRound = _game.EndShipTurn();
                if (newRound) _map.RefreshPortState();
            }

            _phase = TurnPhase.Over;
            foreach (var v in _ships.Values) v.SetSelected(false);
            _map.ClearMoves();
            RefreshAll();
            _ui.ShowGameOver(() => _ui.ShowSetup(StartGame));
        }

        StepReport _beginReport;
        StepReport _report_ForBegin()
        {
            _beginReport = new StepReport();
            return _beginReport;
        }

        void RefreshPhase(TurnPhase p)
        {
            _phase = p;
            if (_beginReport != null) { _report.AddRange(_beginReport.Lines); _beginReport = null; }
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
                _ui.Toast($"Ход компании «{comp.Name}»");

            _rollRequested = false;
            while (!_rollRequested) yield return null;

            _roll = _game.RollDice();
            _moves = _game.Destinations(ship, _roll);
            Debug.Log($"[Mircurius] {comp.Name}: бросок {_roll}, вариантов хода {_moves.Count}");
            if (_moves.Count == 0)
            {
                _report.Add("Ходить некуда (льды или закрытый канал) — судно стоит на месте.");
                RefreshPhase(TurnPhase.PostMove);
                yield return WaitEnd();
                yield break;
            }
            RefreshPhase(TurnPhase.Choose);

            MapGraph.Move chosen = null;
            _keyChoice = -1;
            _forcedChoice = -1;
            Vector2 lastMouse = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            while (chosen == null)
            {
                var mouse = Mouse.current;
                var kb = Keyboard.current;
                // Клавиатура: Tab — перебор вариантов, Enter — плыть.
                if (kb != null && kb.tabKey.wasPressedThisFrame)
                {
                    _keyChoice = (_keyChoice + 1) % _moves.Count;
                    _cam.FlyTo(_map.NodePos(_moves[_keyChoice].End));
                }
                Vector2 mp = mouse != null ? mouse.position.ReadValue() : lastMouse;
                if ((mp - lastMouse).sqrMagnitude > 4f) _keyChoice = -1;
                lastMouse = mp;
                _hover = _keyChoice >= 0 ? _moves[_keyChoice] : HoverMove();

                _map.ShowMoves(_moves, _hover, Palette.Company(comp.Index), Mathf.Sin(Time.time * 5f) * 0.5f + 0.5f);
                if (mouse != null && mouse.leftButton.wasReleasedThisFrame && !_cam.DraggedThisPress && _hover != null && !_ui.ModalOpen
                    && !_ui.IsPointerOverUI(mp))
                    chosen = _hover;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                    chosen = _hover ?? (_moves.Count == 1 ? _moves[0] : null);
                if (_forcedChoice >= 0 && _forcedChoice < _moves.Count) chosen = _moves[_forcedChoice];
                yield return null;
            }
            _map.ClearMoves();
            yield return DoMove(ship, chosen);
            RefreshPhase(TurnPhase.PostMove);
            yield return WaitEnd();
        }

        bool _rollRequested;
        int _keyChoice = -1, _forcedChoice = -1;
        void HumanRoll() { if (_phase == TurnPhase.PreRoll) _rollRequested = true; }

        /// <summary>Выбрать вариант хода по номеру (для автотестов и отладки).</summary>
        public int MoveOptions => _phase == TurnPhase.Choose && _moves != null ? _moves.Count : 0;
        public void ChooseMove(int index) => _forcedChoice = index;
        public TurnPhase Phase => _phase;
        public Game CurrentGame => _game;

        MapGraph.Move HoverMove()
        {
            var mouse = Mouse.current;
            if (mouse == null || _moves == null) return null;
            var w = _cam.ScreenToWorld(mouse.position.ReadValue());
            return _map.PickMove(w, _moves, 0.45f * Mathf.Max(1f, _camera.orthographicSize / 4f));
        }

        IEnumerator DoMove(Ship ship, MapGraph.Move move)
        {
            RefreshPhase(TurnPhase.Moving);
            var view = _ships[ship];
            view.SetOffsetSlot(0);
            yield return view.MoveAlong(_map, _game, move.Path, _secondsPerNode);
            var rep = _game.ApplyMove(ship, move);
            _report.AddRange(rep.Lines);
            SettleSlots();
            if (rep.EventTitle != null)
            {
                bool closed = !HumanWatching();
                if (!closed)
                    _ui.ShowMessage(rep.EventTitle, $"{rep.EventText}\n\n<color=#8FA6B2>{rep.Lines.LastOrDefault()}</color>",
                        rep.EventIsBad, "Принято", () => closed = true);
                while (!closed) yield return null;
            }
            RefreshAll();
        }

        bool HumanWatching() => !_game.Active.IsAI;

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
            yield return new WaitForSeconds(_aiStepDelay);
            AiPlanner.PortActions(_game, ship);
            foreach (var s in _game.Active.Ships) if (!_ships.ContainsKey(s)) SpawnShipView(s);
            RefreshAll();
            yield return new WaitForSeconds(_aiStepDelay);

            _roll = _game.RollDice();
            var moves = _game.Destinations(ship, _roll);
            RefreshAll();
            var move = AiPlanner.ChooseMove(_game, ship, moves);
            if (move != null)
            {
                _map.ShowMoves(new[] { move }, move, Palette.Company(ship.Owner), 0.5f);
                yield return new WaitForSeconds(_aiStepDelay * 0.6f);
                _map.ClearMoves();
                yield return DoMove(ship, move);
                RefreshPhase(TurnPhase.Ai);
                if (_game.Map.Nodes[ship.Node].Port >= 0)
                {
                    yield return new WaitForSeconds(_aiStepDelay * 0.5f);
                    AiPlanner.PortActions(_game, ship);
                    foreach (var s in _game.Active.Ships) if (!_ships.ContainsKey(s)) SpawnShipView(s);
                    RefreshAll();
                }
            }
            yield return new WaitForSeconds(_aiStepDelay);
        }

        // ───────────────────────── кадр ─────────────────────────

        void Update()
        {
            if (_game == null || _phase == TurnPhase.Over && _game == null) { _ui.UpdateMapOverlay(_camera, null, default); return; }

            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && !_game.IsOver)
                _cam.FlyTo(_map.NodePos(_game.ActiveShip.Node));
            if (kb != null && kb.rKey.wasPressedThisFrame && _phase == TurnPhase.PreRoll && !_game.Active.IsAI) HumanRoll();

            string tip = null;
            var mouse = Mouse.current;
            Vector2 mp = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            if (mouse != null && !_ui.IsPointerOverUI(mp) && !_ui.ModalOpen)
            {
                var w = _cam.ScreenToWorld(mp);
                if (_phase == TurnPhase.Choose && _hover != null)
                    tip = $"{NodeTip(_hover.End)}\nХод сюда: {_hover.Path.Count - 1} узл.";
                else
                {
                    int n = _map.PickNode(w, 0.2f * Mathf.Max(1f, _camera.orthographicSize / 4f));
                    if (n >= 0) tip = NodeTip(n);
                }
            }
            _ui.UpdateMapOverlay(_camera, tip, mp);
        }

        string NodeTip(int id)
        {
            var n = _game.Map.Nodes[id];
            string kind = n.Kind switch
            {
                NodeKind.Port => "Порт",
                NodeKind.Event => "Узел события — остановка здесь вытягивает карту события",
                NodeKind.Strait => "Пролив / узкость",
                _ => "Море"
            };
            string s = $"{n.Name}\n{kind}";
            if (n.Port >= 0)
            {
                var pd = WorldData.Ports[n.Port];
                s += $"\nСбор {Money.Fmt(pd.Fee)}" + (pd.Eu ? " + ETS" : "");
                if (_game.PortClosed(n.Port)) s += "\nПОРТ ЗАКРЫТ";
            }
            var here = _ships.Keys.Where(sh => sh.Node == id && !sh.Sunk).ToList();
            foreach (var sh in here) s += $"\n• «{sh.Name}» ({_game.Companies[sh.Owner].Name})";
            return s;
        }
    }
}
