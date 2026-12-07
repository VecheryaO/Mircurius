using System.Collections;
using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;

namespace Mircurius.View
{
    /// <summary>Фишка-судно: силуэт корпуса в цвете компании, кильватерный след, покачивание.</summary>
    public sealed class ShipView : MonoBehaviour
    {
        public Ship Ship { get; private set; }
        public bool Moving { get; private set; }

        Transform _hull;
        MeshFilter _selRing;
        Vector2 _offset;
        float _phase;
        Transform _shadow;
        float _lift;
        Mesh _hullMesh, _ringMesh, _shadowMesh;

        public static ShipView Create(Transform parent, Ship ship, Color color, Material glow, int slot)
        {
            var go = new GameObject($"Ship {ship.Name}");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<ShipView>();
            v.Ship = ship;
            v._phase = Random.value * 10f;
            float a = slot * 2.39996f; // «золотой угол» — фишки в одном узле не слипаются
            v._offset = slot == 0 ? Vector2.zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.16f;

            var hull = new GameObject("Hull");
            hull.transform.SetParent(go.transform, false);
            v._hull = hull.transform;
            var mb = new MeshBuilder();
            // Корпус-«стрелка»: нос вправо (+X). Тёмная обводка + цветная заливка + светлая надстройка.
            var outline = new List<Vector2> { new(0.26f, 0), new(0.1f, 0.12f), new(-0.2f, 0.12f), new(-0.2f, -0.12f), new(0.1f, -0.12f) };
            var body = new List<Vector2> { new(0.21f, 0), new(0.08f, 0.085f), new(-0.16f, 0.085f), new(-0.16f, -0.085f), new(0.08f, -0.085f) };
            mb.Polygon(outline, Palette.OceanDeep);
            mb.Polygon(body, Color.Lerp(color, Palette.Panel, 0.44f));
            // Контейнеры стоят попарно вдоль палубы, белая рубка отмечает корму.
            for (int bay = 0; bay < 3; bay++)
            {
                float x = -0.066f + bay * 0.055f;
                mb.Quad(new(x, 0.009f), new(x, 0.059f), new(x + 0.043f, 0.059f), new(x + 0.043f, 0.009f), color);
                mb.Quad(new(x, -0.058f), new(x, -0.009f), new(x + 0.043f, -0.009f), new(x + 0.043f, -0.058f),
                    Color.Lerp(color, Palette.Text, 0.28f));
            }
            mb.Quad(new(-0.144f, -0.069f), new(-0.144f, 0.069f), new(-0.085f, 0.069f), new(-0.085f, -0.069f), Palette.Text);
            mb.Line(new(-0.10f, -0.045f), new(-0.10f, 0.045f), 0.012f, Palette.Panel);
            mb.Line(new(0.101f, 0f), new(0.166f, 0f), 0.015f, color);
            var mf = hull.AddComponent<MeshFilter>();
            mf.sharedMesh = v._hullMesh = mb.ToMesh();
            var mr = hull.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glow;
            mr.sortingOrder = 9;

            var ring = new GameObject("Selection");
            ring.transform.SetParent(go.transform, false);
            v._selRing = ring.AddComponent<MeshFilter>();
            var rr = ring.AddComponent<MeshRenderer>();
            rr.sharedMaterial = glow;
            rr.sortingOrder = 8;
            mb.Clear();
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

        // След остаётся на воде при поворотах и переходах через линию перемены дат.
        struct WakeSample { public Vector2 Center, Direction; public float Time; }
        readonly WakeSample[] _wake = new WakeSample[16];
        readonly MeshBuilder _wakeBuilder = new MeshBuilder();
        Mesh _wakeMesh;
        int _wakeHead, _wakeCount;
        float _nextWake;
        float _landingTime = float.NegativeInfinity, _landingRadius;
        Vector2 _landingPoint;
        const float WakeLife = 0.6f;

        void UpdateWake()
        {
            float now = Time.time;
            Vector2 shipPos = transform.localPosition;
            if (Moving && now >= _nextWake)
            {
                Vector2 dir = _hull.right;
                _wake[_wakeHead] = new WakeSample { Center = shipPos - dir * 0.26f, Direction = dir, Time = now };
                _wakeHead = (_wakeHead + 1) % _wake.Length;
                _wakeCount = Mathf.Min(_wakeCount + 1, _wake.Length);
                _nextWake = now + 0.045f;
            }
            float ripple = (now - _landingTime) / 0.42f;
            if (_wakeCount == 0 && ripple >= 1f && _wakeMesh.vertexCount == 0) return;
            _wakeBuilder.Clear();
            for (int i = 0; i < _wakeCount; i++)
            {
                var sample = _wake[(_wakeHead - 1 - i + _wake.Length) % _wake.Length];
                float age = (now - sample.Time) / WakeLife;
                if (age >= 1f) { _wakeCount = i; break; }
                Vector2 p = MapView.NearX(sample.Center, shipPos.x) - shipPos;
                Vector2 side = new Vector2(-sample.Direction.y, sample.Direction.x) * (0.07f + age * 0.18f);
                Vector2 tail = p - sample.Direction * (0.07f + age * 0.09f);
                Color foam = Palette.WithA(Palette.Nsr, 0.5f * (1f - age));
                _wakeBuilder.Line(p, tail + side, 0.03f, foam);
                _wakeBuilder.Line(p, tail - side, 0.03f, foam);
            }
            if (ripple < 1f)
            {
                Vector2 center = MapView.NearX(_landingPoint, shipPos.x) - shipPos;
                float radius = Mathf.Lerp(0.12f, _landingRadius, 1f - (1f - ripple) * (1f - ripple));
                _wakeBuilder.Ring(center, radius, 0.035f, Palette.WithA(Palette.Nsr, 0.7f * (1f - ripple)), 32);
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
            UpdateWake();
            if (_hull == null) return;
            // Лёгкое покачивание на волне.
            float t = Time.time + _phase;
            float scale = 1.5f + Mathf.Sin(t * 2.2f) * 0.045f;
            _hull.localScale = Vector3.one * (scale + _lift * 0.24f);
            _hull.localPosition = Vector3.up * (_lift * 0.19f);
            _shadow.localRotation = _hull.localRotation;
            _shadow.localPosition = new Vector3(0.035f, -0.045f, 0f);
            _shadow.localScale = new Vector3(0.34f, 0.16f, 1f) * (1f - _lift * 0.23f);
            if (_selRing.gameObject.activeSelf)
                _selRing.transform.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 4f) * 0.08f);

            var p = transform.localPosition;
            var w = MapView.NearCam(p);
            if (w.x != p.x) transform.localPosition = new Vector3(w.x, p.y, p.z);
        }

        /// <summary>
        /// Плавно провести фишку по узлам пути (с учётом перехода через 180°).
        /// onStep(осталось шагов) — перед каждым шагом и 0 в конце: счётчик над фишкой и звук шага.
        /// </summary>
        public IEnumerator MoveAlong(MapView map, IList<int> path, float secondsPerStep, System.Action<int> onStep = null)
        {
            Moving = true;
            Vector2 start = transform.localPosition;
            for (int i = 1; i < path.Count; i++)
            {
                onStep?.Invoke(path.Count - i);
                Vector2 end = MapView.NearX(map.NodePos(path[i]), start.x);
                Vector2 dir = end - start;
                float heading = _hull.localEulerAngles.z;
                float bearing = dir.sqrMagnitude > 0.000001f ? Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg : heading;
                for (float elapsed = 0; elapsed < secondsPerStep; elapsed += Time.deltaTime)
                {
                    float t = elapsed / secondsPerStep;
                    float travel = Mathf.SmoothStep(0f, 1f, t / 0.88f);
                    _lift = 4f * travel * (1f - travel);
                    float turn = Mathf.SmoothStep(0f, 1f, t / 0.55f);
                    _hull.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(heading, bearing, turn));
                    transform.localPosition = MapView.NearCam(Vector2.Lerp(start, end, travel));
                    yield return null;
                }
                _lift = 0f;
                _hull.localRotation = Quaternion.Euler(0f, 0f, bearing);
                transform.localPosition = MapView.NearCam(end);
                _landingPoint = end;
                _landingTime = Time.time;
                _landingRadius = i == path.Count - 1 ? 0.56f : 0.34f;
                start = end;
            }
            Moving = false;
            onStep?.Invoke(0);
        }

        public void SetOffsetSlot(int slot)
        {
            float a = slot * 2.39996f;
            _offset = slot == 0 ? Vector2.zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.16f;
        }
    }
}
