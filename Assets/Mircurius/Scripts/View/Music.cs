using UnityEngine;

namespace Mircurius.View
{
    /// <summary>
    /// Фоновая музыка (Resources/Audio/Music): тема меню и четыре морских трека в партии по очереди,
    /// плавная смена. Если файлов нет — молчит.
    /// </summary>
    public sealed class Music : MonoBehaviour
    {
        const string Pref = "mircurius.music";
        const float Volume = 0.32f, FadeSeconds = 1.6f;

        static Music _inst;
        AudioSource _src;
        string[] _playlist = new string[0];
        int _next;
        float _fade = 1f, _fadeDir;
        string[] _pending;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Pref, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(Pref, value ? 1 : 0);
                PlayerPrefs.Save();
                if (_inst == null) return;
                if (value) _inst.StartNext(); else _inst._src.Stop();
            }
        }

        /// <summary>Громкость музыки, 0..1 (ползунок в настройках); умножается на базовую громкость.</summary>
        public static float Level
        {
            get { if (_level < 0) _level = Mathf.Clamp01(PlayerPrefs.GetFloat(LevelPref, 1f)); return _level; }
            set { _level = Mathf.Clamp01(value); PlayerPrefs.SetFloat(LevelPref, _level); }
        }
        const string LevelPref = "mircurius.musicVolume";
        static float _level = -1f;

        public static void Init(GameObject host)
        {
            if (_inst != null) return;
            _inst = host.AddComponent<Music>();
            _inst._src = host.AddComponent<AudioSource>();
            _inst._src.playOnAwake = false;
            _inst._src.loop = false;
            _inst._src.volume = 0;
        }

        public static void PlayMenu() => _inst?.Switch(new[] { "menu" });
        // sea3, sea4 — спокойный морской эмбиент между основными темами.
        public static void PlaySea() => _inst?.Switch(new[] { "sea1", "sea3", "sea2", "sea4" });

        void Switch(string[] list)
        {
            if (_playlist.Length > 0 && list[0] == _playlist[0]) return;   // уже играет этот список
            if (_src.isPlaying) { _pending = list; _fadeDir = -1; return; }
            _playlist = list; _next = 0;
            StartNext();
        }

        void StartNext()
        {
            if (!Enabled || _playlist.Length == 0) return;
            for (int tries = 0; tries < _playlist.Length; tries++)
            {
                var clip = Resources.Load<AudioClip>("Audio/Music/" + _playlist[_next % _playlist.Length]);
                _next++;
                if (clip == null) continue;
                _src.clip = clip;
                _src.Play();
                _fade = 0; _fadeDir = 1;
                return;
            }
        }

        void Update()
        {
            if (_fadeDir != 0)
            {
                _fade = Mathf.Clamp01(_fade + _fadeDir * Time.unscaledDeltaTime / FadeSeconds);
                if (_fadeDir < 0 && _fade <= 0)
                {
                    _src.Stop();
                    _fadeDir = 0;
                    if (_pending != null) { _playlist = _pending; _pending = null; _next = 0; StartNext(); }
                }
                else if (_fadeDir > 0 && _fade >= 1) _fadeDir = 0;
            }
            _src.volume = Volume * Level * _fade;
            // Трек кончился — следующий из списка (в партии треки чередуются).
            if (Enabled && !_src.isPlaying && _fadeDir == 0 && _playlist.Length > 0 && Application.isFocused) StartNext();
        }
    }
}
