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
        Color _color;

        public static ShipView Create(Transform parent, Ship ship, Color color, Material glow, int slot)
        {
            var go = new GameObject($"Ship {ship.Name}");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<ShipView>();
            v.Ship = ship;
            v._color = color;
            v._glow = glow;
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
            mb.Polygon(body, color);
            mb.Quad(new(-0.13f, -0.045f), new(-0.13f, 0.045f), new(-0.05f, 0.045f), new(-0.05f, -0.045f), Palette.Text);
            var mf = hull.AddComponent<MeshFilter>();
            mf.sharedMesh = mb.ToMesh();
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
            v._selRing.sharedMesh = mb.ToMesh();
            ring.SetActive(false);
            return v;
        }

        public void SetSelected(bool on) => _selRing.gameObject.SetActive(on);

        // ── Пенный след за кормой во время хода ──
        sealed class Foam { public Transform T; public Mesh M; public float Age; }
        readonly List<Foam> _foam = new List<Foam>();
        readonly MeshBuilder _foamMb = new MeshBuilder();
        Material _glow;
        float _foamTimer;
        const float FoamLife = 0.9f;

        void UpdateFoam()
        {
            if (Moving && _hull != null)
            {
                _foamTimer -= Time.deltaTime;
                if (_foamTimer <= 0f)
                {
                    _foamTimer = 0.045f;
                    Vector2 back = -(Vector2)(_hull.localRotation * Vector3.right) * 0.24f;
                    SpawnFoam((Vector2)transform.localPosition + back);
                }
            }
            for (int i = _foam.Count - 1; i >= 0; i--)
            {
                var f = _foam[i];
                f.Age += Time.deltaTime;
                float k = f.Age / FoamLife;
                if (k >= 1f) { Destroy(f.T.gameObject); Destroy(f.M); _foam.RemoveAt(i); continue; }
                _foamMb.Clear();
                _foamMb.Circle(Vector2.zero, 0.05f + 0.09f * k, Palette.WithA(Palette.Text, 0.45f * (1f - k)), 12);
                _foamMb.ToMesh(f.M);
            }
        }

        void SpawnFoam(Vector2 pos)
        {
            if (_glow == null || transform.parent == null) return;
            var go = new GameObject("Foam");
            go.transform.SetParent(transform.parent, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0.01f);
            var f = new Foam { T = go.transform, M = new Mesh() };
            go.AddComponent<MeshFilter>().sharedMesh = f.M;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _glow;
            mr.sortingOrder = 7;
            _foam.Add(f);
        }

        void OnDestroy()
        {
            foreach (var f in _foam) { if (f.T != null) Destroy(f.T.gameObject); Destroy(f.M); }
            _foam.Clear();
        }

        public void Snap(Vector2 pos)
        {
            transform.localPosition = pos + _offset;
            gameObject.SetActive(!Ship.Sunk);
        }

        void Update()
        {
            UpdateFoam();
            if (_hull == null) return;
            // Лёгкое покачивание на волне.
            float t = Time.time + _phase;
            _hull.localScale = Vector3.one * (1.5f + Mathf.Sin(t * 2.2f) * 0.045f);
            if (_selRing.gameObject.activeSelf)
                _selRing.transform.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 4f) * 0.08f);
        }

        /// <summary>Карта бесшовная: держим фишку на той копии мира, что ближе к камере.</summary>
        void LateUpdate()
        {
            var p = transform.localPosition;
            var w = MapView.NearCam(p);
            if (w.x != p.x) transform.localPosition = new Vector3(w.x, p.y, p.z);
        }

        /// <summary>
        /// Плавно провести фишку по узлам пути (с учётом перехода через 180°).
        /// onStep(осталось шагов) — перед каждым шагом и 0 в конце: счётчик над фишкой и звук шага.
        /// </summary>
        public IEnumerator MoveAlong(MapView map, Game game, IList<int> path, float secondsPerStep, System.Action<int> onStep = null)
        {
            Moving = true;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                onStep?.Invoke(path.Count - 1 - i);
                var a = game.Map.Nodes[path[i]]; var b = game.Map.Nodes[path[i + 1]];
                float lonB = b.Lon;
                if (lonB - a.Lon > 180f) lonB -= 360f; else if (a.Lon - lonB > 180f) lonB += 360f;
                Vector2 p0 = MapView.ToWorld(a.Lon, a.Lat), p1 = MapView.ToWorld(lonB, b.Lat);
                Vector2 dir = p1 - p0;
                if (dir.sqrMagnitude > 1e-6f)
                    _hull.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

                for (float t = 0; t < 1f; t += Time.deltaTime / secondsPerStep)
                {
                    float e = t * t * (3f - 2f * t);
                    var p = Vector2.Lerp(p0, p1, e);
                    float halfW = 180f * MapView.Scale;
                    if (p.x > halfW) p.x -= 2 * halfW; else if (p.x < -halfW) p.x += 2 * halfW;
                    transform.localPosition = p + _offset * (1f - e) ;
                    yield return null;
                }
                transform.localPosition = MapView.ToWorld(b.Lon, b.Lat);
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
