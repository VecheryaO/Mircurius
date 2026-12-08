using System.Collections.Generic;
using Mircurius.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mircurius.View
{
    /// <summary>Камера карты: перетаскивание мышью, колесо — масштаб к курсору, WASD/стрелки, плавный перелёт к фишке.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class MapCamera : MonoBehaviour
    {
        public float MinSize = 1.6f, MaxSize = 9f;
        public float PanSpeed = 1.2f;

        Camera _cam;
        Vector3 _dragOriginWorld;
        bool _dragging;
        Vector2 _pressScreen;
        Vector3? _flyTarget;
        float? _flySize;

        public bool DraggedThisPress { get; private set; }
        public System.Func<bool> PointerOverUI;

        void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
        }

        /// <summary>
        /// Где на экране (0..1 от левого нижнего угла) должна оказаться цель перелёта.
        /// Интерфейс задаёт центр свободной от панелей области, чтобы судно не пряталось под панелью хода.
        /// </summary>
        public System.Func<Rect> FreeViewport;

        Rect Viewport => FreeViewport?.Invoke() ?? new Rect(0f, 0f, 1f, 1f);

        void StopFly() { _flyTarget = null; _flySize = null; }

        public void FrameRoutes(MapView map, IEnumerable<MapGraph.Move> routes, float minimumSize)
        {
            if (!TryBounds(map, routes, out var bounds)) return;
            Rect area = Viewport;
            // Запас по краям для корпуса, кольца прибытия и счётчика шагов.
            float needX = (bounds.extents.x + 0.60f) / (_cam.aspect * Mathf.Max(0.1f, area.width));
            float needY = (bounds.extents.y + 0.68f) / Mathf.Max(0.1f, area.height);
            FlyTo(bounds.center, Mathf.Clamp(Mathf.Max(needX, needY), Mathf.Max(MinSize, minimumSize), MaxZoom));
        }

        /// <summary>
        /// Автоматическое сопровождение хода (своего или соперника) по настройке «Камера во время хода»:
        /// «Не двигать» — ничего; «Держать в кадре» — только сдвиг, если путь выходит из видимой области;
        /// «Следить и приближать» — прежнее поведение с масштабом.
        /// </summary>
        public void AutoFrame(MapView map, IEnumerable<MapGraph.Move> routes, float minimumSize)
        {
            switch (ViewPrefs.Camera)
            {
                case CameraFollow.Zoom: FrameRoutes(map, routes, minimumSize); return;
                case CameraFollow.Pan:
                    if (TryBounds(map, routes, out var b)) KeepInView(b);
                    return;
            }
        }

        public void AutoFocus(Vector2 world)
        {
            switch (ViewPrefs.Camera)
            {
                case CameraFollow.Zoom: FlyTo(world); return;
                case CameraFollow.Pan: KeepInView(new Bounds(MapView.NearX(world, transform.position.x), Vector3.zero)); return;
            }
        }

        bool TryBounds(MapView map, IEnumerable<MapGraph.Move> routes, out Bounds bounds)
        {
            bounds = default;
            bool initialized = false;
            foreach (var route in routes)
            {
                float previousX = transform.position.x;
                foreach (int node in route.Path)
                {
                    Vector2 p = MapView.NearX(map.NodePos(node), previousX);
                    if (initialized) bounds.Encapsulate(p);
                    else { bounds = new Bounds(p, Vector3.zero); initialized = true; }
                    previousX = p.x;
                }
            }
            return initialized;
        }

        /// <summary>Сдвинуть камеру (без масштаба) ровно настолько, чтобы область попала в свободную часть экрана.</summary>
        void KeepInView(Bounds b)
        {
            Rect area = Viewport;
            float h = _flySize ?? _cam.orthographicSize, w = h * _cam.aspect;
            Vector3 pos = _flyTarget ?? transform.position;
            // Видимая свободная область в мировых координатах, с запасом под фишку и кольцо прибытия.
            float margin = Mathf.Min(0.6f, h * 0.15f);
            float left = pos.x - w + area.xMin * 2f * w + margin, right = pos.x - w + area.xMax * 2f * w - margin;
            float bottom = pos.y - h + area.yMin * 2f * h + margin, top = pos.y - h + area.yMax * 2f * h - margin;
            // Всё в кадре — камера стоит. Иначе область ставится в центр свободной части экрана
            // (сдвиг «до края» оставлял судно у самой кромки, особенно на телефоне).
            if (b.min.x >= left && b.max.x <= right && b.min.y >= bottom && b.max.y <= top) return;
            float dx = b.center.x - (left + right) * 0.5f, dy = b.center.y - (bottom + top) * 0.5f;
            _flyTarget = new Vector3(pos.x + dx, pos.y + dy, transform.position.z);
        }

        public void FlyTo(Vector2 world, float? size = null)
        {
            world = MapView.NearX(world, transform.position.x);
            float h = size ?? _cam.orthographicSize, w = h * _cam.aspect;
            Vector2 a = Viewport.center;
            // Сдвиг камеры так, чтобы точка оказалась в «якоре», а не в центре экрана.
            world -= new Vector2((a.x - 0.5f) * 2f * w, (a.y - 0.5f) * 2f * h);
            _flyTarget = new Vector3(world.x, world.y, transform.position.z);
            _flySize = size;
        }

        /// <summary>Самое дальнее отдаление: кадр не выше карты и не шире мира (иначе видна склейка копий).</summary>
        float MaxZoom => Mathf.Min(MaxSize, MapView.WorldRect.height * 0.5f + 0.4f, MapView.Period * 0.48f / Mathf.Max(0.5f, _cam.aspect));

        public Vector2 ScreenToWorld(Vector2 screen) => _cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_cam.transform.position.z));

        bool _pinching;
        float _pinchDist;
        Vector3 _pinchWorld;

        /// <summary>Касания: один палец — перетаскивание, два — щипок (масштаб) и сдвиг.</summary>
        bool HandleTouch(bool overUI)
        {
            var ts = Touchscreen.current;
            if (ts == null) return false;
            int active = 0;
            Vector2 p0 = default, p1 = default;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (active == 0) p0 = t.position.ReadValue(); else if (active == 1) p1 = t.position.ReadValue();
                active++;
            }
            if (active >= 2)
            {
                Vector2 mid = (p0 + p1) * 0.5f;
                float dist = Mathf.Max(1f, Vector2.Distance(p0, p1));
                if (!_pinching)
                {
                    _pinching = true;
                    _pinchDist = dist;
                    _pinchWorld = ScreenToWorld(mid);
                    _dragging = false;
                    DraggedThisPress = true;
                }
                else
                {
                    _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize * (_pinchDist / dist), MinSize, MaxZoom);
                    _pinchDist = dist;
                    // Точка под пальцами остаётся на месте.
                    transform.position += _pinchWorld - (Vector3)ScreenToWorld(mid);
                    StopFly(); _flySize = null;
                }
                return true;
            }
            _pinching = false;
            if (active == 0) return false; // без касаний камера продолжает сопровождение
            // Один палец — обычное перетаскивание через Pointer (ниже).
            return false;
        }

        void LateUpdate()
        {
            var kb = Keyboard.current;
            bool overUI = PointerOverUI != null && PointerOverUI();

            if (HandleTouch(overUI)) { Clamp(); return; }

            var pointer = Pointer.current;
            var mouse = pointer as Mouse;
            if (pointer != null && !(pointer is Mouse))
            {
                // Один палец (или перо): перетаскивание карты.
                Vector2 tp = pointer.position.ReadValue();
                if (pointer.press.wasPressedThisFrame && !overUI)
                {
                    _dragging = true;
                    DraggedThisPress = false;
                    _pressScreen = tp;
                    _dragOriginWorld = ScreenToWorld(tp);
                }
                if (!pointer.press.isPressed) _dragging = false;
                if (_dragging)
                {
                    // Порог побольше: палец дрожит сильнее мыши.
                    if ((tp - _pressScreen).sqrMagnitude > 400f) DraggedThisPress = true;
                    if (DraggedThisPress)
                    {
                        transform.position += _dragOriginWorld - (Vector3)ScreenToWorld(tp);
                        StopFly();
                    }
                }
            }

            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
                {
                    if (!overUI)
                    {
                        _dragging = true;
                        DraggedThisPress = false;
                        _pressScreen = mp;
                        _dragOriginWorld = ScreenToWorld(mp);
                    }
                }
                bool held = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
                if (!held) _dragging = false;
                if (_dragging)
                {
                    if ((mp - _pressScreen).sqrMagnitude > 64f) DraggedThisPress = true;
                    if (DraggedThisPress)
                    {
                        Vector3 now = ScreenToWorld(mp);
                        transform.position += _dragOriginWorld - now;
                        StopFly();
                    }
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (!overUI && Mathf.Abs(scroll) > 0.01f)
                {
                    Vector3 before = ScreenToWorld(mp);
                    _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize * (scroll > 0 ? 0.88f : 1.13f), MinSize, MaxZoom);
                    Vector3 after = ScreenToWorld(mp);
                    transform.position += before - after;
                    StopFly();
                }
            }

            if (kb != null)
            {
                Vector2 dir = Vector2.zero;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dir.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dir.x += 1;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) dir.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) dir.y -= 1;
                if (dir != Vector2.zero)
                {
                    transform.position += (Vector3)(dir * PanSpeed * _cam.orthographicSize * Time.unscaledDeltaTime);
                    StopFly();
                }
                if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame || kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame) StopFly();
                if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame) _cam.orthographicSize = Mathf.Max(MinSize, _cam.orthographicSize * 0.8f);
                if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame) _cam.orthographicSize = Mathf.Min(MaxZoom, _cam.orthographicSize * 1.25f);
            }

            if (_flyTarget.HasValue)
            {
                transform.position = Vector3.Lerp(transform.position, _flyTarget.Value, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
                if ((transform.position - _flyTarget.Value).sqrMagnitude < 0.0004f) _flyTarget = null;
            }
            if (_flySize.HasValue)
            {
                _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, _flySize.Value, 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime));
                if (Mathf.Abs(_cam.orthographicSize - _flySize.Value) < 0.01f) _flySize = null;
            }

            Clamp();
        }

        void Clamp()
        {
            if (_cam.orthographicSize > MaxZoom) _cam.orthographicSize = MaxZoom;
            var r = MapView.WorldRect;
            float h = _cam.orthographicSize;
            var p = transform.position;

            // По долготе мир замкнут: держим камеру в пределах одного «оборота» и сдвигаем всё, что от неё зависит.
            float shift = 0f;
            if (p.x > r.xMax) shift = -MapView.Period; else if (p.x < r.xMin) shift = MapView.Period;
            if (shift != 0f)
            {
                p.x += shift;
                _dragOriginWorld.x += shift;
                _pinchWorld.x += shift;
                if (_flyTarget.HasValue) _flyTarget = _flyTarget.Value + new Vector3(shift, 0, 0);
            }

            // По широте кадр не выходит за рамку карты (небольшой запас сверху — под верхнюю полосу интерфейса).
            float minY = r.yMin + h, maxY = r.yMax - h * 0.92f;
            p.y = minY > maxY ? r.center.y : Mathf.Clamp(p.y, minY, maxY);
            transform.position = p;
        }
    }
}