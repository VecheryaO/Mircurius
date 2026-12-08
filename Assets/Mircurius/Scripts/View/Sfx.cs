using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mircurius.View
{
    public enum SfxKind { Click, Dice, Coins, Bad, News, Horn, Take, Step, Land }

    /// <summary>
    /// Звук без ассетов: короткие эффекты и тихий «шум моря» синтезируются при запуске.
    /// Включение хранится в PlayerPrefs ("mircurius.sound").
    /// </summary>
    public sealed class Sfx : MonoBehaviour
    {
        const int Rate = 44100;
        static Sfx _inst;
        AudioSource _fx, _sea;
        readonly Dictionary<SfxKind, AudioClip> _clips = new Dictionary<SfxKind, AudioClip>();

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt("mircurius.sound", 1) == 1;
            set
            {
                PlayerPrefs.SetInt("mircurius.sound", value ? 1 : 0);
                PlayerPrefs.Save();
                if (_inst != null) _inst.ApplyEnabled();
            }
        }

        /// <summary>Громкость звуков и шума моря, 0..1 (ползунок в настройках).</summary>
        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat("mircurius.soundVolume", 1f));
            set
            {
                // Без PlayerPrefs.Save: ползунок меняет значение каждый кадр, сохраняет настройки по отпусканию.
                PlayerPrefs.SetFloat("mircurius.soundVolume", Mathf.Clamp01(value));
                if (_inst != null) _inst.ApplyVolume();
            }
        }

        void ApplyVolume()
        {
            if (_fx == null) return;
            float v = Volume;
            _fx.volume = 0.7f * v;
            _sea.volume = 0.13f * v;
        }

        public static void Init(GameObject host)
        {
            if (_inst != null) return;
            if (FindAnyObjectByType<AudioListener>() == null) host.AddComponent<AudioListener>();
            _inst = host.AddComponent<Sfx>();
            _inst.Build();
        }

        public static void Play(SfxKind kind, float volume = 1f)
        {
            if (_inst == null || !Enabled) return;
            if (_inst._clips.TryGetValue(kind, out var c)) _inst._fx.PlayOneShot(c, volume);
        }

        void Build()
        {
            _fx = gameObject.AddComponent<AudioSource>();
            _fx.playOnAwake = false;
            _fx.volume = 0.7f;
            _sea = gameObject.AddComponent<AudioSource>();
            _sea.loop = true;
            _sea.volume = 0.13f;
            _sea.clip = Make("sea", 8f, SeaSample);

            var rnd = new System.Random(7);
            _clips[SfxKind.Click] = Make("click", 0.05f, t => Tone(t, 1800, 0.05f) * 0.35f);
            _clips[SfxKind.Take] = Make("take", 0.16f, t => (Tone(t, 660, 0.16f) + Tone(t - 0.06f, 990, 0.1f)) * 0.35f);
            _clips[SfxKind.Dice] = Make("dice", 0.45f, t =>
            {
                // Несколько щелчков с затуханием — кубик катится по столу.
                float s = 0;
                for (int i = 0; i < 6; i++)
                {
                    float t0 = 0.035f + i * i * 0.011f;
                    float dt = t - t0;
                    if (dt >= 0 && dt < 0.03f) s += (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-dt * 160f) * (1f - i * 0.13f);
                }
                return s * 0.7f;
            });
            // Шаг фишки по карте: мягкий «бульк» (низкий тон со спадом частоты).
            _clips[SfxKind.Step] = Make("step", 0.12f, t =>
            {
                float f = 520f - 1800f * t;
                return Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 38f) * 0.32f;
            });
            // Кубик лёг на стол: глухой стук.
            _clips[SfxKind.Land] = Make("land", 0.14f, t =>
                (Mathf.Sin(2 * Mathf.PI * 140 * t) * 0.8f + (float)(rnd.NextDouble() * 2 - 1) * 0.25f) * Mathf.Exp(-t * 45f) * 0.5f);
            _clips[SfxKind.Coins] = Make("coins", 0.6f, t =>
                (Tone(t, 1568, 0.35f) + Tone(t - 0.09f, 2093, 0.4f) + Tone(t - 0.18f, 2637, 0.4f)) * 0.22f);
            _clips[SfxKind.Bad] = Make("bad", 0.55f, t => (Tone(t, 196, 0.55f) + Tone(t, 207, 0.55f)) * 0.3f);
            _clips[SfxKind.News] = Make("news", 0.5f, t => (Tone(t, 880, 0.25f) + Tone(t - 0.15f, 1175, 0.35f)) * 0.25f);
            _clips[SfxKind.Horn] = Make("horn", 0.9f, t =>
            {
                if (t > 0.85f) return 0;
                float env = Mathf.Min(1f, t * 20f) * Mathf.Min(1f, (0.85f - t) * 8f);
                float ph = 2 * Mathf.PI * 110 * t;
                return (Mathf.Sin(ph) * 0.6f + Mathf.Sin(ph * 2) * 0.25f + Mathf.Sin(ph * 3) * 0.12f) * env * 0.3f;
            });
            ApplyVolume();
            ApplyEnabled();
        }

        void ApplyEnabled()
        {
            if (_sea == null) return;
            if (Enabled && !_sea.isPlaying) _sea.Play();
            if (!Enabled && _sea.isPlaying) _sea.Stop();
        }

        /// <summary>Затухающий синус («колокольчик»).</summary>
        static float Tone(float t, float freq, float len)
        {
            if (t < 0 || t > len) return 0;
            float env = Mathf.Min(1f, t * 400f) * Mathf.Exp(-t * 6f / len);
            return Mathf.Sin(2 * Mathf.PI * freq * t) * env;
        }

        // Морской шум: отфильтрованный шум с медленными «волнами». Начало и конец совпадают — петля без щелчка.
        float _lp1, _lp2;
        uint _noise = 12345;
        float SeaSample(float t)
        {
            _noise = _noise * 1664525u + 1013904223u;
            float white = ((_noise >> 9) / 8388608f) - 1f;
            _lp1 += (white - _lp1) * 0.02f;
            _lp2 += (_lp1 - _lp2) * 0.05f;
            float swell = 0.55f + 0.45f * Mathf.Sin(2 * Mathf.PI * t / 4f) * Mathf.Sin(2 * Mathf.PI * t / 8f);
            return _lp2 * 6f * swell;
        }

        static AudioClip Make(string name, float seconds, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            // Мягкий край: 5 мс нарастания и затухания.
            int fade = Mathf.Min(n / 2, Rate / 200);
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; data[i] *= k; data[n - 1 - i] *= k; }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
