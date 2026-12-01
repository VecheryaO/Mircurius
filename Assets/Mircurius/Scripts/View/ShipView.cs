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

        public void Snap(Vector2 pos)
        {
            transform.localPosition = pos + _offset;
            gameObject.SetActive(!Ship.Sunk);
        }

        void Update()
        {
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

        /// <summary>Плавно провести фишку по узлам пути (с учётом перехода через 180°).</summary>
        public IEnumerator MoveAlong(MapView map, Game game, IList<int> path, float secondsPerStep)
        {
            Moving = true;
            for (int i = 0; i + 1 < path.Count; i++)
            {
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
        }

        public void SetOffsetSlot(int slot)
        {
            float a = slot * 2.39996f;
            _offset = slot == 0 ? Vector2.zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.16f;
        }
    }
}
