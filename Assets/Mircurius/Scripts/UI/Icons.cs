using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mircurius.UI
{
    /// <summary>
    /// Простые значки, нарисованные кодом (белые с альфой, цвет задаёт стиль): звезда, стрелки, шторм, лёд,
    /// пираты, терминал, карта. Системные шрифты телефона не везде содержат ★ ▲ ▼, поэтому не символы, а картинки.
    /// </summary>
    public static class Icons
    {
        const int Size = 64;
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Cache.Clear();

        public static Texture2D Star => Get("star", (x, y) => InPoly(x, y, StarPoly));
        public static Texture2D Up => Get("up", (x, y) => InPoly(x, y, new[] { new Vector2(0.5f, 0.12f), new Vector2(0.9f, 0.82f), new Vector2(0.1f, 0.82f) }));
        public static Texture2D Down => Get("down", (x, y) => InPoly(x, y, new[] { new Vector2(0.1f, 0.18f), new Vector2(0.9f, 0.18f), new Vector2(0.5f, 0.88f) }));
        public static Texture2D Right => Get("right", (x, y) => InPoly(x, y, new[] { new Vector2(0.15f, 0.1f), new Vector2(0.88f, 0.5f), new Vector2(0.15f, 0.9f) }));
        public static Texture2D Left => Get("left", (x, y) => InPoly(x, y, new[] { new Vector2(0.85f, 0.1f), new Vector2(0.85f, 0.9f), new Vector2(0.12f, 0.5f) }));
        public static Texture2D Dot => Get("dot", (x, y) => Dist(x, y, 0.5f, 0.5f) < 0.3f);

        /// <summary>Шторм: два разомкнутых кольца-«вихря».</summary>
        public static Texture2D Storm => Get("storm", (x, y) =>
        {
            float dx = x - 0.5f, dy = y - 0.5f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            bool outer = r > 0.33f && r < 0.45f && !(a > 20 && a < 80);
            bool inner = r > 0.13f && r < 0.24f && !(a > -160 && a < -100);
            return outer || inner;
        });

        /// <summary>Лёд: снежинка из трёх отрезков.</summary>
        public static Texture2D Ice => Get("ice", (x, y) =>
        {
            for (int i = 0; i < 3; i++)
            {
                float ang = i * Mathf.PI / 3f;
                var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 0.42f;
                if (SegDist(x, y, 0.5f - d.x, 0.5f - d.y, 0.5f + d.x, 0.5f + d.y) < 0.055f) return true;
            }
            return false;
        });

        /// <summary>Пираты: скрещённые сабли в кольце.</summary>
        public static Texture2D Pirates => Get("pirates", (x, y) =>
            SegDist(x, y, 0.25f, 0.25f, 0.75f, 0.75f) < 0.06f || SegDist(x, y, 0.75f, 0.25f, 0.25f, 0.75f) < 0.06f ||
            Mathf.Abs(Dist(x, y, 0.5f, 0.5f) - 0.43f) < 0.05f);

        /// <summary>Терминал: портовый кран.</summary>
        public static Texture2D Terminal => Get("terminal", (x, y) =>
            SegDist(x, y, 0.3f, 0.9f, 0.3f, 0.15f) < 0.06f ||       // мачта
            SegDist(x, y, 0.15f, 0.2f, 0.88f, 0.2f) < 0.05f ||      // стрела
            SegDist(x, y, 0.75f, 0.2f, 0.75f, 0.5f) < 0.025f ||     // трос
            (x > 0.62f && x < 0.88f && y > 0.5f && y < 0.66f) ||    // контейнер
            (x > 0.12f && x < 0.5f && y > 0.84f && y < 0.94f));     // основание

        /// <summary>Карта: прямоугольник со скруглением и звездой.</summary>
        public static Texture2D Card => Get("card", (x, y) =>
        {
            bool frame = x > 0.18f && x < 0.82f && y > 0.08f && y < 0.92f;
            bool hole = x > 0.26f && x < 0.74f && y > 0.16f && y < 0.84f;
            return (frame && !hole) || InPoly((x - 0.5f) * 1.8f + 0.5f, (y - 0.5f) * 1.8f + 0.5f, StarPoly);
        });

        /// <summary>Прицел: кольцо, точка в центре и четыре риски — «показать моё судно».</summary>
        public static Texture2D Target => Get("target", (x, y) =>
        {
            float r = Dist(x, y, 0.5f, 0.5f);
            bool ring = Mathf.Abs(r - 0.3f) < 0.05f, dot = r < 0.09f;
            bool ticks = (Mathf.Abs(x - 0.5f) < 0.045f && (y < 0.2f || y > 0.8f) && (y > 0.04f && y < 0.96f))
                      || (Mathf.Abs(y - 0.5f) < 0.045f && (x < 0.2f || x > 0.8f) && (x > 0.04f && x < 0.96f));
            return ring || dot || ticks;
        });

        /// <summary>Крестик «закрыть окно».</summary>
        public static Texture2D Close => Get("close", (x, y) =>
            SegDist(x, y, 0.24f, 0.24f, 0.76f, 0.76f) < 0.07f || SegDist(x, y, 0.76f, 0.24f, 0.24f, 0.76f) < 0.07f);

        /// <summary>Галочка «включено».</summary>
        public static Texture2D Check => Get("check", (x, y) =>
            SegDist(x, y, 0.2f, 0.52f, 0.42f, 0.74f) < 0.08f || SegDist(x, y, 0.42f, 0.74f, 0.82f, 0.28f) < 0.08f);

        /// <summary>Уголок «назад» (‹).</summary>
        public static Texture2D Back => Get("back", (x, y) =>
            SegDist(x, y, 0.62f, 0.2f, 0.34f, 0.5f) < 0.07f || SegDist(x, y, 0.34f, 0.5f, 0.62f, 0.8f) < 0.07f);

        public static Texture2D For(Core.HazardKind k) => k == Core.HazardKind.Storm ? Storm : k == Core.HazardKind.Ice ? Ice : Pirates;

        static readonly Vector2[] StarPoly = MakeStar();

        static Vector2[] MakeStar()
        {
            var p = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float r = i % 2 == 0 ? 0.47f : 0.2f;
                float a = -Mathf.PI / 2 + i * Mathf.PI / 5;
                p[i] = new Vector2(0.5f + r * Mathf.Cos(a), 0.53f + r * Mathf.Sin(a));
            }
            return p;
        }

        static Texture2D Get(string key, Func<float, float, bool> inside)
        {
            if (Cache.TryGetValue(key, out var t) && t != null) return t;
            t = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Icon " + key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // 4 подвыборки на пиксель — сглаженные края. y сверху вниз, как в макете.
                    int hit = 0;
                    for (int s = 0; s < 4; s++)
                    {
                        float fx = (x + 0.25f + 0.5f * (s % 2)) / Size, fy = (y + 0.25f + 0.5f * (s / 2)) / Size;
                        if (inside(fx, fy)) hit++;
                    }
                    px[(Size - 1 - y) * Size + x] = new Color32(255, 255, 255, (byte)(hit * 255 / 4));
                }
            t.SetPixels32(px);
            t.Apply();
            Cache[key] = t;
            return t;
        }

        static float Dist(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

        static float SegDist(float x, float y, float ax, float ay, float bx, float by)
        {
            var p = new Vector2(x, y); var a = new Vector2(ax, ay); var b = new Vector2(bx, by);
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static bool InPoly(float x, float y, Vector2[] poly)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > y) != (poly[j].y > y) &&
                    x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }
    }
}
