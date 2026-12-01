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

    /// <summary>Весь интерфейс игры на UI Toolkit, собранный из кода.</summary>
    public sealed class GameUI : MonoBehaviour
    {
        public event Action OnRoll, OnEndTurn, OnReroll;
        public event Action<Contract> OnTake;
        public event Action<ShipClass> OnBuyShip;

        UIDocument _doc;
        VisualElement _root, _overlay, _hud, _modals, _companies, _turnBody, _chips;
        Label _date, _toast, _tooltip;
        ScrollView _log;
        readonly Dictionary<int, Label> _portLabels = new Dictionary<int, Label>();
        Game _game;
        float _toastUntil;

        public void Init()
        {
            _doc = gameObject.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/MircuriusTheme");
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.match = 0.5f;
            ps.sortingOrder = 10;
            _doc.panelSettings = ps;

            _root = _doc.rootVisualElement;
            var uss = Resources.Load<StyleSheet>("UI/Mircurius");
            if (uss != null) _root.styleSheets.Add(uss); else Debug.LogError("[Mircurius] Нет стиля UI/Mircurius.uss");
            _root.AddToClassList("root");
            _root.pickingMode = PickingMode.Ignore;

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

        void Update()
        {
            if (_toast != null && Time.unscaledTime > _toastUntil) _toast.AddToClassList("hidden");
        }

        // ───────────────────────── экран настройки ─────────────────────────

        public void ShowSetup(Action<GameSettings> onStart)
        {
            _hud.Clear();
            _modals.Clear();
            foreach (var l in _portLabels.Values) l.RemoveFromHierarchy();
            _portLabels.Clear();

            var back = new VisualElement();
            back.AddToClassList("modal-back");
            var box = Panel("setup");
            back.Add(box);
            _modals.Add(back);

            box.Add(L("MIRCURIUS", "setup-title"));
            box.Add(L("2026 · морские грузоперевозки · пошаговая стратегия", "setup-sub"));

            var playersBox = new VisualElement();
            box.Add(L("Компании", "h2"));
            box.Add(playersBox);

            var names = new[] { "Северная линия", "Атлантик Карго", "Восток-Экспресс", "Меридиан Шиппинг", "Пассат Лайн", "Балтийский Ллойд" };
            var classes = new List<string> { "Универсал", "Контейнеровоз", "Танкер", "Балкер", "Ро-ро" };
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
                var name = new TextField { value = names[i] };
                var who = new DropdownField(new List<string> { "Человек", "ИИ" }, ai ? 1 : 0);
                var cls = new DropdownField(classes, i % classes.Count == 0 ? 1 : i % classes.Count);
                cls.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
                row.Add(sw); row.Add(name); row.Add(who); row.Add(cls);
                playersBox.Add(row);
                rows.Add((name, who, cls));
            }
            AddRow(false); AddRow(true); AddRow(true);

            var rowBtns = new VisualElement();
            rowBtns.AddToClassList("row");
            rowBtns.Add(B("+ Компания", () => AddRow(true), "btn-small"));
            var rm = B("− Убрать", () =>
            {
                if (rows.Count <= 2) return;
                playersBox.RemoveAt(playersBox.childCount - 1);
                rows.RemoveAt(rows.Count - 1);
            }, "btn-small");
            rm.style.marginLeft = 8;
            rowBtns.Add(rm);
            box.Add(rowBtns);

            box.Add(L("Партия", "h2"));
            var mode = new DropdownField("Победа", new List<string> { "Капитал — у кого больше денег", "Рекорд — больше доставок в срок" }, 0);
            box.Add(mode);
            var rounds = new SliderInt("Раундов (по 2 недели)", 10, 52) { value = 26, showInputField = true };
            box.Add(rounds);

            box.Add(L("Модули правил", "h2"));
            var opts = new VisualElement();
            opts.AddToClassList("opts");
            var tEvents = new Toggle("События и новости") { value = true };
            var tDead = new Toggle("Сроки доставки") { value = true };
            var tBroker = new Toggle("Брокер (любой заказ — за плату)") { value = true };
            var tFees = new Toggle("Сборы и углеродный налог ЕС") { value = true };
            var tSpec = new Toggle("Специализация судов") { value = false };
            tSpec.RegisterValueChangedCallback(e =>
            {
                spec = e.newValue;
                foreach (var r in rows) r.cls.style.display = spec ? DisplayStyle.Flex : DisplayStyle.None;
            });
            opts.Add(tEvents); opts.Add(tDead); opts.Add(tBroker); opts.Add(tFees); opts.Add(tSpec);
            box.Add(opts);

            var start = B("Начать партию", () =>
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
                        Name = string.IsNullOrWhiteSpace(r.name.value) ? "Компания" : r.name.value.Trim(),
                        IsAI = r.who.index == 1,
                        StartClass = (ShipClass)Mathf.Max(0, r.cls.index)
                    });
                _modals.Clear();
                onStart(s);
            }, "btn-primary");
            start.style.marginTop = 14;
            box.Add(start);
            box.Add(L("Мышь: перетаскивание и колесо — карта · WASD — прокрутка · клик по подсвеченному узлу — ход", "hint"));
        }

        // ───────────────────────── игровой HUD ─────────────────────────

        public void BindGame(Game g)
        {
            _game = g;
            _hud.Clear();
            _modals.Clear();

            var top = new VisualElement();
            top.AddToClassList("topbar");
            var left = new VisualElement();
            left.AddToClassList("topbar-left");
            left.Add(L("MIRCURIUS", "brand"));
            _date = L("", "label");
            left.Add(_date);
            top.Add(left);
            _chips = new VisualElement();
            _chips.AddToClassList("row");
            top.Add(_chips);
            _hud.Add(top);

            _companies = Panel("companies");
            _hud.Add(_companies);

            var logPanel = Panel("log");
            logPanel.Add(L("Судовой журнал", "h2"));
            _log = new ScrollView(ScrollViewMode.Vertical);
            logPanel.Add(_log);
            _hud.Add(logPanel);

            var turn = Panel("turn");
            _turnBody = new ScrollView(ScrollViewMode.Vertical);
            turn.Add(_turnBody);
            _hud.Add(turn);

            foreach (var e in g.Log) AppendLog(e);
            g.Logged += AppendLog;

            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var lab = L(WorldData.Ports[p].Name, "port-label");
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
            var l = new Label($"<color=#5F7785>Р{e.Round}</color>  <color={color}>{e.Text}</color>");
            l.enableRichText = true;
            l.AddToClassList("log-line");
            _log.Add(l);
            while (_log.childCount > 120) _log.RemoveAt(0);
            _log.schedule.Execute(() => _log.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(30);
        }

        public void RefreshTop()
        {
            var g = _game;
            _date.text = $"Раунд {g.Round}/{g.Settings.Rounds}  ·  {g.DateLabel}";
            _chips.Clear();
            var nsr = L(g.NsrOpen ? "СМП открыт" : "СМП закрыт (лёд)", "chip", g.NsrOpen ? "chip-good" : "chip");
            _chips.Add(nsr);
            foreach (var e in g.Effects)
            {
                bool good = e.Type == GlobalEffect.FuelDrop || e.Type == GlobalEffect.CargoBoom;
                _chips.Add(L($"{e.Title} · до Р{e.UntilRound}", "chip", good ? "chip-good" : "chip-bad"));
            }
            _chips.Add(L(g.Settings.Mode == VictoryMode.Capital ? "Цель: капитал" : "Цель: рекорд доставок", "chip"));
        }

        public void RefreshCompanies()
        {
            var g = _game;
            _companies.Clear();
            _companies.Add(L("Компании", "h2"));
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
                info.Add(L(c.Name + (c.IsAI ? "  · ИИ" : ""), "company-name"));
                var money = L($"{Money.Fmt(c.Money)}", c.Money < 0 ? "danger" : "accent");
                money.style.fontSize = 14;
                info.Add(money);
                info.Add(L($"Доставок: {c.Delivered}" + (c.DeliveredLate > 0 ? $" (+{c.DeliveredLate} с опозд.)" : "") +
                           $"  ·  Судов: {c.Ships.Count(s => !s.Sunk)}", "company-stats"));
                row.Add(info);
                _companies.Add(row);
            }
        }

        // ───────────────────────── панель хода ─────────────────────────

        public void RenderTurn(TurnPhase phase, int roll, IList<string> report, bool canRoll)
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
            headText.Add(L($"«{ship.Name}» · {CargoInfo.ClassName(ship.Class)}" +
                           (comp.Ships.Count > 1 ? $" · судно {g.CurrentShip + 1}/{comp.Ships.Count}" : ""), "muted"));
            head.Add(headText);
            _turnBody.Add(head);

            string where = node.Port >= 0 ? $"В порту: {node.Name}" : $"В море: {node.Name}";
            _turnBody.Add(L(where, "label"));

            // Трюмы
            _turnBody.Add(L("Трюмы", "h2"));
            for (int i = 0; i < ship.Holds.Length; i++)
            {
                var h = ship.Holds[i];
                var box = new VisualElement();
                box.AddToClassList("hold");
                if (h == null) { box.AddToClassList("hold-empty"); box.Add(L("Свободен", "muted")); }
                else
                {
                    var r1 = new VisualElement(); r1.AddToClassList("row");
                    r1.Add(L(CargoInfo.Short(h.Cargo), "cargo-tag"));
                    r1.Add(L($"→ {Game.PortName(h.To)}", "label"));
                    r1.Add(new VisualElement { name = "sp" });
                    r1.Q("sp").AddToClassList("spacer");
                    r1.Add(L(Money.Fmt(h.Pay), "contract-pay"));
                    box.Add(r1);
                    int dist = g.PortDistance(h.To, ship.Node);
                    string dl = g.Settings.Deadlines
                        ? (h.IsLate ? $"<color=#E5484D>опоздание {h.TurnsElapsed - h.DeadlineTurns} х.</color>" : $"осталось ходов: {h.TurnsLeft}")
                        : "без срока";
                    var info = L($"до порта {(dist == int.MaxValue ? "—" : dist.ToString())} узл. · {dl}", "muted");
                    info.enableRichText = true;
                    box.Add(info);
                }
                _turnBody.Add(box);
            }

            // Бросок
            if (phase != TurnPhase.Ai)
            {
                var diceRow = new VisualElement();
                diceRow.AddToClassList("row");
                diceRow.style.marginTop = 10;
                var dice = L(roll > 0 ? roll.ToString() : "?", "dice");
                diceRow.Add(dice);
                var col = new VisualElement();
                col.style.flexGrow = 1;
                if (phase == TurnPhase.PreRoll)
                {
                    var rb = B("Бросить кубик", () => OnRoll?.Invoke(), "btn-primary");
                    rb.SetEnabled(canRoll);
                    col.Add(rb);
                    col.Add(L("Судно идёт ровно на выпавшее число узлов; заход в порт — остановка.", "hint"));
                }
                else if (phase == TurnPhase.Choose)
                {
                    col.Add(L("Выберите подсвеченный узел на карте", "label"));
                    col.Add(L("Наведите — увидите путь. Tab — перебор вариантов, Enter — плыть, пробел — к судну.", "hint"));
                }
                else if (phase == TurnPhase.Moving) col.Add(L("Судно в пути…", "label"));
                else if (phase == TurnPhase.PostMove || phase == TurnPhase.Skipped)
                    col.Add(B(phase == TurnPhase.Skipped ? "Далее" : "Завершить ход", () => OnEndTurn?.Invoke(), "btn-primary"));
                diceRow.Add(col);
                _turnBody.Add(diceRow);
            }
            else
            {
                _turnBody.Add(L(roll > 0 ? $"ИИ бросил кубик: {roll}" : "ИИ планирует рейс…", "h2"));
            }

            if (report != null && report.Count > 0)
            {
                _turnBody.Add(L("Отчёт", "h2"));
                foreach (var line in report)
                {
                    bool minus = line.Contains("−");
                    _turnBody.Add(L(line, "report-line", minus ? "muted" : "good"));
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
            _turnBody.Add(L($"Биржа фрахта · {Game.PortName(port)}", "h2"));
            if (g.PortClosed(port)) { _turnBody.Add(L("Порт закрыт — погрузка невозможна", "danger")); return; }

            foreach (var c in g.Market[port])
            {
                var card = new VisualElement();
                card.AddToClassList("contract");
                var body = new VisualElement();
                body.AddToClassList("contract-body");
                var r1 = new VisualElement(); r1.AddToClassList("row");
                r1.Add(L(CargoInfo.Short(c.Cargo), "cargo-tag"));
                r1.Add(L($"→ {Game.PortName(c.To)}", "label"));
                body.Add(r1);
                body.Add(L($"{Money.Fmt(c.Pay)} · {c.Distance} узл." + (g.Settings.Deadlines ? $" · срок {c.DeadlineTurns} х." : ""), "muted"));
                card.Add(body);
                int cost = g.TakeCost(ship, c, out string reason);
                var take = B(cost < 0 ? "—" : cost == 0 ? "Взять" : $"Брокер\n{Money.Fmt(cost)}", () => OnTake?.Invoke(c), "btn-small");
                take.SetEnabled(cost >= 0);
                if (reason != null) take.tooltip = reason;
                card.Add(take);
                _turnBody.Add(card);
            }
            if (g.Settings.Broker)
                _turnBody.Add(L("Первый заказ в очереди — бесплатно, остальные — через брокера.", "hint"));

            var row = new VisualElement();
            row.AddToClassList("row");
            if (g.CanReroll(ship))
            {
                var rr = B($"Новые заказы ({Money.Fmt(Rules.BrokerFee)})", () => OnReroll?.Invoke(), "btn-small");
                rr.style.flexGrow = 1;
                row.Add(rr);
            }
            _turnBody.Add(row);

            if (g.CanBuyShip(comp, out string why))
            {
                if (g.Settings.Specialization)
                {
                    _turnBody.Add(L($"Купить судно ({Money.Fmt(Rules.ShipPrice)})", "h2"));
                    var buyRow = new VisualElement(); buyRow.AddToClassList("opts");
                    foreach (ShipClass sc in Enum.GetValues(typeof(ShipClass)))
                    {
                        var b = B(CargoInfo.ClassName(sc), () => OnBuyShip?.Invoke(sc), "btn-small");
                        b.style.width = new Length(48, LengthUnit.Percent);
                        b.style.marginRight = 4;
                        buyRow.Add(b);
                    }
                    _turnBody.Add(buyRow);
                }
                else _turnBody.Add(B($"Купить второе судно ({Money.Fmt(Rules.ShipPrice)})", () => OnBuyShip?.Invoke(ShipClass.Universal), "btn-small"));
            }
            else if (comp.Ships.Count < Rules.MaxShips)
                _turnBody.Add(L($"Второе судно: {why}", "hint"));
        }

        // ───────────────────────── модальные окна ─────────────────────────

        public void ShowMessage(string title, string text, bool bad, string button, Action onClose)
        {
            var back = new VisualElement();
            back.AddToClassList("modal-back");
            var box = Panel("modal");
            var t = L(title, "event-title", bad ? "danger" : "accent");
            box.Add(t);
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
            var box = Panel("modal");
            box.style.width = 620;
            box.Add(L("Партия окончена", "event-title", "accent"));
            var w = g.Winner();
            box.Add(L($"Победитель — {w.Name}!", "title"));
            box.Add(L(g.Settings.Mode == VictoryMode.Capital ? "Режим «Капитал»: стоимость компании (деньги + флот)" : "Режим «Рекорд»: доставок в срок", "muted"));
            int place = 1;
            foreach (var c in g.Standings())
            {
                var row = new VisualElement();
                row.AddToClassList("standing");
                row.Add(L(place++.ToString(), "standing-place"));
                var sw = new VisualElement(); sw.AddToClassList("swatch"); sw.style.backgroundColor = Palette.Company(c.Index);
                row.Add(sw);
                var name = L(c.Name, "label"); name.style.flexGrow = 1;
                row.Add(name);
                row.Add(L($"{Money.Fmt(c.NetWorth)}  ·  доставок {c.Delivered}", "accent"));
                box.Add(row);
            }
            var again = B("Новая партия", () => { back.RemoveFromHierarchy(); onRestart?.Invoke(); }, "btn-primary");
            again.style.marginTop = 14;
            box.Add(again);
            var stay = B("Посмотреть карту", () => back.RemoveFromHierarchy());
            box.Add(stay);
            back.Add(box);
            _modals.Add(back);
        }

        // ───────────────────────── подписи на карте ─────────────────────────

        public void UpdateMapOverlay(Camera cam, string tooltip, Vector2 tooltipScreen)
        {
            if (_game == null || _root.panel == null) return;
            float size = cam.orthographicSize;
            for (int p = 0; p < WorldData.Ports.Length; p++)
            {
                var lab = _portLabels[p];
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
