using System.Collections;
using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;

namespace Mircurius.View
{
    /// <summary>
    /// Фишка-судно: силуэт по типу судна в цвете компании, носовой бурун и кильватерный след,
    /// покачивание на волне и плавный ход по сглаженной траектории.
    /// </summary>
    public sealed class ShipView : MonoBehaviour
    {
        public Ship Ship { get; private set; }
        public bool Moving { get; private set; }

        Transform _hull;
        MeshFilter _selRing;
        Vector2 _offset;
        float _phase;
        Transform _shadow;
        Mesh _hullMesh, _ringMesh, _shadowMesh;
        Color _color;
        int _modelKey = -1;
        float _heading, _turnRate, _speed;

        public static ShipView Create(Transform parent, Ship ship, Color color, Material glow, int slot)
        {
            var go = new GameObject($"Ship {ship.Name}");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<ShipView>();
            v.Ship = ship;
            v._color = color;
            v._phase = Random.value * 10f;
            v.SetOffsetSlot(slot);

            var hull = new GameObject("Hull");
            hull.transform.SetParent(go.transform, false);
            v._hull = hull.transform;
            var mf = hull.AddComponent<MeshFilter>();
            v._hullMesh = new Mesh { name = "Ship hull" };
            mf.sharedMesh = v._hullMesh;
            v.RebuildModel();
            var mr = hull.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glow;
            mr.sortingOrder = 9;

            var mb = new MeshBuilder();
            var ring = new GameObject("Selection");
            ring.transform.SetParent(go.transform, false);
            v._selRing = ring.AddComponent<MeshFilter>();
            var rr = ring.AddComponent<MeshRenderer>();
            rr.sharedMaterial = glow;
            rr.sortingOrder = 8;
            mb.Ring(Vector2.zero, 0.34f, 0.035f, Palette.WithA(color, 0.9f), 32);
            v._selRing.sharedMesh = v._ringMesh = mb.ToMesh();
            ring.SetActive(false);
            var shadow = new GameObject("Shadow");
            v._shadow = shadow.transform;
            shadow.transform.SetParent(go.transform, false);
            mb.Clear();
            mb.Circle(Vector2.zero, 1f, Palette.WithA(Palette.OceanDeep, 0.72f), 24);
            shadow.AddComponent<MeshFilter>().sharedMesh = v._shadowMesh = mb.ToMesh();
            var shadowRenderer = shadow.AddComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = glow;
            shadowRenderer.sortingOrder = 8;

            var wake = new GameObject("Wake");
            wake.transform.SetParent(go.transform, false);
            v._wakeMesh = new Mesh { name = "Ship wake" };
            v._wakeMesh.MarkDynamic();
            wake.AddComponent<MeshFilter>().sharedMesh = v._wakeMesh;
            var wakeRenderer = wake.AddComponent<MeshRenderer>();
            wakeRenderer.sharedMaterial = glow;
            wakeRenderer.sortingOrder = 7;
            return v;
        }

        public void SetSelected(bool on) => _selRing.gameObject.SetActive(on);

        // ───────────────────────── Модель ─────────────────────────

        static readonly Color Eco = Palette.Hex(0x5BD19A);

        /// <summary>Ключ облика: класс, уровень модели и модернизации — при смене любого фишка перестраивается.</summary>
        int ModelKey() => ((int)Ship.Class * 8 + Ship.Level) * 1024 + (int)Ship.Upgrades;

        /// <summary>Перестроить силуэт: тип судна и модернизации видны на фишке (нос вправо, +X).</summary>
        void RebuildModel()
        {
            _modelKey = ModelKey();
            var mb = new MeshBuilder();
            Color c = _color;
            Color deck = Color.Lerp(c, Palette.Panel, 0.44f);
            Color light = Color.Lerp(c, Palette.Text, 0.3f);
            Color dark = Color.Lerp(c, Palette.OceanDeep, 0.35f);
            Color white = Palette.Text;
            bool extra = Ship.Has(Upgrade.ExtraHold);
            Color funnel = Ship.Has(Upgrade.EcoEngine) ? Eco : Ship.Has(Upgrade.FastEngine) ? Palette.Accent : Palette.OceanDeep;

            switch (Ship.Class)
            {
                case ShipClass.Container:
                {
                    HullShape(mb, -0.2f, 0.26f, 0.11f, 0.09f, 2.3f, deck);
                    // Штабели контейнеров: ряды по обе стороны от диаметральной плоскости.
                    int bays = extra ? 5 : 4;
                    float x0 = -0.085f, span = 0.2f, w = span / bays;
                    for (int b = 0; b < bays; b++)
                    {
                        float x = x0 + b * w;
                        Color top = b % 2 == 0 ? c : light;
                        Color bottom = b % 2 == 0 ? light : Color.Lerp(c, Palette.Accent, 0.25f);
                        Box(mb, x + 0.003f, 0.006f, x + w - 0.004f, 0.075f, top);
                        Box(mb, x + 0.003f, -0.075f, x + w - 0.004f, -0.006f, bottom);
                    }
                    Bridge(mb, -0.175f, -0.12f, 0.09f, white, funnel);
                    mb.Line(new(0.14f, 0f), new(0.21f, 0f), 0.014f, dark);
                    break;
                }
                case ShipClass.Tanker:
                {
                    HullShape(mb, -0.21f, 0.27f, 0.1f, 0.12f, 1.8f, Color.Lerp(c, Palette.OceanDeep, 0.2f));
                    // Палубный трубопровод с манифольдом посередине и купола танков.
                    mb.Line(new(-0.11f, 0f), new(0.21f, 0f), 0.014f, white);
                    mb.Line(new(0.035f, -0.022f), new(0.035f, 0.022f), 0.012f, white);
                    int domes = extra ? 4 : 3;
                    for (int d = 0; d < domes; d++)
                    {
                        float x = -0.08f + d * (0.25f / domes) + 0.02f;
                        mb.Circle(new(x, 0.042f), 0.02f, light, 12);
                        mb.Circle(new(x, -0.042f), 0.02f, light, 12);
                    }
                    Bridge(mb, -0.19f, -0.13f, 0.085f, white, funnel);
                    break;
                }
                case ShipClass.Bulker:
                {
                    HullShape(mb, -0.2f, 0.25f, 0.115f, 0.13f, 2.8f, deck);
                    // Крышки трюмов и палубные краны между ними.
                    int hatches = extra ? 6 : 5;
                    float x0 = -0.095f, span = 0.27f, w = span / hatches;
                    for (int h = 0; h < hatches; h++)
                    {
                        float x = x0 + h * w;
                        Box(mb, x + 0.006f, -0.07f, x + w - 0.008f, 0.07f, h % 2 == 0 ? c : light);
                        mb.Line(new(x + 0.006f, 0f), new(x + w - 0.008f, 0f), 0.006f, dark);
                        if (h > 0 && h < hatches - 1 && h % 2 == 1)
                            mb.Circle(new(x + w - 0.001f, 0.085f), 0.012f, white, 8);
                    }
                    Bridge(mb, -0.18f, -0.125f, 0.09f, white, funnel);
                    break;
                }
                case ShipClass.RoRo:
                {
                    HullShape(mb, -0.2f, 0.25f, 0.12f, 0.15f, 3.4f, dark);
                    // Высокий «коробчатый» борт автомобилевоза, рубка на носу.
                    RoundedBox(mb, -0.19f, -0.105f, 0.205f, 0.105f, 0.03f, c);
                    Box(mb, -0.17f, -0.012f, 0.16f, 0.012f, light);
                    Box(mb, 0.165f, -0.09f, 0.195f, 0.09f, white);
                    for (int i = 0; i < (extra ? 4 : 3); i++)
                        mb.Circle(new(-0.14f + i * 0.08f, 0.06f), 0.011f, light, 8);
                    Box(mb, -0.16f, -0.075f, -0.13f, -0.04f, funnel);
                    break;
                }
                case ShipClass.Gas:
                {
                    // Газовоз: сферические танки (по уровню — от двух до четырёх), рубка на корме.
                    float len = 0.02f * (Ship.Level - 1);
                    HullShape(mb, -0.2f - len, 0.26f + len, 0.105f, 0.1f, 2.0f, Color.Lerp(c, Palette.OceanDeep, 0.15f));
                    int tanks = 1 + Ship.HoldCount;
                    float x0 = -0.11f - len, span = 0.34f + 2 * len, w = span / tanks;
                    mb.Line(new(x0, 0f), new(x0 + span, 0f), 0.01f, white);
                    for (int t = 0; t < tanks; t++)
                    {
                        Vector2 at = new(x0 + w * (t + 0.5f), 0f);
                        mb.Circle(at, Mathf.Min(0.078f, w * 0.46f), light, 18);
                        mb.Circle(at + new Vector2(-0.012f, 0.014f), Mathf.Min(0.03f, w * 0.18f), white, 10);
                    }
                    Bridge(mb, -0.19f - len, -0.13f - len, 0.085f, white, funnel);
                    break;
                }
                case ShipClass.CarCarrier:
                {
                    // Автовоз: длинный «кирпич» с закруглённым носом; полосы палуб по уровню.
                    float len = 0.02f * (Ship.Level - 1);
                    HullShape(mb, -0.21f - len, 0.26f + len, 0.12f, 0.16f, 3.6f, dark);
                    RoundedBox(mb, -0.2f - len, -0.11f, 0.215f + len, 0.11f, 0.045f, c);
                    for (int i = 0; i < Ship.Level; i++)
                        Box(mb, -0.18f - len, -0.085f + i * 0.045f, 0.19f + len, -0.077f + i * 0.045f, light);
                    Box(mb, 0.17f + len, -0.095f, 0.2f + len, 0.095f, white);
                    Box(mb, -0.175f - len, -0.03f, -0.14f - len, 0.03f, funnel);
                    break;
                }
                case ShipClass.Cruise:
                {
                    // Круизный лайнер: белый корпус, ярусы палуб (по уровню), бассейн и труба в цвет компании.
                    float len = 0.02f * (Ship.Level - 1);
                    HullShape(mb, -0.2f - len, 0.26f + len, 0.11f, 0.1f, 2.2f, white);
                    for (int i = 0; i < Ship.Level + 1; i++)
                    {
                        float inset = 0.022f * i;
                        RoundedBox(mb, -0.18f - len + inset, -0.09f + inset * 0.6f, 0.17f + len - inset, 0.09f - inset * 0.6f, 0.03f,
                            i % 2 == 0 ? Color.Lerp(white, c, 0.15f) : white);
                    }
                    Box(mb, -0.03f, -0.025f, 0.03f, 0.025f, Palette.Hex(0x63B3ED));
                    mb.Circle(new(-0.12f - len, 0f), 0.03f, c, 14);
                    mb.Circle(new(-0.12f - len, 0f), 0.016f, funnel, 10);
                    break;
                }
                default:
                {
                    HullShape(mb, -0.2f, 0.25f, 0.105f, 0.08f, 2.0f, deck);
                    // Универсал: трюмы с грузовыми стрелами, надстройка ближе к корме.
                    int holds = extra ? 3 : 2;
                    float x0 = -0.06f, span = 0.21f, w = span / holds;
                    for (int h = 0; h < holds; h++)
                    {
                        float x = x0 + h * w;
                        Box(mb, x + 0.01f, -0.06f, x + w - 0.012f, 0.06f, h % 2 == 0 ? c : light);
                        Vector2 mast = new(x + 0.004f, 0f);
                        mb.Line(mast, new(x + w * 0.6f, 0.05f), 0.007f, white);
                        mb.Circle(mast, 0.012f, white, 8);
                    }
                    Bridge(mb, -0.165f, -0.1f, 0.085f, white, funnel);
                    break;
                }
            }
            mb.ToMesh(_hullMesh);
        }

        /// <summary>Корпус: транец с закруглёнными углами, цилиндрическая вставка и носовой обвод.</summary>
        static void HullShape(MeshBuilder mb, float aft, float fore, float beam, float bowStart, float bluntness, Color fill)
        {
            mb.Polygon(HullOutline(aft - 0.022f, fore + 0.03f, beam + 0.024f, bowStart, bluntness), Palette.OceanDeep);
            mb.Polygon(HullOutline(aft, fore, beam, bowStart, bluntness), fill);
        }

        static List<Vector2> HullOutline(float aft, float fore, float beam, float bowStart, float bluntness)
        {
            var side = new List<Vector2>
            {
                new(aft, beam * 0.72f), new(aft + 0.012f, beam * 0.93f), new(aft + 0.035f, beam),
            };
            const int n = 10;
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n;
                side.Add(new(bowStart + u * (fore - bowStart), beam * (1f - Mathf.Pow(u, bluntness))));
            }
            var pts = new List<Vector2>(side);
            for (int i = side.Count - 2; i >= 0; i--) pts.Add(new(side[i].x, -side[i].y));
            return pts;
        }

        static void Box(MeshBuilder mb, float x0, float y0, float x1, float y1, Color c) =>
            mb.Quad(new(x0, y0), new(x0, y1), new(x1, y1), new(x1, y0), c);

        static void RoundedBox(MeshBuilder mb, float x0, float y0, float x1, float y1, float r, Color c)
        {
            var pts = new List<Vector2>();
            void Corner(float cx, float cy, float a0)
            {
                for (int i = 0; i <= 4; i++)
                {
                    float a = (a0 + i * 22.5f) * Mathf.Deg2Rad;
                    pts.Add(new(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            }
            Corner(x1 - r, y1 - r, 0f);
            Corner(x0 + r, y1 - r, 90f);
            Corner(x0 + r, y0 + r, 180f);
            Corner(x1 - r, y0 + r, 270f);
            mb.Polygon(pts, c);
        }

        /// <summary>Надстройка с мостиком и трубой (цвет трубы показывает модернизацию двигателя).</summary>
        static void Bridge(MeshBuilder mb, float x0, float x1, float half, Color white, Color funnel)
        {
            Box(mb, x0, -half, x1, half, white);
            Box(mb, x1 - 0.012f, -half - 0.012f, x1, half + 0.012f, white);   // крылья мостика
            Box(mb, x0 + 0.008f, -0.022f, x0 + 0.03f, 0.022f, funnel);
        }

        // ───────────────────────── След ─────────────────────────

        // След остаётся на воде при поворотах и переходах через линию перемены дат.
        struct WakeSample { public Vector2 Center, Direction; public float Time, Strength; }
        readonly WakeSample[] _wake = new WakeSample[28];
        readonly MeshBuilder _wakeBuilder = new MeshBuilder();
        Mesh _wakeMesh;
        int _wakeHead, _wakeCount;
        float _nextWake;
        float _landingTime = float.NegativeInfinity, _landingRadius;
        Vector2 _landingPoint;
        const float WakeLife = 1.1f;

        void UpdateWake()
        {
            float now = Time.time;
            Vector2 shipPos = transform.localPosition;
            Vector2 dir = _hull.right;
            if (Moving && _speed > 0.05f && now >= _nextWake)
            {
                _wake[_wakeHead] = new WakeSample { Center = shipPos - dir * 0.3f, Direction = dir, Time = now, Strength = _speed };
                _wakeHead = (_wakeHead + 1) % _wake.Length;
                _wakeCount = Mathf.Min(_wakeCount + 1, _wake.Length);
                _nextWake = now + 0.04f;
            }
            float ripple = (now - _landingTime) / 0.6f;
            if (_wakeCount == 0 && ripple >= 1f && !Moving && _wakeMesh.vertexCount == 0) return;
            _wakeBuilder.Clear();
            for (int i = 0; i < _wakeCount; i++)
            {
                var sample = _wake[(_wakeHead - 1 - i + _wake.Length) % _wake.Length];
                float age = (now - sample.Time) / WakeLife;
                if (age >= 1f) { _wakeCount = i; break; }
                Vector2 p = MapView.NearX(sample.Center, shipPos.x) - shipPos;
                Vector2 side = new Vector2(-sample.Direction.y, sample.Direction.x) * (0.06f + age * 0.22f);
                Vector2 tail = p - sample.Direction * (0.06f + age * 0.1f);
                float fade = (1f - age) * (1f - age) * sample.Strength;
                Color foam = Palette.WithA(Palette.Nsr, 0.45f * fade);
                _wakeBuilder.Line(p, tail + side, 0.026f, foam);
                _wakeBuilder.Line(p, tail - side, 0.026f, foam);
                _wakeBuilder.Line(p, tail, 0.04f * (1f - age), Palette.WithA(Palette.Text, 0.16f * fade));
            }
            // Носовой бурун: белые «усы» у форштевня, сильнее на ходу.
            if (Moving && _speed > 0.05f)
            {
                Vector2 bow = dir * 0.4f, side = new Vector2(-dir.y, dir.x);
                float wobble = 1f + Mathf.Sin(now * 13f) * 0.12f;
                Color foam = Palette.WithA(Palette.Text, 0.42f * _speed);
                _wakeBuilder.Line(bow, bow - dir * 0.14f + side * 0.1f * wobble, 0.022f, foam);
                _wakeBuilder.Line(bow, bow - dir * 0.14f - side * 0.1f * wobble, 0.022f, foam);
            }
            if (ripple < 1f)
            {
                Vector2 center = MapView.NearX(_landingPoint, shipPos.x) - shipPos;
                float k = 1f - (1f - ripple) * (1f - ripple);
                Color ring = Palette.WithA(Palette.Nsr, 0.6f * (1f - ripple));
                _wakeBuilder.Ring(center, Mathf.Lerp(0.12f, _landingRadius, k), 0.03f, ring, 32);
                _wakeBuilder.Ring(center, Mathf.Lerp(0.06f, _landingRadius * 0.6f, k), 0.022f, Palette.WithA(ring, ring.a * 0.6f), 28);
            }
            _wakeBuilder.ToMesh(_wakeMesh);
        }

        void OnDestroy()
        {
            Destroy(_wakeMesh);
            Destroy(_hullMesh);
            Destroy(_ringMesh);
            Destroy(_shadowMesh);
        }

        public void Snap(Vector2 pos)
        {
            transform.localPosition = pos + _offset;
            gameObject.SetActive(!Ship.Sunk);
        }

        void LateUpdate()
        {
            if (_hull == null) return;
            if (ModelKey() != _modelKey) RebuildModel();

            // Покачивание на волне: рыскание по курсу, крен (сужение палубы) и лёгкий килевой «вдох».
            float t = Time.time + _phase;
            float calm = Moving ? 0.6f : 1f;
            float yaw = (Mathf.Sin(t * 0.9f) * 2.2f + Mathf.Sin(t * 1.7f + 1.3f) * 0.9f) * calm;
            float roll = Mathf.Sin(t * 1.25f) * 0.05f * calm + Mathf.Clamp(Mathf.Abs(_turnRate) / 900f, 0f, 0.1f);
            float pitch = Mathf.Sin(t * 1.6f + 0.7f) * 0.025f;
            const float size = 1.5f;
            _hull.localRotation = Quaternion.Euler(0f, 0f, _heading + yaw);
            _hull.localScale = new Vector3(size * (1f + pitch), size * (1f - roll), 1f);
            _hull.localPosition = (Vector2)_hull.right * (Mathf.Sin(t * 0.8f) * 0.012f * calm);
            _shadow.localRotation = _hull.localRotation;
            _shadow.localPosition = new Vector3(0.035f, -0.045f, 0f);
            _shadow.localScale = new Vector3(0.36f, 0.16f * (1f - roll), 1f);
            if (_selRing.gameObject.activeSelf)
                _selRing.transform.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 4f) * 0.08f);

            UpdateWake();
            var p = transform.localPosition;
            var w = MapView.NearCam(p);
            if (w.x != p.x) transform.localPosition = new Vector3(w.x, p.y, p.z);
        }

        // ───────────────────────── Ход ─────────────────────────

        /// <summary>
        /// Провести фишку по узлам пути одним плавным ходом: углы скруглены, судно разгоняется,
        /// идёт ровно и сбавляет ход у цели (с учётом перехода через 180°).
        /// onStep(осталось шагов) — в начале, при проходе каждого узла и 0 в конце: счётчик над фишкой и звук шага.
        /// </summary>
        public IEnumerator MoveAlong(MapView map, IList<int> path, float secondsPerStep, System.Action<int> onStep = null)
        {
            int steps = path.Count - 1;
            if (steps <= 0) { onStep?.Invoke(0); yield break; }
            Moving = true;
            var nodes = new List<Vector2>(path.Count) { transform.localPosition };
            for (int i = 1; i < path.Count; i++) nodes.Add(MapView.NearX(map.NodePos(path[i]), nodes[i - 1].x));
            var pts = new List<Vector2>();
            var nodeAt = new int[path.Count];
            BuildCourse(nodes, pts, nodeAt);
            var cum = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            float total = cum[pts.Count - 1];

            float duration = secondsPerStep * steps;
            const float accel = 0.16f, decel = 0.22f;
            float vMax = 1f / (1f - accel * 0.5f - decel * 0.5f);
            int next = 1, seg = 0;
            onStep?.Invoke(steps);
            for (float elapsed = 0f; elapsed < duration && total > 1e-4f; )
            {
                elapsed += Time.deltaTime;
                float p = Mathf.Clamp01(elapsed / duration);
                float s = Travel(p, accel, decel, vMax) * total;
                while (next < steps && s >= cum[nodeAt[next]]) onStep?.Invoke(steps - next++);
                Vector2 pos = Sample(pts, cum, s, ref seg);
                int look = seg;
                Vector2 ahead = Sample(pts, cum, Mathf.Min(total, s + 0.18f), ref look);
                Vector2 dir = ahead - pos;
                if (dir.sqrMagnitude < 1e-6f) dir = pos - pts[Mathf.Max(0, seg)];
                if (dir.sqrMagnitude > 1e-6f)
                {
                    float bearing = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    float before = _heading;
                    _heading = Mathf.LerpAngle(_heading, bearing, 1f - Mathf.Exp(-Time.deltaTime * 7f));
                    _turnRate = Mathf.DeltaAngle(before, _heading) / Mathf.Max(Time.deltaTime, 1e-4f);
                }
                _speed = Velocity(p, accel, decel, vMax) / vMax;
                transform.localPosition = MapView.NearCam(pos);
                yield return null;
            }
            while (next < steps) onStep?.Invoke(steps - next++);
            transform.localPosition = MapView.NearCam(nodes[steps]);
            _speed = 0f;
            _turnRate = 0f;
            _landingPoint = nodes[steps];
            _landingTime = Time.time;
            _landingRadius = 0.6f;
            Moving = false;
            onStep?.Invoke(0);
        }

        /// <summary>Ломаная по узлам со скруглёнными углами (квадратичная кривая Безье в каждом повороте).</summary>
        static void BuildCourse(List<Vector2> nodes, List<Vector2> pts, int[] nodeAt)
        {
            int last = nodes.Count - 1;
            pts.Add(nodes[0]);
            nodeAt[0] = 0;
            for (int k = 1; k < last; k++)
            {
                Vector2 a = nodes[k - 1], p = nodes[k], b = nodes[k + 1];
                float r = Mathf.Min(Vector2.Distance(a, p), Vector2.Distance(p, b)) * 0.45f;
                Vector2 entry = p + (a - p).normalized * r, exit = p + (b - p).normalized * r;
                pts.Add(entry);
                const int n = 8;
                for (int i = 1; i <= n; i++)
                {
                    float t = i / (float)n, u = 1f - t;
                    pts.Add(u * u * entry + 2f * u * t * p + t * t * exit);
                    if (i == n / 2) nodeAt[k] = pts.Count - 1;
                }
            }
            pts.Add(nodes[last]);
            nodeAt[last] = pts.Count - 1;
        }

        static Vector2 Sample(List<Vector2> pts, float[] cum, float s, ref int seg)
        {
            int last = pts.Count - 1;
            while (seg < last - 1 && cum[seg + 1] < s) seg++;
            if (seg >= last) return pts[last];
            float len = cum[seg + 1] - cum[seg];
            float t = len > 1e-6f ? Mathf.Clamp01((s - cum[seg]) / len) : 1f;
            return Vector2.Lerp(pts[seg], pts[seg + 1], t);
        }

        /// <summary>Пройденная доля пути при трапециевидной скорости: разгон, ровный ход, торможение.</summary>
        static float Travel(float p, float a, float d, float v)
        {
            if (p < a) return v * p * p / (2f * a);
            if (p > 1f - d) { float q = 1f - p; return 1f - v * q * q / (2f * d); }
            return v * (p - a * 0.5f);
        }

        static float Velocity(float p, float a, float d, float v) =>
            p < a ? v * p / a : p > 1f - d ? v * (1f - p) / d : v;

        public void SetOffsetSlot(int slot)
        {
            float a = slot * 2.39996f; // «золотой угол» — фишки в одном узле не слипаются
            _offset = slot == 0 ? Vector2.zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.16f;
        }
    }
}
