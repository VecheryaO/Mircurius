using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using Mircurius.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    public enum TurnPhase { PreRoll, Choose, Moving, PostMove, Skipped, Ai, Over }

    /// <summary>Весь интерфейс игры на UI Toolkit, собранный из кода. Все тексты — через Loc.</summary>
    public sealed class GameUI : MonoBehaviour
    {
        public event Action OnRoll, OnEndTurn, OnReroll, OnConfirmMove;
        public event Action<Contract> OnTake;
        public event Action<ShipClass> OnBuyShip;
        public event Action<string> OnLanguageChanged;

        /// <summary>Сенсорный экран: другие подсказки и крупный интерфейс.</summary>
        public bool Touch { get; private set; }

        UIDocument _doc;
        PanelSettings _panel;
        VisualElement _root, _overlay, _hud, _modals, _companies, _turnBody, _chips, _logPanel;
        Label _date, _toast, _tooltip;
        ScrollView _log;
        readonly Dictionary<int, Label> _portLabels = new Dictionary<int, Label>();
        Game _game;
        float _toastUntil;

        public void Init(bool touch)
        {
            Touch = touch;
            _doc = gameObject.AddComponent<UIDocument>();
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/MircuriusTheme");
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            // На телефоне делаем интерфейс заметно крупнее: опорная высота 600 вместо 1080.
            _panel.referenceResolution = touch ? new Vector2Int(1280, 600) : new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = touch ? 1f : 0.5f;
            _panel.sortingOrder = 10;
            _doc.panelSettings = _panel;

            _root = _doc.rootVisualElement;
            var uss = Resources.Load<StyleSheet>("UI/Mircurius");
            if (uss != null) _root.styleSheets.Add(uss); else Debug.LogError("[Mircurius] UI/Mircurius.uss not found");
            _root.AddToClassList("root");
            if (touch) _root.AddToClassList("mobile");
            _root.pickingMode = PickingMode.Ignore;
            UiFonts.Apply(_root);

            _overlay = Layer("overlay");
            _hud = Layer("hud");
            _modals = Layer("modals");

            _tooltip = new Label { name = "tooltip" };
            _tooltip.AddToClassList("tooltip");
            _tooltip.pickingMode = PickingMode.Ignore;
            _tooltip.style.display = DisplayStyle.None;
            _overlay.Add(_tooltip);

            _toast = new Label();
            _toast.AddToClassList("toast");
            _toast.AddToClassList("hidden");
            _toast.pickingMode = PickingMode.Ignore;
            _root.Add(_toast);
            ApplyDirection();
        }

        /// <summary>Направление письма: арабский — справа налево.</summary>
        void ApplyDirection()
        {
            _root.EnableInClassList("rtl", Loc.Rtl);
            UiFonts.SetDirection(_root, Loc.Rtl);
        }

        VisualElement Layer(string name)
        {
            var v = new VisualElement { name = name };
            v.style.position = Position.Absolute;
            v.style.left = 0; v.style.right = 0; v.style.top = 0; v.style.bottom = 0;
            v.pickingMode = PickingMode.Ignore;
            _root.Add(v);
            return v;
        }

        // ───────────────────────── общие утилиты ─────────────────────────

        static string T(string key) => Loc.T(key);
        /// <summary>Стрелка «куда» с учётом направления письма.</summary>
        static string Arrow => Loc.Rtl ? "← " : "→ ";
        static string F(string key, params object[] a) => Loc.F(key, a);

        static Label L(string text, params string[] cls)
        {
            var l = new Label(text);
            foreach (var c in cls) l.AddToClassList(c);
            return l;
        }

        static Button B(string text, Action click, params string[] cls)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("btn");
            foreach (var c in cls) b.AddToClassList(c);
            return b;
        }

        static VisualElement Panel(params string[] cls)
        {
            var v = new VisualElement();
            v.AddToClassList("panel");
            foreach (var c in cls) v.AddToClassList(c);
            return v;
        }

        static VisualElement Row(params string[] cls)
        {
            var v = new VisualElement();
            v.AddToClassList("row");
            foreach (var c in cls) v.AddToClassList(c);
            return v;
        }

        static VisualElement Spacer()
        {
            var v = new VisualElement();
            v.AddToClassList("spacer");
            return v;
        }

        public bool IsPointerOverUI(Vector2 screenPos)
        {
            if (_root?.panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            var picked = _root.panel.Pick(p);
            return picked != null;
        }

        public bool ModalOpen => _modals.childCount > 0;

        public void Toast(string text, float seconds = 2.2f)
        {
            _toast.text = text;
            _toast.RemoveFromClassList("hidden");
            _toastUntil = Time.unscaledTime + seconds;
        }

        Rect _lastSafe;

        void Update()
        {
            if (_toast != null && Time.unscaledTime > _toastUntil) _toast.AddToClassList("hidden");
            ApplySafeArea();
        }

        /// <summary>На телефонах с вырезом/скруглениями держим интерфейс внутри безопасной зоны.</summary>
        void ApplySafeArea()
        {
            if (_root?.panel == null) return;
            var safe = Screen.safeArea;
            if (safe == _lastSafe) return;
            _lastSafe = safe;
            var tl = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(safe.xMin, Screen.height - safe.yMax));
            var br = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(safe.xMax, Screen.height - safe.yMin));
            var full = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(Screen.width, Screen.height));
            foreach (var layer in new[] { _hud, _modals })
            {
                layer.style.left = Mathf.Max(0, tl.x);
                layer.style.top = Mathf.Max(0, tl.y);
                layer.style.right = Mathf.Max(0, full.x - br.x);
                layer.style.bottom = Mathf.Max(0, full.y - br.y);
            }
        }

        // ───────────────────────── экран настройки ─────────────────────────

        public void ShowSetup(Action<GameSettings> onStart)
        {
            _hud.Clear();
            _modals.Clear();
            foreach (var l in _portLabels.Values) l.RemoveFromHierarchy();
            _portLabels.Clear();
            ApplyDirection();

            var back = new VisualElement();
            back.AddToClassList("modal-back");
            var box = Panel("setup");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("setup-scroll");
            box.Add(scroll);
            back.Add(box);
            _modals.Add(back);

            // Язык — первым делом, сверху справа.
            var langRow = Row("lang-row");
            langRow.Add(Spacer());
            var langNames = Loc.Languages.Select(l => l.NativeName).ToList();
            int langIndex = Array.FindIndex(Loc.Languages, l => l.Code == Loc.Current);
            var lang = new DropdownField(langNames, Mathf.Max(0, langIndex));
            lang.AddToClassList("lang-picker");
            lang.RegisterValueChangedCallback(e =>
            {
                int i = langNames.IndexOf(e.newValue);
                if (i >= 0) OnLanguageChanged?.Invoke(Loc.Languages[i].Code);
            });
            langRow.Add(L("🌐", "lang-icon"));
            langRow.Add(lang);
            scroll.Add(langRow);

            scroll.Add(L("MIRCURIUS", "setup-title"));
            scroll.Add(L(T("setup.subtitle"), "setup-sub"));

            var playersBox = new VisualElement();
            scroll.Add(L(T("setup.companies"), "h2"));
            scroll.Add(playersBox);

            var classes = ((ShipClass[])Enum.GetValues(typeof(ShipClass))).Select(CargoInfo.ClassName).ToList();
            var rows = new List<(TextField name, DropdownField who, DropdownField cls)>();
            bool spec = false;

            void AddRow(bool ai)
            {
                if (rows.Count >= 6) return;
                int i = rows.Count;
                var row = new VisualElement();
                row.AddToClassList("player-row");
                var sw = new VisualElement();
                sw.AddToClassList("swatch");
                sw.style.backgroundColor = Palette.Company(i);
                var name = new TextField { value = T("co." + i), maxLength = 24 };
                var who = new DropdownField(new List<string> { T("setup.human"), T("setup.ai") }, ai ? 1 : 0);
                var cls = new DropdownField(classes, i % classes.Count == 0 ? 1 : i % classes.Count);
                cls.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
                row.Add(sw); row.Add(name); row.Add(who); row.Add(cls);
                playersBox.Add(row);
                rows.Add((name, who, cls));
            }
            AddRow(false); AddRow(true); AddRow(true);

            var rowBtns = Row();
            rowBtns.Add(B(T("setup.add"), () => AddRow(true), "btn-small"));
            var rm = B(T("setup.remove"), () =>
            {
                if (rows.Count <= 2) return;
                playersBox.RemoveAt(playersBox.childCount - 1);
                rows.RemoveAt(rows.Count - 1);
            }, "btn-small", "gap-left");
            rowBtns.Add(rm);
            scroll.Add(rowBtns);

            scroll.Add(L(T("setup.match"), "h2"));
            var mode = new DropdownField(T("setup.victory"), new List<string> { T("setup.modeCapital"), T("setup.modeRecord") }, 0);
            scroll.Add(mode);
            var rounds = new SliderInt(T("setup.rounds"), 10, 52) { value = 26, showInputField = true };
            scroll.Add(rounds);

            scroll.Add(L(T("setup.modules"), "h2"));
            var opts = new VisualElement();
            opts.AddToClassList("opts");
            var tEvents = new Toggle(T("opt.events")) { value = true };
            var tDead = new Toggle(T("opt.deadlines")) { value = true };
            var tBroker = new Toggle(T("opt.broker")) { value = true };
            var tFees = new Toggle(T("opt.fees")) { value = true };
            var tSpec = new Toggle(T("opt.spec")) { value = false };
            tSpec.RegisterValueChangedCallback(e =>
            {
                spec = e.newValue;
                foreach (var r in rows) r.cls.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
            });
            opts.Add(tEvents); opts.Add(tDead); opts.Add(tBroker); opts.Add(tFees); opts.Add(tSpec);
            scroll.Add(opts);

            var start = B(T("setup.start"), () =>
            {
                var s = new GameSettings
                {
                    Mode = mode.index == 1 ? VictoryMode.Record : VictoryMode.Capital,
                    Rounds = rounds.value,
                    Events = tEvents.value, Deadlines = tDead.value, Broker = tBroker.value, Fees = tFees.value,
                    Specialization = tSpec.value,
                    Seed = Environment.TickCount
                };
                foreach (var r in rows)
                    s.Players.Add(new PlayerSetup
                    {
                        Name = string.IsNullOrWhiteSpace(r.name.value) ? T("setup.defaultName") : r.name.value.Trim(),
                        IsAI = r.who.index == 1,
                        StartClass = (ShipClass)Mathf.Max(0, r.cls.index)
                    });
                _modals.Clear();
                onStart(s);
            }, "btn-primary", "gap-top");
            scroll.Add(start);
            scroll.Add(L(T(Touch ? "setup.hint.touch" : "setup.hint.desktop"), "hint"));
        }

        // ───────────────────────── игровой HUD ─────────────────────────

        public void BindGame(Game g)
        {
            _game = g;
            _hud.Clear();
            _modals.Clear();
            foreach (var l in _portLabels.Values) l.RemoveFromHierarchy();
            _portLabels.Clear();
            ApplyDirection();

            var top = new VisualElement();
            top.AddToClassList("topbar");
            var left = new VisualElement();
            left.AddToClassList("topbar-left");
            left.Add(L("MIRCURIUS", "brand"));
            _date = L("", "label");
            left.Add(_date);
            top.Add(left);
            _chips = Row("chips");
            top.Add(_chips);
            var logBtn = B(T("hud.log"), () => _logPanel.ToggleInClassList("open"), "btn-small", "log-toggle");
            top.Add(logBtn);
            _hud.Add(top);

            _companies = Panel("companies");
            _hud.Add(_companies);

            _logPanel = Panel("log");
            _logPanel.Add(L(T("hud.log"), "h2"));
            _log = new ScrollView(ScrollViewMode.Vertical);
            _logPanel.Add(_log);
            _hud.Add(_logPanel);

            var turn = Panel("turn");
            _turnBody = new ScrollView(ScrollViewMode.Vertical);
            turn.Add(_turnBody);
            _hud.Add(turn);

            foreach (var e in g.Log) AppendLog(e);
            g.Logged += AppendLog;

            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var lab = L(Game.PortName(p), "port-label");
                lab.pickingMode = PickingMode.Ignore;
                _overlay.Add(lab);
                _portLabels[p] = lab;
            }
        }

        public void Unbind()
        {
            if (_game != null) _game.Logged -= AppendLog;
            _game = null;
        }

        void AppendLog(LogEntry e)
        {
            if (_log == null) return;
            string color = e.Kind switch
            {
                LogKind.Good => Palette.Html(Palette.Company(e.Company)),
                LogKind.Bad => Palette.Html(Palette.Danger),
                LogKind.News => Palette.Html(Palette.Accent),
                LogKind.Money => "#C9D6DD",
                _ => "#9FB3BE"
            };
            var l = new Label($"<color=#5F7785>{F("hud.roundShort", e.Round)}</color>  <color={color}>{e.Text}</color>");
            l.enableRichText = true;
            l.AddToClassList("log-line");
            _log.Add(l);
            while (_log.childCount > 120) _log.RemoveAt(0);
            _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(30);
        }

        public void RefreshTop()
        {
            var g = _game;
            _date.text = F("hud.round", g.Round, g.Settings.Rounds, g.DateLabel);
            _chips.Clear();
            _chips.Add(L(T(g.NsrOpen ? "chip.nsrOpen" : "chip.nsrClosed"), "chip", g.NsrOpen ? "chip-good" : "chip"));
            foreach (var e in g.Effects)
            {
                bool good = e.Type == GlobalEffect.FuelDrop || e.Type == GlobalEffect.CargoBoom;
                _chips.Add(L(F("chip.until", e.Title, e.UntilRound), "chip", good ? "chip-good" : "chip-bad"));
            }
            _chips.Add(L(T(g.Settings.Mode == VictoryMode.Capital ? "chip.goalCapital" : "chip.goalRecord"), "chip"));
        }

        public void RefreshCompanies()
        {
            var g = _game;
            _companies.Clear();
            _companies.Add(L(T("setup.companies"), "h2"));
            foreach (var c in g.Companies)
            {
                var row = new VisualElement();
                row.AddToClassList("company-row");
                if (c.Index == g.CurrentCompany && !g.IsOver) row.AddToClassList("active");
                var sw = new VisualElement();
                sw.AddToClassList("swatch");
                sw.style.backgroundColor = Palette.Company(c.Index);
                row.Add(sw);
                var info = new VisualElement();
                info.AddToClassList("company-info");
                info.Add(L(c.Name + (c.IsAI ? T("hud.aiTag") : ""), "company-name"));
                info.Add(L(Money.Fmt(c.Money), "company-money", c.Money < 0 ? "danger" : "accent"));
                string stats = F("hud.stats", c.Delivered);
                if (c.DeliveredLate > 0) stats += F("hud.statsLate", c.DeliveredLate);
                stats += F("hud.ships", c.Ships.Count(s => !s.Sunk));
                info.Add(L(stats, "company-stats"));
                row.Add(info);
                _companies.Add(row);
            }
        }

        // ───────────────────────── панель хода ─────────────────────────

        public void RenderTurn(TurnPhase phase, int roll, IList<LocText> report, MapGraph.Move selected)
        {
            var g = _game;
            var comp = g.Active;
            var ship = g.ActiveShip;
            var node = g.Map.Nodes[ship.Node];
            _turnBody.Clear();

            var head = new VisualElement();
            head.AddToClassList("ship-head");
            var sw = new VisualElement();
            sw.AddToClassList("swatch");
            sw.style.backgroundColor = Palette.Company(comp.Index);
            head.Add(sw);
            var headText = new VisualElement();
            headText.Add(L(comp.Name, "title"));
            string shipLine = F("turn.shipLine", ship.Name, CargoInfo.ClassName(ship.Class));
            if (comp.Ships.Count > 1) shipLine += F("turn.shipIndex", g.CurrentShip + 1, comp.Ships.Count);
            headText.Add(L(shipLine, "muted"));
            head.Add(headText);
            _turnBody.Add(head);

            _turnBody.Add(L(F(node.Port >= 0 ? "turn.inPort" : "turn.atSea", node.Name), "label"));

            // Трюмы
            _turnBody.Add(L(T("turn.holds"), "h2"));
            for (int i = 0; i < ship.Holds.Length; i++)
            {
                var h = ship.Holds[i];
                var box = new VisualElement();
                box.AddToClassList("hold");
                if (h == null) { box.AddToClassList("hold-empty"); box.Add(L(T("turn.free"), "muted")); }
                else
                {
                    var r1 = Row();
                    r1.Add(L(CargoInfo.Short(h.Cargo), "cargo-tag"));
                    r1.Add(L(Arrow + Game.PortName(h.To), "label"));
                    r1.Add(Spacer());
                    r1.Add(L(Money.Fmt(h.Pay), "contract-pay"));
                    box.Add(r1);
                    int dist = g.PortDistance(h.To, ship.Node);
                    string dl = g.Settings.Deadlines
                        ? (h.IsLate ? $"<color=#E5484D>{F("turn.late", h.TurnsElapsed - h.DeadlineTurns)}</color>" : F("turn.left", h.TurnsLeft))
                        : T("turn.noDeadline");
                    var info = L(F("turn.distance", dist == int.MaxValue ? "—" : dist.ToString(Loc.Culture), dl), "muted");
                    info.enableRichText = true;
                    box.Add(info);
                }
                _turnBody.Add(box);
            }

            // Бросок
            if (phase != TurnPhase.Ai)
            {
                var diceRow = Row("dice-row");
                var dice = L(roll > 0 ? roll.ToString(Loc.Culture) : "?", "dice");
                diceRow.Add(dice);
                var col = new VisualElement();
                col.AddToClassList("dice-col");
                if (phase == TurnPhase.PreRoll)
                {
                    col.Add(B(T("turn.roll"), () => OnRoll?.Invoke(), "btn-primary"));
                    col.Add(L(T("turn.rollHint"), "hint"));
                }
                else if (phase == TurnPhase.Choose)
                {
                    if (selected != null)
                    {
                        var target = g.Map.Nodes[selected.End];
                        col.Add(B(F("turn.sail", target.Name, selected.Path.Count - 1), () => OnConfirmMove?.Invoke(), "btn-primary"));
                        col.Add(L(T(Touch ? "turn.chooseHint.touch" : "turn.chooseHint.desktop"), "hint"));
                    }
                    else
                    {
                        col.Add(L(T("turn.choose"), "label"));
                        col.Add(L(T(Touch ? "turn.chooseHint.touch" : "turn.chooseHint.desktop"), "hint"));
                    }
                }
                else if (phase == TurnPhase.Moving) col.Add(L(T("turn.moving"), "label"));
                else if (phase == TurnPhase.PostMove || phase == TurnPhase.Skipped)
                    col.Add(B(T(phase == TurnPhase.Skipped ? "turn.next" : "turn.end"), () => OnEndTurn?.Invoke(), "btn-primary"));
                diceRow.Add(col);
                _turnBody.Add(diceRow);
            }
            else
            {
                _turnBody.Add(L(roll > 0 ? F("turn.aiRoll", roll) : T("turn.aiPlan"), "h2"));
            }

            if (report != null && report.Count > 0)
            {
                _turnBody.Add(L(T("turn.report"), "h2"));
                foreach (var line in report)
                {
                    string s = line.ToString();
                    bool minus = s.Contains("−");
                    _turnBody.Add(L(s, "report-line", minus ? "muted" : "good"));
                }
            }

            // Биржа порта — до броска и после прихода
            if (node.Port >= 0 && (phase == TurnPhase.PreRoll || phase == TurnPhase.PostMove))
                RenderMarket(ship, node.Port);
        }

        void RenderMarket(Ship ship, int port)
        {
            var g = _game;
            var comp = g.Companies[ship.Owner];
            _turnBody.Add(L(F("market.title", Game.PortName(port)), "h2"));
            if (g.PortClosed(port)) { _turnBody.Add(L(T("market.closed"), "danger")); return; }

            foreach (var c in g.Market[port])
            {
                var card = new VisualElement();
                card.AddToClassList("contract");
                var body = new VisualElement();
                body.AddToClassList("contract-body");
                var r1 = Row();
                r1.Add(L(CargoInfo.Short(c.Cargo), "cargo-tag"));
                r1.Add(L(Arrow + Game.PortName(c.To), "label"));
                body.Add(r1);
                string line = F("market.line", Money.Fmt(c.Pay), c.Distance);
                if (g.Settings.Deadlines) line += F("market.deadline", c.DeadlineTurns);
                body.Add(L(line, "muted"));
                card.Add(body);
                int cost = g.TakeCost(ship, c, out string reason);
                var take = B(cost < 0 ? "—" : cost == 0 ? T("market.take") : F("market.broker", Money.Fmt(cost)), () => OnTake?.Invoke(c), "btn-small", "take-btn");
                take.SetEnabled(cost >= 0);
                if (reason != null) take.tooltip = reason;
                card.Add(take);
                _turnBody.Add(card);
            }
            if (g.Settings.Broker)
                _turnBody.Add(L(T("market.hint"), "hint"));

            if (g.CanReroll(ship))
            {
                var rr = B(F("market.reroll", Money.Fmt(Rules.BrokerFee)), () => OnReroll?.Invoke(), "btn-small");
                _turnBody.Add(rr);
            }

            if (g.CanBuyShip(comp, out string why))
            {
                if (g.Settings.Specialization)
                {
                    _turnBody.Add(L(F("market.buy", Money.Fmt(Rules.ShipPrice)), "h2"));
                    var buyRow = new VisualElement(); buyRow.AddToClassList("opts");
                    foreach (ShipClass sc in Enum.GetValues(typeof(ShipClass)))
                    {
                        var b = B(CargoInfo.ClassName(sc), () => OnBuyShip?.Invoke(sc), "btn-small", "half");
                        buyRow.Add(b);
                    }
                    _turnBody.Add(buyRow);
                }
                else _turnBody.Add(B(F("market.buySecond", Money.Fmt(Rules.ShipPrice)), () => OnBuyShip?.Invoke(ShipClass.Universal), "btn-small"));
            }
            else if (comp.Ships.Count < Rules.MaxShips)
                _turnBody.Add(L(F("market.secondShip", why), "hint"));
        }

        // ───────────────────────── модальные окна ─────────────────────────

        public void ShowMessage(string title, string text, bool bad, string button, Action onClose)
        {
            var back = new VisualElement();
            back.AddToClassList("modal-back");
            var box = Panel("modal");
            box.Add(L(title, "event-title", bad ? "danger" : "accent"));
            var body = L(text, "event-text");
            body.enableRichText = true;
            box.Add(body);
            box.Add(B(button, () => { back.RemoveFromHierarchy(); onClose?.Invoke(); }, "btn-primary"));
            back.Add(box);
            _modals.Add(back);
        }

        public void ShowGameOver(Action onRestart)
        {
            var g = _game;
            var back = new VisualElement();
            back.AddToClassList("modal-back");
            var box = Panel("modal", "modal-wide");
            box.Add(L(T("over.title"), "event-title", "accent"));
            var w = g.Winner();
            box.Add(L(F("over.winner", w.Name), "title"));
            box.Add(L(T(g.Settings.Mode == VictoryMode.Capital ? "over.capital" : "over.record"), "muted"));
            int place = 1;
            foreach (var c in g.Standings())
            {
                var row = new VisualElement();
                row.AddToClassList("standing");
                row.Add(L((place++).ToString(Loc.Culture), "standing-place"));
                var sw = new VisualElement(); sw.AddToClassList("swatch"); sw.style.backgroundColor = Palette.Company(c.Index);
                row.Add(sw);
                var name = L(c.Name, "label", "grow");
                row.Add(name);
                row.Add(L(F("over.row", Money.Fmt(c.NetWorth), c.Delivered), "accent"));
                box.Add(row);
            }
            box.Add(B(T("over.again"), () => { back.RemoveFromHierarchy(); onRestart?.Invoke(); }, "btn-primary", "gap-top"));
            box.Add(B(T("over.map"), () => back.RemoveFromHierarchy()));
            back.Add(box);
            _modals.Add(back);
        }

        // ───────────────────────── подписи на карте ─────────────────────────

        public void UpdateMapOverlay(Camera cam, string tooltip, Vector2 tooltipScreen)
        {
            if (_game == null || _root.panel == null) { if (_tooltip != null) _tooltip.style.display = DisplayStyle.None; return; }
            float size = cam.orthographicSize;
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                if (!_portLabels.TryGetValue(p, out var lab)) continue;
                var n = _game.Map.Nodes[_game.Map.PortNode[p]];
                Vector3 world = MapView.ToWorld(n.Lon, n.Lat) + new Vector2(0, -0.22f);
                var pos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, world, cam);
                bool show = size < 6.5f || WorldData.Ports[p].Size >= 3;
                lab.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                lab.style.left = pos.x;
                lab.style.top = pos.y;
                lab.style.color = _game.PortClosed(p) ? Palette.Danger : new Color(1f, 0.89f, 0.7f);
            }

            if (string.IsNullOrEmpty(tooltip)) _tooltip.style.display = DisplayStyle.None;
            else
            {
                var p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(tooltipScreen.x, Screen.height - tooltipScreen.y));
                _tooltip.text = tooltip;
                _tooltip.style.display = DisplayStyle.Flex;
                _tooltip.style.left = p.x + 16;
                _tooltip.style.top = p.y + 12;
            }
        }
    }
}
