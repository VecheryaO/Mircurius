using System;
using System.Collections.Generic;
using System.Linq;
using Mircurius.Core;
using Mircurius.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    /// <summary>
    /// v1.2, «блок А»: всё, что показывает изменения движением, а не текстом.
    /// Большой кубик, счётчик шагов над фишкой, значки грузов на карте, плашка захода в порт,
    /// перелёт карточки груза в трюм, прокрутка денег компании.
    /// </summary>
    public sealed partial class GameUI
    {
        // ───────────────────────── общие элементы ─────────────────────────

        /// <summary>Картинка груза в рамке цвета его типа (без картинки — цветная плашка).</summary>
        static VisualElement CargoThumb(CargoType t, params string[] cls)
        {
            var e = new VisualElement();
            e.AddToClassList("cargo-thumb");
            foreach (var c in cls) e.AddToClassList(c);
            var col = Palette.Cargo(t);
            e.style.borderTopColor = col; e.style.borderBottomColor = col;
            e.style.borderLeftColor = col; e.style.borderRightColor = col;
            var tex = Art.Cargo(t);
            if (tex != null) e.style.backgroundImage = new StyleBackground(tex);
            else e.style.backgroundColor = Palette.WithA(col, 0.5f);
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        /// <summary>Короткая метка типа груза в его цвете.</summary>
        static Label CargoTag(CargoType t)
        {
            var l = L(CargoInfo.Short(t), "cargo-tag");
            l.style.backgroundColor = Palette.Cargo(t);
            l.style.color = Palette.OceanDeep;
            return l;
        }

        /// <summary>
        /// Шкала срока: total делений; used — уже прошло (тусклые), need — сколько ещё займёт путь
        /// (зелёные, а если не успеваем — красные до конца). Больше 14 ходов — деления укрупняются.
        /// </summary>
        static VisualElement TimeBar(int total, int used, int need)
        {
            var bar = new VisualElement();
            bar.AddToClassList("time-bar");
            bar.pickingMode = PickingMode.Ignore;
            if (total <= 0) return bar;
            int segs = Mathf.Min(total, 14);
            float per = total / (float)segs;
            bool late = used + need > total;
            for (int i = 0; i < segs; i++)
            {
                float a = i * per, b = (i + 1) * per;
                var s = new VisualElement();
                s.AddToClassList("time-seg");
                if (b <= used + 0.001f) s.AddToClassList("time-used");
                else if (late) s.AddToClassList("time-late");
                else if (a < used + need) s.AddToClassList("time-need");
                bar.Add(s);
            }
            return bar;
        }

        Vector2 PanelSize => _root == null ? Vector2.zero : new Vector2(_root.layout.width, _root.layout.height);

        /// <summary>Центр свободной от панелей области в координатах панели.</summary>
        Vector2 FreeCenter()
        {
            var a = FreeAreaAnchor();
            var s = PanelSize;
            if (float.IsNaN(s.x) || s.x <= 0) return new Vector2(400, 300);
            return new Vector2(a.x * s.x, (1f - a.y) * s.y);
        }

        static float Ease(float t) => t * t * (3f - 2f * t);

        /// <summary>Анимация на планировщике UI: f(0..1) каждые 16 мс, затем done.</summary>
        void Animate(VisualElement host, float seconds, Action<float> f, Action done = null)
        {
            long t0 = -1;
            bool finished = false;
            host.schedule.Execute(ts =>
            {
                if (t0 < 0) t0 = ts.now;
                float k = Mathf.Clamp01((ts.now - t0) / (seconds * 1000f));
                f(k);
                if (k >= 1f && !finished) { finished = true; done?.Invoke(); }
            }).Every(16).Until(() => finished || host.panel == null);
        }

        // ───────────────────────── два больших кубика ─────────────────────────

        VisualElement _diceStage, _diceChips;
        readonly VisualElement[] _bigDice = new VisualElement[2];
        Label _diceTotal;
        readonly VisualElement[][] _pips = { new VisualElement[9], new VisualElement[9] };

        static readonly int[][] PipFaces =
        {
            new int[0], new[] { 4 }, new[] { 0, 8 }, new[] { 0, 4, 8 }, new[] { 0, 2, 6, 8 },
            new[] { 0, 2, 4, 6, 8 }, new[] { 0, 2, 3, 5, 6, 8 }
        };

        void BuildDice()
        {
            if (_diceStage != null) return;
            _diceStage = new VisualElement();
            _diceStage.AddToClassList("dice-stage");
            _diceStage.pickingMode = PickingMode.Ignore;
            var pair = Row("dice-pair");
            pair.pickingMode = PickingMode.Ignore;
            for (int d = 0; d < 2; d++)
            {
                var die = new VisualElement();
                die.AddToClassList("big-die");
                die.pickingMode = PickingMode.Ignore;
                for (int r = 0; r < 3; r++)
                {
                    var row = new VisualElement();
                    row.AddToClassList("pip-row");
                    row.pickingMode = PickingMode.Ignore;
                    for (int c = 0; c < 3; c++)
                    {
                        var cell = new VisualElement();
                        cell.AddToClassList("pip-cell");
                        cell.pickingMode = PickingMode.Ignore;
                        var pip = new VisualElement();
                        pip.AddToClassList("pip");
                        pip.pickingMode = PickingMode.Ignore;
                        cell.Add(pip);
                        row.Add(cell);
                        _pips[d][r * 3 + c] = pip;
                    }
                    die.Add(row);
                }
                _bigDice[d] = die;
                pair.Add(die);
            }
            _diceStage.Add(pair);
            _diceChips = Row("dice-chips");
            _diceChips.pickingMode = PickingMode.Ignore;
            _diceStage.Add(_diceChips);
            _diceTotal = L("", "dice-total");
            _diceTotal.pickingMode = PickingMode.Ignore;
            _diceStage.Add(_diceTotal);
            _overlay.Add(_diceStage);
            _diceStage.style.display = DisplayStyle.None;
        }

        /// <summary>Показать кубик посреди свободной части карты (до начала броска).</summary>
        public void DiceShow(Color tint)
        {
            BuildDice();
            _diceChips.Clear();
            _diceTotal.text = "";
            _diceStage.style.display = DisplayStyle.Flex;
            _diceStage.style.opacity = 1f;
            var c = FreeCenter();
            _diceStage.style.left = c.x;
            _diceStage.style.top = c.y;
            foreach (var die in _bigDice)
            {
                die.style.borderTopColor = tint; die.style.borderBottomColor = tint;
                die.style.borderLeftColor = tint; die.style.borderRightColor = tint;
            }
        }

        /// <summary>Кадр броска: грани обоих кубиков, поворот, масштаб и подскок (второй кубик — зеркально и в противофазе).</summary>
        public void DiceFrame(int face1, int face2, float angle, float scale, float hop)
        {
            if (_bigDice[0] == null) return;
            int[] faces = { Mathf.Clamp(face1, 1, 6), Mathf.Clamp(face2, 1, 6) };
            for (int d = 0; d < 2; d++)
            {
                for (int i = 0; i < 9; i++) _pips[d][i].style.visibility = Visibility.Hidden;
                foreach (int i in PipFaces[faces[d]]) _pips[d][i].style.visibility = Visibility.Visible;
                float a = d == 0 ? angle : -angle * 0.8f, h = d == 0 ? hop : hop * 0.7f;
                _bigDice[d].style.rotate = new Rotate(a);
                _bigDice[d].style.scale = new Scale(new Vector3(scale, scale, 1));
                _bigDice[d].style.translate = new Translate(0, -h);
            }
        }

        /// <summary>Фишка-слагаемое под кубиком: «+1 двигатель», «−1 событие».</summary>
        public void DiceChip(int value, string what)
        {
            if (_diceChips == null || value == 0) return;
            string sign = value > 0 ? "+" + value : "−" + (-value);
            var chip = L(sign + " " + what, "dice-chip", value > 0 ? "chip-good" : "chip-bad");
            chip.pickingMode = PickingMode.Ignore;
            chip.style.opacity = 0f;
            _diceChips.Add(chip);
            Animate(chip, 0.2f, k => { chip.style.opacity = k; chip.style.translate = new Translate(0, 10f * (1f - k)); });
        }

        public void DiceTotal(int total)
        {
            if (_diceTotal == null) return;
            _diceTotal.text = "= " + total.ToString(Loc.Culture);
            Animate(_diceTotal, 0.2f, k => _diceTotal.style.scale = new Scale(Vector3.one * (1.4f - 0.4f * k)));
        }

        public void DiceHide(float seconds = 0.25f)
        {
            if (_diceStage == null || _diceStage.style.display == DisplayStyle.None) return;
            Animate(_diceStage, seconds, k => _diceStage.style.opacity = 1f - k,
                () => _diceStage.style.display = DisplayStyle.None);
        }

        // ───────────────────────── фишка на карте: шаги и грузы ─────────────────────────

        /// <summary>Где сейчас фишка ходящего судна (мировые координаты) — задаёт контроллер.</summary>
        public Func<Vector2?> ActiveShipPos;
        /// <summary>Сколько шагов осталось пройти (0 — счётчик скрыт).</summary>
        public int StepsLeft;

        Label _stepBadge;
        VisualElement _shipCargo;
        string _shipCargoSig;
        readonly Dictionary<int, VisualElement> _portMarkers = new Dictionary<int, VisualElement>();
        string _portMarkSig;

        void UpdateShipOverlay(Camera cam)
        {
            if (_stepBadge == null)
            {
                _stepBadge = L("", "step-badge");
                _stepBadge.pickingMode = PickingMode.Ignore;
                _overlay.Add(_stepBadge);
                _shipCargo = Row("ship-cargo");
                _shipCargo.pickingMode = PickingMode.Ignore;
                _overlay.Add(_shipCargo);
            }
            var ship = _game.IsOver ? null : _game.ActiveShip;
            Vector2? world = ship != null ? ActiveShipPos?.Invoke() : null;
            if (world == null)
            {
                _stepBadge.style.display = DisplayStyle.None;
                _shipCargo.style.display = DisplayStyle.None;
                return;
            }
            var basePos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(world.Value), cam);

            // Грузы в трюмах — маленькие значки над фишкой.
            string sig = string.Join(",", ship.Holds.Where(h => h != null).Select(h => (int)h.Cargo));
            if (sig != _shipCargoSig)
            {
                _shipCargoSig = sig;
                _shipCargo.Clear();
                foreach (var h in ship.Holds) if (h != null) _shipCargo.Add(CargoThumb(h.Cargo, "cargo-mini"));
            }
            _shipCargo.style.display = sig.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _shipCargo.style.left = basePos.x;
            _shipCargo.style.top = basePos.y - 34;

            if (StepsLeft > 0)
            {
                string n = StepsLeft.ToString(Loc.Culture);
                if (_stepBadge.text != n)
                {
                    _stepBadge.text = n;
                    var badge = _stepBadge;
                    Animate(badge, 0.18f, k => badge.style.scale = new Scale(Vector3.one * (1.35f - 0.35f * k)));
                }
                _stepBadge.style.display = DisplayStyle.Flex;
                _stepBadge.style.left = basePos.x;
                _stepBadge.style.top = basePos.y - (sig.Length > 0 ? 72 : 48);
            }
            else _stepBadge.style.display = DisplayStyle.None;
        }

        /// <summary>Порты назначения своих грузов: значок груза над портом.</summary>
        void UpdatePortMarkers(Camera cam)
        {
            var ship = _game.IsOver || _game.Active.IsAI ? null : _game.ActiveShip;
            var want = new Dictionary<int, List<CargoType>>();
            if (ship != null)
                foreach (var h in ship.Holds)
                {
                    if (h == null) continue;
                    if (!want.TryGetValue(h.To, out var list)) want[h.To] = list = new List<CargoType>();
                    list.Add(h.Cargo);
                }
            string sig = string.Join(";", want.OrderBy(k => k.Key).Select(k => k.Key + ":" + string.Join(",", k.Value.Select(c => (int)c))));
            if (sig != _portMarkSig)
            {
                _portMarkSig = sig;
                foreach (var m in _portMarkers.Values) m.RemoveFromHierarchy();
                _portMarkers.Clear();
                foreach (var kv in want)
                {
                    var m = Row("port-marker");
                    m.pickingMode = PickingMode.Ignore;
                    foreach (var c in kv.Value) m.Add(CargoThumb(c, "cargo-mini"));
                    _overlay.Add(m);
                    _portMarkers[kv.Key] = m;
                }
            }
            foreach (var kv in _portMarkers)
            {
                var n = _game.Map.Nodes[_game.Map.PortNode[kv.Key]];
                var pos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(MapView.ToWorld(n.Lon, n.Lat)), cam);
                kv.Value.style.left = pos.x;
                kv.Value.style.top = pos.y - 30;
            }
        }

        void ClearMapMarkers()
        {
            foreach (var m in _portMarkers.Values) m.RemoveFromHierarchy();
            _portMarkers.Clear();
            _portMarkSig = null;
            _shipCargoSig = null;
            _shipCargo?.Clear();
            if (_shipCargo != null) _shipCargo.style.display = DisplayStyle.None;
            if (_stepBadge != null) _stepBadge.style.display = DisplayStyle.None;
            StepsLeft = 0;
        }

        // ───────────────────────── заход в порт ─────────────────────────

        VisualElement _portBanner;

        /// <summary>Плашка «Заход в порт» с иллюстрацией порта: выезжает сверху и гаснет.</summary>
        public void ShowPortBanner(int port)
        {
            _portBanner?.RemoveFromHierarchy();
            var b = new VisualElement();
            b.AddToClassList("port-banner");
            b.pickingMode = PickingMode.Ignore;
            var tex = Art.Port(port);
            if (tex != null) b.style.backgroundImage = new StyleBackground(tex);
            var shade = new VisualElement();
            shade.AddToClassList("port-banner-shade");
            shade.pickingMode = PickingMode.Ignore;
            var sub = L(T("port.arrive"), "port-banner-sub");
            var name = L(Game.PortName(port), "port-banner-name");
            sub.pickingMode = PickingMode.Ignore; name.pickingMode = PickingMode.Ignore;
            shade.Add(sub);
            shade.Add(name);
            b.Add(shade);
            _overlay.Add(b);
            _portBanner = b;
            var c = FreeCenter();
            float top = _topbar != null && !float.IsNaN(_topbar.worldBound.yMax) ? _topbar.worldBound.yMax + 10 : 60;
            b.style.left = c.x;
            b.style.top = top;
            Animate(b, 2.2f, k =>
            {
                float a = k < 0.12f ? k / 0.12f : k > 0.8f ? (1f - k) / 0.2f : 1f;
                b.style.opacity = a;
                b.style.translate = new Translate(Length.Percent(-50), -18f * (1f - Mathf.Min(1f, k / 0.12f)));
            }, () => { b.RemoveFromHierarchy(); if (_portBanner == b) _portBanner = null; });
        }

        // ───────────────────────── перелёты грузов ─────────────────────────

        Contract _flyContract;
        Rect _flyFrom;

        /// <summary>Взять контракт: запомнить, откуда полетит карточка, и передать контроллеру.</summary>
        void TakeWithFly(Contract c, VisualElement from)
        {
            _flyContract = c;
            _flyFrom = from != null ? from.worldBound : default;
            OnTake?.Invoke(c);
        }

        /// <summary>Слот трюма для только что взятого груза: картинка прилетает из карточки биржи.</summary>
        void FlyIntoSlot(Contract c, VisualElement slotThumb)
        {
            if (_flyContract != c || _flyFrom.width <= 0) return;
            var from = _flyFrom;
            _flyContract = null;
            slotThumb.style.opacity = 0f;
            void Start(GeometryChangedEvent _)
            {
                slotThumb.UnregisterCallback<GeometryChangedEvent>(Start);
                var to = slotThumb.worldBound;
                if (float.IsNaN(to.width) || to.width <= 0) { slotThumb.style.opacity = 1f; return; }
                var ghost = CargoThumb(c.Cargo, "cargo-ghost");
                ghost.style.position = Position.Absolute;
                _overlay.Add(ghost);
                Animate(ghost, 0.5f, k =>
                {
                    float e = Ease(k);
                    ghost.style.left = Mathf.Lerp(from.x, to.x, e);
                    ghost.style.top = Mathf.Lerp(from.y, to.y, e) - 60f * Mathf.Sin(Mathf.PI * k);
                    ghost.style.width = Mathf.Lerp(from.width, to.width, e);
                    ghost.style.height = Mathf.Lerp(from.height, to.height, e);
                }, () =>
                {
                    ghost.RemoveFromHierarchy();
                    slotThumb.style.opacity = 1f;
                    Animate(slotThumb, 0.25f, k => slotThumb.style.scale = new Scale(Vector3.one * (1.18f - 0.18f * k)));
                });
            }
            slotThumb.RegisterCallback<GeometryChangedEvent>(Start);
        }

        /// <summary>Доставка: картинка груза выскакивает над портом, поднимается и гаснет.</summary>
        public void CargoPop(Vector2 world, Camera cam, CargoType cargo, int index)
        {
            if (_root?.panel == null) return;
            var e = CargoThumb(cargo, "cargo-pop");
            e.style.position = Position.Absolute;
            _overlay.Add(e);
            float dx = (index - 0.5f) * 44f;
            Animate(e, 1.4f, k =>
            {
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(world), cam);
                float s = k < 0.15f ? Mathf.Lerp(0.3f, 1.15f, k / 0.15f) : Mathf.Lerp(1.15f, 0.9f, (k - 0.15f) / 0.85f);
                e.style.left = p.x + dx;
                e.style.top = p.y - 40 - 70 * Ease(k);
                e.style.scale = new Scale(Vector3.one * s);
                e.style.opacity = Mathf.Clamp01(1.6f - 1.6f * k);
            }, () => e.RemoveFromHierarchy());
        }

        // ───────────────────────── деньги компании ─────────────────────────

        readonly Dictionary<int, Label> _moneyLabels = new Dictionary<int, Label>();
        readonly Dictionary<int, double> _moneyShown = new Dictionary<int, double>();
        readonly Dictionary<int, long> _moneyTarget = new Dictionary<int, long>();
        bool _moneyTicking;

        /// <summary>Подпись денег компании, которая «докручивается» до нового значения.</summary>
        Label MoneyLabel(Company c)
        {
            var lab = L("", "company-money", c.Money < 0 ? "danger" : "accent");
            _moneyLabels[c.Index] = lab;
            _moneyTarget[c.Index] = c.Money;
            if (!_moneyShown.ContainsKey(c.Index)) _moneyShown[c.Index] = c.Money;
            double shown = _moneyShown[c.Index];
            lab.text = Money.Fmt((long)Math.Round(shown));
            if (Math.Abs(shown - c.Money) >= 1 && !_moneyTicking) StartMoneyTick();
            return lab;
        }

        void StartMoneyTick()
        {
            _moneyTicking = true;
            _root.schedule.Execute(() =>
            {
                bool any = false;
                foreach (var idx in _moneyTarget.Keys.ToList())
                {
                    if (MoneyHeld(idx)) { any = true; continue; }   // монеты ещё летят к этой компании
                    double shown = _moneyShown.TryGetValue(idx, out var s) ? s : _moneyTarget[idx];
                    long target = _moneyTarget[idx];
                    double diff = target - shown;
                    if (Math.Abs(diff) < 1) shown = target;
                    else { shown += diff * 0.14 + Math.Sign(diff) * Math.Min(Math.Abs(diff), 2000); any = true; }
                    if (Math.Abs(target - shown) < 1) shown = target;
                    _moneyShown[idx] = shown;
                    if (_moneyLabels.TryGetValue(idx, out var lab) && lab.panel != null)
                    {
                        lab.text = Money.Fmt((long)Math.Round(shown));
                        lab.EnableInClassList("money-up", any && diff > 0);
                        lab.EnableInClassList("money-down", any && diff < 0);
                    }
                }
                if (!any)
                {
                    _moneyTicking = false;
                    foreach (var lab in _moneyLabels.Values) { lab.RemoveFromClassList("money-up"); lab.RemoveFromClassList("money-down"); }
                }
            }).Every(16).Until(() => !_moneyTicking);
        }

        void ResetVisuals()
        {
            _moneyLabels.Clear(); _moneyShown.Clear(); _moneyTarget.Clear();
            _moneyTicking = false;
            _moneyHold.Clear();
            _flyContract = null;
            ClearMapMarkers();
            _portBanner?.RemoveFromHierarchy();
            _portBanner = null;
            if (_diceStage != null) _diceStage.style.display = DisplayStyle.None;
            ClearLiving();
        }
    }
}
