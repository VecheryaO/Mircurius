using System.Collections.Generic;
using Mircurius.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mircurius.UI
{
    /// <summary>
    /// v1.3, полировка: монеты летят от порта доставки в панель компании, события и новости
    /// выходят как карта из колоды и переворачиваются лицом.
    /// </summary>
    public sealed partial class GameUI
    {
        // ───────────────────────── монеты ─────────────────────────

        /// <summary>Компании, у которых сумма пока не докручивается: ждём, пока долетит первая монета.</summary>
        readonly Dictionary<int, float> _moneyHold = new Dictionary<int, float>();

        /// <summary>Придержать прокрутку денег компании (не дольше seconds), пока к ней летят монеты.</summary>
        public void HoldMoney(int company, float seconds) => _moneyHold[company] = Time.unscaledTime + seconds;

        bool MoneyHeld(int company)
        {
            if (!_moneyHold.TryGetValue(company, out var until)) return false;
            if (Time.unscaledTime < until) return true;
            _moneyHold.Remove(company);
            return false;
        }

        void ReleaseMoney(int company)
        {
            if (!_moneyHold.Remove(company)) return;
            if (!_moneyTicking && _root != null) StartMoneyTick();
        }

        /// <summary>Монеты вылетают из порта доставки, разлетаются веером и летят к деньгам компании.</summary>
        public void CoinsFly(Vector2 world, Camera cam, int company, int count)
        {
            if (_root?.panel == null || count <= 0) { ReleaseMoney(company); return; }
            var from = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, MapView.NearCam(world), cam);
            from.y -= 30f;
            const float flight = 0.62f, stagger = 0.06f;
            for (int i = 0; i < count; i++)
            {
                var coin = new VisualElement();
                coin.AddToClassList("coin");
                coin.pickingMode = PickingMode.Ignore;
                coin.style.left = from.x;
                coin.style.top = from.y;
                coin.style.opacity = 0f;
                _overlay.Add(coin);
                float delay = i * stagger, total = flight + delay;
                var spread = new Vector2(Random.Range(-34f, 34f), Random.Range(-30f, 6f));
                bool first = i == 0;
                Animate(coin, total, k =>
                {
                    float t = Mathf.Clamp01((k * total - delay) / flight);
                    if (t <= 0f) return;
                    var a = from + spread;
                    Vector2 p;
                    if (t < 0.22f) p = Vector2.Lerp(from, a, Ease(t / 0.22f));
                    else
                    {
                        float e = Ease((t - 0.22f) / 0.78f);
                        p = Vector2.Lerp(a, CoinTarget(company, from), e);
                        p.y -= 50f * Mathf.Sin(Mathf.PI * e);
                    }
                    coin.style.left = p.x;
                    coin.style.top = p.y;
                    coin.style.opacity = t < 0.1f ? t / 0.1f : 1f;
                    float s = t > 0.85f ? Mathf.Lerp(1f, 0.55f, (t - 0.85f) / 0.15f) : 1f;
                    // «Вращение» монеты: ребро — плоскость.
                    float spin = 0.45f + 0.55f * Mathf.Abs(Mathf.Cos(t * 9f + i));
                    coin.style.scale = new Scale(new Vector3(s * spin, s, 1f));
                }, () =>
                {
                    coin.RemoveFromHierarchy();
                    if (first) ReleaseMoney(company);
                    PulseMoney(company);
                });
            }
        }

        /// <summary>Куда летят монеты: сумма денег компании, иначе её строка, иначе верхняя панель.</summary>
        Vector2 CoinTarget(int company, Vector2 fallback)
        {
            static bool Ok(Rect r) => !float.IsNaN(r.width) && r.width > 1f && r.height > 1f;
            if (_moneyLabels.TryGetValue(company, out var lab) && lab.panel != null && Ok(lab.worldBound))
            {
                var r = lab.worldBound;
                return new Vector2(r.x + Mathf.Min(r.width, 70f) * 0.5f, r.center.y);
            }
            if (_companies != null && _companies.childCount > company + 1)
            {
                var r = _companies[company + 1].worldBound;
                if (Ok(r)) return new Vector2(r.x + 30f, r.center.y);
            }
            if (_topbar != null && Ok(_topbar.worldBound))
                return new Vector2(_topbar.worldBound.x + 40f, _topbar.worldBound.center.y);
            return fallback + new Vector2(0, -140f);
        }

        void PulseMoney(int company)
        {
            if (!_moneyLabels.TryGetValue(company, out var lab) || lab.panel == null) return;
            Animate(lab, 0.22f, k => lab.style.scale = new Scale(Vector3.one * (1.14f - 0.14f * k)));
        }

        // ───────────────────────── карта события ─────────────────────────

        /// <summary>
        /// Окно события выходит как карта: рубашкой вверх вылетает из «колоды» в правом нижнем углу,
        /// встаёт посередине и переворачивается лицом.
        /// </summary>
        void DealAsCard(VisualElement box, bool bad)
        {
            var back = new VisualElement();
            back.AddToClassList("card-back");
            if (bad) back.AddToClassList("card-back-bad");
            back.pickingMode = PickingMode.Ignore;
            var frame = new VisualElement();
            frame.AddToClassList("card-back-frame");
            frame.pickingMode = PickingMode.Ignore;
            var emblem = IconBox(Icons.Star, bad ? Palette.Danger : Palette.Accent, "card-back-emblem");
            emblem.pickingMode = PickingMode.Ignore;
            frame.Add(emblem);
            back.Add(frame);
            box.Add(back);
            box.style.opacity = 0f;

            var size = PanelSize;
            float dx = float.IsNaN(size.x) || size.x <= 0 ? 300f : size.x * 0.38f;
            float dy = float.IsNaN(size.y) || size.y <= 0 ? 200f : size.y * 0.42f;
            const float flyPart = 0.45f;
            bool flipped = false;
            Animate(box, 0.8f, k =>
            {
                box.style.opacity = 1f;
                float fly = Ease(Mathf.Clamp01(k / flyPart));
                float baseScale = Mathf.Lerp(0.32f, 1f, fly);
                box.style.translate = new Translate(dx * (1f - fly), dy * (1f - fly));
                box.style.rotate = new Rotate(-16f * (1f - fly));
                float sx = 1f, lift = 1f;
                if (k > flyPart)
                {
                    float f = (k - flyPart) / (1f - flyPart);
                    sx = Mathf.Abs(Mathf.Cos(Mathf.PI * f));
                    lift = 1f + 0.06f * Mathf.Sin(Mathf.PI * f);
                    if (f >= 0.5f && !flipped) { flipped = true; back.style.display = DisplayStyle.None; }
                }
                box.style.scale = new Scale(new Vector3(baseScale * lift * Mathf.Max(sx, 0.02f), baseScale * lift, 1f));
            }, () =>
            {
                back.RemoveFromHierarchy();
                box.style.translate = StyleKeyword.Null;
                box.style.rotate = StyleKeyword.Null;
                box.style.scale = StyleKeyword.Null;
                box.style.opacity = 1f;
            });
        }
    }
}
