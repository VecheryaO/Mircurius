using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using Mircurius.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    /// <summary>Кампания на экране настройки: звёзды заданий, опыт капитана, запуск задания и обучения.</summary>
    public sealed class CampaignInfo
    {
        public Func<int, int> StarsOf = _ => 0;
        public int Xp;
        public Action<int, string> OnPlay;
        public Action<string> OnGuide;
    }

    /// <summary>Итоги партии для карьеры: опыт, ранг, звёзды задания (−1 — партия не из кампании).</summary>
    public sealed class CareerResult
    {
        public int XpGained, XpTotal, RankBefore, RankAfter;
        public int Stars = -1, BestStars;
    }

    /// <summary>
    /// v1.3 «Живое море» в интерфейсе: лента ходов соперников, итоги раунда, карты на руке, терминалы,
    /// выгодные фрахты, опасности на карте, кампания, ранг капитана и обучение «Первый рейс».
    /// </summary>
    public sealed partial class GameUI
    {
        public event Action<Tactic> OnPlayCard;
        public event Action OnBuyTerminal;
        public event Action<Contract> OnWatch;

        /// <summary>Данные кампании для экрана настройки (задаёт контроллер).</summary>
        public CampaignInfo CampaignData { get; set; }
        /// <summary>Итоги партии для карьеры (задаёт контроллер перед окном итогов).</summary>
        public CareerResult Career { get; set; }

        static readonly Color Good = new Color(0.41f, 0.83f, 0.57f);

        static VisualElement IconBox(Texture2D tex, Color tint, params string[] cls)
        {
            var v = new VisualElement();
            v.AddToClassList("icon");
            foreach (var c in cls) v.AddToClassList(c);
            v.style.backgroundImage = new StyleBackground(tex);
            v.style.unityBackgroundImageTintColor = tint;
            v.pickingMode = PickingMode.Ignore;
            return v;
        }

        static VisualElement StarsRow(int got, int total = 3, string cls = "star")
        {
            var r = Row("stars");
            r.pickingMode = PickingMode.Ignore;
            for (int i = 0; i < total; i++)
                r.Add(IconBox(Icons.Star, i < got ? Palette.Accent : new Color(1f, 1f, 1f, 0.16f), cls));
            return r;
        }

        static void Border(VisualElement e, Color c)
        {
            e.style.borderTopColor = c; e.style.borderBottomColor = c;
            e.style.borderLeftColor = c; e.style.borderRightColor = c;
        }

        /// <summary>Компания игрока-человека: ходящая, а если ходит ИИ — первая из людей.</summary>
        public Company HumanCompany => _game == null ? null : !_game.Active.IsAI ? _game.Active : _game.Companies.FirstOrDefault(c => !c.IsAI);

        void ClearLiving()
        {
            foreach (var e in _hazardIcons) e.RemoveFromHierarchy();
            _hazardIcons.Clear();
            _hazardSig = null;
            _guideArrow?.RemoveFromHierarchy();
            _guideArrow = null;
            _summary?.RemoveFromHierarchy();
            _summary = null;
            _feed = null;
        }

        // ───────────────────────── лента событий ─────────────────────────

        VisualElement _feed;
        bool _replaying;

        void BuildFeed()
        {
            _feed = new VisualElement();
            _feed.AddToClassList("feed");
            _feed.pickingMode = PickingMode.Ignore;
            _hud.Add(_feed);
        }

        /// <summary>
        /// Короткая строка внизу карты: что сделал соперник («Нептун взял нефть: Дубай → Сингапур»),
        /// новый выгодный фрахт, шторм, пираты. Гаснет через несколько секунд.
        /// </summary>
        void Feed(LogEntry e)
        {
            var g = _game;
            if (_feed == null || _replaying || g == null || e.Text == null) return;
            if (!g.Companies.Any(c => !c.IsAI)) return;
            string key = e.Text.Key ?? "";
            bool show;
            if (e.Company < 0) show = e.Kind == LogKind.Info;
            else
            {
                var c = g.Companies[e.Company];
                if (key == "log.terminalIncome") show = false;
                else if (c.IsAI) show = true;
                else show = key == "log.sniped" || key == "log.terminalFee";
                if (!c.IsAI && key == "log.sniped") { Toast(e.Text.ToString(), 3.5f); Sfx.Play(SfxKind.Bad, 0.6f); }
            }
            if (!show) return;

            var col = e.Company >= 0 ? Palette.Company(e.Company) : Palette.Accent;
            var item = Row("feed-item");
            item.pickingMode = PickingMode.Ignore;
            item.style.borderLeftColor = col;
            item.Add(FeedIcon(e, col));
            var lab = L(e.Text.ToString(), "feed-text");
            lab.pickingMode = PickingMode.Ignore;
            item.Add(lab);
            _feed.Add(item);
            while (_feed.childCount > 4) _feed.RemoveAt(0);
            _feed.style.left = FreeCenter().x;
            item.style.opacity = 0f;
            Animate(item, 0.25f, k => { item.style.opacity = k; item.style.translate = new Translate(0, 12f * (1f - k)); });
            item.schedule.Execute(() => Animate(item, 0.6f, k => item.style.opacity = 1f - k, () => item.RemoveFromHierarchy())).StartingIn(5500);
        }

        // Итоги хода игрока (доставки, сборы, события) — одной карточкой в ленте, без повторов при перерисовке панели.
        IList<LocText> _reportList;
        int _reportShown;

        void SkipReport(IList<LocText> report)
        {
            _reportList = report;
            _reportShown = report?.Count ?? 0;
        }

        void FeedReport(IList<LocText> report, int company)
        {
            if (report == null) return;
            if (!ReferenceEquals(report, _reportList) || report.Count < _reportShown) { _reportList = report; _reportShown = 0; }
            if (report.Count == _reportShown) return;
            var lines = new List<string>();
            bool bad = false;
            for (int i = _reportShown; i < report.Count; i++)
            {
                string s = report[i].ToString();
                if (string.IsNullOrEmpty(s)) continue;
                lines.Add(s);
                bad |= s.Contains("−");
            }
            _reportShown = report.Count;
            if (_feed == null || _replaying || lines.Count == 0) return;

            var col = Palette.Company(company);
            var item = Row("feed-item", "feed-report");
            item.pickingMode = PickingMode.Ignore;
            item.style.borderLeftColor = col;
            item.Add(IconBox(Icons.Dot, bad ? Palette.Danger : col, "feed-icon"));
            var lab = L(string.Join("\n", lines), "feed-text");
            lab.pickingMode = PickingMode.Ignore;
            item.Add(lab);
            _feed.Add(item);
            while (_feed.childCount > 4) _feed.RemoveAt(0);
            _feed.style.left = FreeCenter().x;
            item.style.opacity = 0f;
            Animate(item, 0.25f, k => { item.style.opacity = k; item.style.translate = new Translate(0, 12f * (1f - k)); });
            int ms = Mathf.Clamp(4000 + 1200 * lines.Count, 5500, 9000);
            item.schedule.Execute(() => Animate(item, 0.6f, k => item.style.opacity = 1f - k, () => item.RemoveFromHierarchy())).StartingIn(ms);
        }

        static VisualElement FeedIcon(LogEntry e, Color col)
        {
            string key = e.Text.Key ?? "";
            switch (key)
            {
                case "log.storm": return IconBox(Icons.Storm, Palette.Hazard(HazardKind.Storm), "feed-icon");
                case "log.ice": return IconBox(Icons.Ice, Palette.Hazard(HazardKind.Ice), "feed-icon");
                case "log.pirates": return IconBox(Icons.Pirates, Palette.Hazard(HazardKind.Pirates), "feed-icon");
                case "log.terminal":
                case "log.terminalFee": return IconBox(Icons.Terminal, col, "feed-icon");
                case "log.card":
                case "log.playCard": return IconBox(Icons.Card, col, "feed-icon");
            }
            var cargo = FindCargo(e.Text, 0);
            if (cargo != null)
            {
                var t = CargoThumb(cargo.Value, "feed-cargo");
                if (key == "log.hot" || key == "log.hotTaken" || key == "log.sniped") t.AddToClassList("feed-hot");
                return t;
            }
            return IconBox(Icons.Dot, col, "feed-icon");
        }

        /// <summary>Тип груза, упомянутый в строке журнала (ищем ключ cargo.* среди аргументов и частей).</summary>
        static CargoType? FindCargo(LocText t, int depth)
        {
            if (t == null || depth > 4) return null;
            if (t.Key != null && t.Key.StartsWith("cargo.", StringComparison.Ordinal)
                && Enum.TryParse(t.Key.Substring(6), out CargoType ct) && Enum.IsDefined(typeof(CargoType), ct)) return ct;
            if (t.Args != null)
                foreach (var a in t.Args)
                    if (a is LocText lt) { var r = FindCargo(lt, depth + 1); if (r != null) return r; }
            if (t.Parts != null)
                foreach (var p in t.Parts) { var r = FindCargo(p, depth + 1); if (r != null) return r; }
            return null;
        }

        // ───────────────────────── итоги раунда ─────────────────────────

        VisualElement _summary;

        /// <summary>Таблица после раунда: капитал компаний и изменение за раунд стрелками. Касание закрывает.</summary>
        public void ShowRoundSummary(int round, long[] before)
        {
            var g = _game;
            if (g == null || before == null || before.Length != g.Companies.Count || g.Companies.Count < 2) return;
            _summary?.RemoveFromHierarchy();
            var box = Panel("round-summary");
            box.Add(L(F("sum.title", round), "h2"));
            int place = 1;
            foreach (var c in g.Companies.OrderByDescending(x => x.NetWorth))
            {
                long d = c.NetWorth - before[c.Index];
                var row = Row("sum-row");
                row.Add(L((place++).ToString(Loc.Culture), "sum-place"));
                row.Add(Swatch(c.Index));
                row.Add(L(c.Name, "label", "grow", "shrink", "sum-name"));
                row.Add(L(Money.Fmt(c.NetWorth), "sum-worth"));
                if (d != 0) row.Add(IconBox(d > 0 ? Icons.Up : Icons.Down, d > 0 ? Good : Palette.Danger, "sum-arrow"));
                row.Add(L(d == 0 ? "±0" : (d > 0 ? "+" : "−") + Money.Fmt(Math.Abs(d)), "sum-delta", d > 0 ? "good" : d < 0 ? "danger" : "muted"));
                box.Add(row);
            }
            box.Add(L(T("sum.hint"), "hint", "center"));
            _hud.Add(box);
            _summary = box;
            float top = _topbar != null && !float.IsNaN(_topbar.worldBound.yMax) ? _topbar.worldBound.yMax + 8 : 58;
            box.style.left = FreeCenter().x;
            box.style.top = top;
            bool closing = false;
            void Close()
            {
                if (closing) return;
                closing = true;
                Animate(box, 0.3f, k => box.style.opacity = 1f - k, () => { box.RemoveFromHierarchy(); if (_summary == box) _summary = null; });
            }
            box.RegisterCallback<ClickEvent>(_ => Close());
            box.style.opacity = 0f;
            Animate(box, 0.25f, k => box.style.opacity = k);
            box.schedule.Execute(Close).StartingIn(6500);
        }

        // ───────────────────────── карты на руке ─────────────────────────

        void RenderHand(TurnPhase phase, Ship ship)
        {
            var g = _game;
            if (!g.Settings.Tactics) return;
            var comp = g.Companies[ship.Owner];
            bool canAct = phase == TurnPhase.PreRoll || phase == TurnPhase.PostMove || phase == TurnPhase.Skipped;
            var fx = new List<string>();
            if (ship.RollBonus > 0) fx.Add(F("card.fx.boost", ship.RollBonus));
            if (ship.Pilot) fx.Add(T("card.fx.pilot"));
            if (ship.Shield) fx.Add(T("card.fx.shield"));
            if (comp.Hand.Count == 0 && fx.Count == 0)
            {
                if (canAct && Coach) _turnBody.Add(L(T("hand.empty"), "hint"));
                return;
            }
            if (fx.Count > 0) _turnBody.Add(L(string.Join(" · ", fx), "tag-active"));
            if (comp.Hand.Count == 0) return;
            // Компактная полоска: значок и название. Описание и кнопка «Разыграть» — по нажатию.
            var row = Row("hand-strip");
            row.Add(L(F("hand.title", comp.Hand.Count, Rules.HandSize), "hand-count"));
            foreach (var t in comp.Hand)
            {
                var tt = t;
                bool ok = canAct && g.CanPlay(ship, tt, out _);
                var col = Palette.Tactic(tt);
                var chip = Row("tactic-chip");
                Border(chip, col);
                chip.Add(IconBox(Icons.Card, col, "tactic-chip-icon"));
                chip.Add(L(T("card." + tt), "tactic-chip-name"));
                if (!ok) chip.AddToClassList("tactic-off");
                chip.RegisterCallback<ClickEvent>(_ =>
                {
                    string name = T("card." + tt), hint = T("card." + tt + ".hint"), reason = null;
                    if (canAct && g.CanPlay(ship, tt, out reason))
                        ShowConfirm(name, hint, T("card.play"), T("btn.close"), () => OnPlayCard?.Invoke(tt));
                    else
                    {
                        if (!canAct) reason = T("card.notNow");
                        ShowMessage(name, string.IsNullOrEmpty(reason) ? hint : hint + "\n\n" + reason, false, T("btn.close"), null);
                    }
                });
                row.Add(chip);
            }
            _turnBody.Add(row);
        }

        // ───────────────────────── терминал в порту ─────────────────────────

        void RenderTerminal(Ship ship, int port)
        {
            var g = _game;
            if (!g.Settings.Terminals) return;
            var comp = g.Companies[ship.Owner];
            int owner = g.TerminalOwner[port];
            var box = new VisualElement();
            box.AddToClassList("terminal-box");
            if (owner >= 0) Border(box, Palette.Company(owner));
            var head = Row();
            head.Add(IconBox(Icons.Terminal, owner >= 0 ? Palette.Company(owner) : Palette.Accent, "terminal-icon"));
            var info = new VisualElement();
            info.AddToClassList("grow"); info.AddToClassList("shrink");
            if (owner == comp.Index)
            {
                info.Add(L(T("term.yours"), "label"));
                info.Add(L(F("term.yoursHint", Money.Fmt(Game.TerminalIncome(port)), Money.Fmt(Game.TerminalFee(port))), "muted", "small"));
            }
            else if (owner >= 0)
            {
                info.Add(L(F("term.rival", g.Companies[owner].Name), "label"));
                info.Add(L(F("term.rivalHint", Money.Fmt(Game.TerminalFee(port))), "muted", "small"));
            }
            else
            {
                info.Add(L(F("term.buyTitle", Money.Fmt(Game.TerminalPrice(port))), "label"));
                info.Add(L(F("term.buyHint", Money.Fmt(Game.TerminalIncome(port)), Money.Fmt(Game.TerminalFee(port)), g.TerminalCount(comp), Rules.MaxTerminals), "muted", "small"));
            }
            head.Add(info);
            box.Add(head);
            if (owner < 0)
            {
                bool ok = g.CanBuyTerminal(comp, out string why);
                var b = B(T("term.buy"), () => OnBuyTerminal?.Invoke(), "btn-small", "take-btn");
                b.SetEnabled(ok);
                head.Add(b);
                if (!ok && !string.IsNullOrEmpty(why)) box.Add(L(why, "reason"));
            }
            _turnBody.Add(box);
        }

        /// <summary>Метки «Выгодный фрахт до раунда N» / «Срочный фрахт» на карточке контракта.</summary>
        VisualElement SpecialTag(Contract c)
        {
            var r = Row("special-row");
            if (c.Hot)
            {
                r.Add(L(T("hot.tag"), "tag-hot"));
                r.Add(L(F("hot.until", c.ExpiresRound), "muted", "small", "gap-left"));
            }
            if (c.Rush) r.Add(L(T("rush.tag"), "tag-rush"));
            var me = HumanCompany;
            if (me != null && me.WatchId == c.Id) r.Add(IconBox(Icons.Star, Palette.Accent, "watch-star", "gap-left"));
            return r;
        }

        // ───────────────────────── выгодные фрахты ─────────────────────────

        Button _hotBtn;

        void RefreshHotButton()
        {
            if (_hotBtn == null || _game == null) return;
            int n = _game.HotContracts.Count();
            _hotBtn.text = F("hud.hot", n);
            _hotBtn.style.display = n > 0 && !_game.IsOver ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Все выгодные фрахты на карте: откуда, куда, сколько, до какого раунда; «следить».</summary>
        public void ShowHotList()
        {
            var g = _game;
            if (g == null) return;
            var box = Panel("modal", "menu");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            void Render()
            {
                scroll.Clear();
                var me = HumanCompany;
                scroll.Add(L(T("hot.title"), "event-title", "accent"));
                scroll.Add(L(T("hot.text"), "muted"));
                var list = g.HotContracts.ToList();
                if (list.Count == 0) scroll.Add(L(T("hot.none"), "hint"));
                var ship = me == null ? null : g.Active == me ? g.ActiveShip : me.Ships.FirstOrDefault(s => !s.Sunk);
                foreach (var c in list)
                {
                    var card = new VisualElement();
                    card.AddToClassList("contract");
                    card.AddToClassList("contract-hot");
                    card.style.borderLeftColor = Palette.Cargo(c.Cargo);
                    card.Add(CargoThumb(c.Cargo, "card-thumb"));
                    var body = new VisualElement();
                    body.AddToClassList("contract-body");
                    var r1 = Row();
                    r1.Add(CargoTag(c.Cargo));
                    r1.Add(L(Game.PortName(c.From), "label", "shrink"));
                    r1.Add(Spacer());
                    r1.Add(L(Money.Fmt(c.Pay), "contract-pay"));
                    body.Add(r1);
                    body.Add(L(Arrow + Game.PortName(c.To), "contract-to"));
                    string line = F("hot.until", c.ExpiresRound);
                    if (ship != null)
                    {
                        var path = g.Map.ShortestPath(ship.Node, g.Map.PortNode[c.From], g.EdgeBlocked);
                        if (path != null) line += " · " + F("hot.dist", path.Path.Count - 1);
                    }
                    body.Add(L(line, "muted", "small"));
                    card.Add(body);
                    if (me != null)
                    {
                        bool watching = me.WatchId == c.Id;
                        var cc = c;
                        var w = B(T(watching ? "hot.unwatch" : "hot.watch"), () => { OnWatch?.Invoke(cc); Render(); }, "btn-small", "take-btn");
                        if (watching) w.AddToClassList("watching");
                        card.Add(w);
                    }
                    scroll.Add(card);
                }
                scroll.Add(L(T("hot.watchHint"), "hint"));
            }
            Render();
            box.Add(B(T("btn.close"), Close, "btn-primary", "gap-top"));
            back = AddModal(box, Close);
        }

        // ───────────────────────── опасности на карте ─────────────────────────

        readonly List<VisualElement> _hazardIcons = new List<VisualElement>();
        string _hazardSig;

        void UpdateHazardIcons(Camera cam)
        {
            var g = _game;
            var pts = new List<(int node, HazardKind kind, int until)>();
            if (g.Settings.Hazards && !g.IsOver)
            {
                foreach (var h in g.Hazards) pts.Add((h.Center, h.Kind, h.UntilRound));
                if (g.IceSeason) foreach (int n in g.NsrNodes) pts.Add((n, HazardKind.Ice, 0));
            }
            string sig = string.Join(";", pts.Select(p => p.node + ":" + (int)p.kind + ":" + p.until));
            if (sig != _hazardSig)
            {
                _hazardSig = sig;
                foreach (var e in _hazardIcons) e.RemoveFromHierarchy();
                _hazardIcons.Clear();
                foreach (var p in pts)
                {
                    var box = new VisualElement();
                    box.AddToClassList("hazard-mark");
                    box.pickingMode = PickingMode.Ignore;
                    box.Add(IconBox(Icons.For(p.kind), Palette.Hazard(p.kind), "hazard-icon"));
                    if (p.until > 0)
                    {
                        var l = L(F("hz.until", p.until), "hazard-until");
                        l.pickingMode = PickingMode.Ignore;
                        l.style.color = Palette.Hazard(p.kind);
                        box.Add(l);
                    }
                    box.userData = p.node;
                    _overlay.Insert(0, box);
                    _hazardIcons.Add(box);
                }
            }
            foreach (var box in _hazardIcons)
            {
                var n = g.Map.Nodes[(int)box.userData];
                var pos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(MapView.ToWorld(n.Lon, n.Lat)), cam);
                box.style.left = pos.x;
                box.style.top = pos.y;
            }
        }

        /// <summary>Строка-предупреждение об опасности на пути хода.</summary>
        public static string HazardWarning(Game g, Ship ship, MapGraph.Move m)
        {
            var hz = g.HazardOnPath(m);
            if (hz == null) return null;
            string s = F("warn.hazard", T("hz." + hz.Value), Game.HazardChance(hz.Value));
            if (ship.Pilot) s += " " + T("warn.hazardPilot");
            return s;
        }

        // ───────────────────────── задание кампании в HUD ─────────────────────────

        VisualElement MissionChip(Game g, Mission m)
        {
            var chip = Row("chip", "chip-mission");
            chip.Add(IconBox(Icons.Star, Palette.Accent, "chip-icon"));
            chip.Add(L(Campaign.ProgressText(g, g.Companies[0]), "chip-text"));
            chip.RegisterCallback<ClickEvent>(_ => ShowMissionInfo(m));
            return chip;
        }

        /// <summary>Окно задания: цель, прогресс, за что звёзды.</summary>
        public void ShowMissionInfo(Mission m)
        {
            var g = _game;
            var box = Panel("modal");
            box.Add(L(T("mis." + m.Id + ".title"), "event-title", "accent"));
            box.Add(L(T("mis." + m.Id + ".text"), "event-text"));
            box.Add(L(Campaign.GoalText(m).ToString(), "label"));
            if (g != null && Campaign.Of(g) == m) box.Add(L(F("mis.progress", Campaign.ProgressText(g, g.Companies[0])), "accent"));
            foreach (var (stars, round) in new[] { (3, m.Star3), (2, m.Star2), (1, m.Rounds) })
            {
                var r = Row("upg-row");
                r.Add(StarsRow(stars));
                r.Add(L(F("mis.starBy", round), "label", "gap-left"));
                box.Add(r);
            }
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            box.Add(B(T("btn.ok"), Close, "btn-primary", "gap-top"));
            back = AddModal(box, Close);
        }

        // ───────────────────────── кампания и ранг ─────────────────────────

        /// <summary>Ранг капитана: название, опыт и полоска до следующего ранга.</summary>
        VisualElement RankBlock(int xp)
        {
            int rank = Captain.Rank(xp);
            int next = Captain.NextAt(rank);
            var box = new VisualElement();
            box.AddToClassList("rank");
            var r = Row();
            r.Add(IconBox(Icons.Star, Palette.Accent, "rank-icon"));
            r.Add(L(F("rank.line", T("rank." + rank)), "label", "grow", "shrink"));
            r.Add(L(next > 0 ? F("rank.xp", xp, next) : F("rank.xpMax", xp), "muted", "small"));
            box.Add(r);
            if (next > 0)
            {
                int cur = Captain.Thresholds[rank];
                var bar = new VisualElement();
                bar.AddToClassList("rank-bar");
                var fill = new VisualElement();
                fill.AddToClassList("rank-fill");
                fill.style.width = Length.Percent(Mathf.Clamp(100f * (xp - cur) / Mathf.Max(1, next - cur), 0f, 100f));
                bar.Add(fill);
                box.Add(bar);
            }
            return box;
        }

        int CampaignStarsTotal()
        {
            var info = CampaignData;
            if (info == null) return 0;
            int s = 0;
            for (int i = 0; i < Campaign.Missions.Length; i++) s += Mathf.Clamp(info.StarsOf(i), 0, 3);
            return s;
        }

        /// <summary>Список заданий кампании: звёзды, цели, замки.</summary>
        public void ShowCampaign(string playerName)
        {
            var info = CampaignData;
            if (info == null) return;
            var box = Panel("modal", "menu", "campaign");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("menu-scroll");
            box.Add(scroll);
            scroll.Add(L(T("camp.title"), "event-title", "accent"));
            var head = Row();
            head.Add(StarsRow(1, 1));
            head.Add(L(F("camp.stars", CampaignStarsTotal(), Campaign.MaxStars), "label", "gap-left"));
            scroll.Add(head);
            scroll.Add(RankBlock(info.Xp));
            scroll.Add(L(T("camp.hint"), "hint"));
            VisualElement back = null;
            void Close() => back.RemoveFromHierarchy();
            bool full = FullOwned();
            for (int i = 0; i < Campaign.Missions.Length; i++)
            {
                var m = Campaign.Missions[i];
                int idx = i;
                int stars = Mathf.Clamp(info.StarsOf(i), 0, 3);
                bool paid = !m.Free && !full;
                bool open = i == 0 || info.StarsOf(i - 1) > 0;
                var row = new VisualElement();
                row.AddToClassList("mission");
                if (!open) row.AddToClassList("mission-locked");
                var top = Row();
                top.Add(L((i + 1).ToString(Loc.Culture), "mission-num"));
                var txt = new VisualElement();
                txt.AddToClassList("grow"); txt.AddToClassList("shrink");
                txt.Add(L(T("mis." + m.Id + ".title") + (paid ? T("lock.suffix") : ""), "label", "mission-title"));
                txt.Add(L(Campaign.GoalText(m).ToString(), "muted", "small"));
                if (m.Scenario != Scenario.None) txt.Add(L(T("scen." + m.Scenario), "warn"));
                top.Add(txt);
                top.Add(StarsRow(stars));
                row.Add(top);
                var bottom = Row();
                if (!open) bottom.Add(L(T("camp.lockedPrev"), "hint"));
                else
                {
                    bottom.Add(L(T("mis." + m.Id + ".text"), "muted", "small", "grow", "shrink"));
                    bottom.Add(B(T(stars > 0 ? "camp.replay" : "camp.play"), () =>
                    {
                        if (!m.Free && !FullOwned()) { OnUpsell?.Invoke(); return; }
                        Close();
                        info.OnPlay?.Invoke(idx, playerName);
                    }, stars > 0 ? "btn-small" : "btn-primary", "take-btn"));
                }
                row.Add(bottom);
                scroll.Add(row);
            }
            box.Add(B(T("btn.close"), Close, "btn", "gap-top"));
            back = AddModal(box, Close);
        }

        /// <summary>Строки итогов партии: звёзды задания, опыт, новый ранг.</summary>
        void AddCareer(VisualElement to, bool compact)
        {
            var g = _game;
            var cr = Career;
            var m = Campaign.Of(g);
            if (m != null)
            {
                int stars = cr != null && cr.Stars >= 0 ? cr.Stars : Campaign.Stars(m, g.MissionRound);
                var r = Row("career-row");
                r.Add(StarsRow(stars, 3, compact ? "star" : "star-big"));
                to.Add(r);
                if (!compact && stars < 3) to.Add(L(F("over.starRounds", m.Star2, m.Star3), "hint"));
            }
            if (cr != null && cr.XpGained > 0)
            {
                to.Add(L(F("over.xp", cr.XpGained), "accent"));
                if (cr.RankAfter > cr.RankBefore) to.Add(L(F("over.rankUp", T("rank." + cr.RankAfter)), compact ? "label" : "title", "accent"));
                if (!compact) to.Add(RankBlock(cr.XpTotal));
            }
        }

        // ───────────────────────── обучение «Первый рейс» ─────────────────────────

        /// <summary>Шаг обучения: take, roll, sail, end, deliver (null — обучение выключено).</summary>
        public string GuideStep { get; set; }
        /// <summary>Контракт, который обучение предлагает взять.</summary>
        public Contract GuideContract { get; set; }
        /// <summary>Точка на карте, куда показывает стрелка на шаге sail.</summary>
        public Func<Vector2?> GuideWorld;

        VisualElement _guideArrow, _guideIcon, _guideTarget;
        Label _guideText;
        Button _rollBtn, _endBtn, _sailBtn, _guideTakeBtn;

        string GuideKey() => GuideStep switch
        {
            "take" => "guide.take",
            "roll" => "guide.roll",
            "sail" => _sailBtn != null ? "guide.confirm" : Touch ? "guide.sail.touch" : "guide.sail",
            "end" => "guide.end",
            "deliver" => "guide.deliver",
            _ => null
        };

        /// <summary>После перерисовки панели хода: на что показывает стрелка обучения.</summary>
        void SetupGuide()
        {
            _guideTarget = null;
            if (GuideStep == null || _game == null) { if (_guideArrow != null) _guideArrow.style.display = DisplayStyle.None; return; }
            switch (GuideStep)
            {
                case "take":
                    _guideTarget = _guideTakeBtn;
                    var take = _guideTakeBtn;
                    if (take != null) _turnBody.schedule.Execute(() =>
                    {
                        if (take.panel == null) return;
                        var card = take.parent;
                        _turnBody.ScrollTo(Touch && card.layout.height <= _turnBody.contentViewport.layout.height ? card : take);
                    }).StartingIn(60);
                    break;
                case "roll": _guideTarget = _rollBtn; break;
                case "sail": _guideTarget = _sailBtn; break;
                case "end": _guideTarget = _endBtn; break;
            }
            if (_guideArrow == null || _guideArrow.parent == null)
            {
                _guideArrow = new VisualElement();
                _guideArrow.AddToClassList("guide");
                _guideArrow.pickingMode = PickingMode.Ignore;
                _guideText = L("", "guide-text");
                _guideText.pickingMode = PickingMode.Ignore;
                _guideIcon = new VisualElement();
                _guideIcon.AddToClassList("guide-icon");
                _guideIcon.pickingMode = PickingMode.Ignore;
                _guideArrow.Add(_guideText);
                _guideArrow.Add(_guideIcon);
                // Above the turn panel, below modal dialogs; positions are already in root-panel coordinates.
                _root.Insert(_root.IndexOf(_modals), _guideArrow);
            }
            _guideText.text = T(GuideKey() ?? "guide.roll");
        }

        /// <summary>Каждый кадр: стрелка у кнопки (сбоку) или над точкой карты (сверху), слегка покачивается.</summary>
        void UpdateGuide(Camera cam)
        {
            if (_guideArrow == null) return;
            if (GuideStep == null || ModalOpen || _game == null || _game.Active.IsAI) { _guideArrow.style.display = DisplayStyle.None; return; }
            float bob = Mathf.Sin(Time.unscaledTime * 6f) * 6f;
            if (_guideTarget != null && _guideTarget.panel != null)
            {
                var r = _guideTarget.worldBound;
                if (float.IsNaN(r.width) || r.width <= 0 ||
                    (GuideStep == "take" && !_turnBody.contentViewport.worldBound.Contains(r.center))) { _guideArrow.style.display = DisplayStyle.None; return; }
                bool targetRight = r.center.x > PanelSize.x * 0.5f;
                _guideArrow.style.display = DisplayStyle.Flex;
                _guideArrow.style.flexDirection = targetRight ? FlexDirection.Row : FlexDirection.RowReverse;
                _guideIcon.style.backgroundImage = new StyleBackground(targetRight ? Icons.Right : Icons.Left);
                _guideArrow.style.left = targetRight ? r.xMin - 4 : r.xMax + 4;
                _guideArrow.style.top = r.center.y;
                _guideArrow.style.translate = new Translate(Length.Percent(targetRight ? -100 : 0), Length.Percent(-50));
                _guideIcon.style.translate = new Translate(targetRight ? bob : -bob, 0);
                return;
            }
            if (GuideStep == "sail" && GuideWorld?.Invoke() is Vector2 world)
            {
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(world), cam);
                _guideArrow.style.display = DisplayStyle.Flex;
                bool below = p.y < _guideArrow.layout.height + 24f;
                _guideArrow.style.flexDirection = below ? FlexDirection.ColumnReverse : FlexDirection.Column;
                _guideIcon.style.backgroundImage = new StyleBackground(below ? Icons.Up : Icons.Down);
                _guideArrow.style.left = p.x;
                _guideArrow.style.top = p.y + (below ? 22f : -22f);
                _guideArrow.style.translate = new Translate(Length.Percent(-50), Length.Percent(below ? 0 : -100));
                _guideIcon.style.translate = new Translate(0, bob);
                return;
            }
            _guideArrow.style.display = DisplayStyle.None;
        }
    }
}
