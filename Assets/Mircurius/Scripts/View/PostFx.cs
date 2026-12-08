using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mircurius.View
{
    /// <summary>
    /// «Ночная вахта»: мягкое свечение (bloom) маршрутов, портов и судов — по арт-библии.
    /// Включается в меню («Свечение карты»); на слабых телефонах его можно выключить.
    /// </summary>
    public static class PostFx
    {
        const string Pref = "mircurius.glow";
        static Volume _volume;
        static Camera _camera;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Pref, 1) == 1;
            set { PlayerPrefs.SetInt(Pref, value ? 1 : 0); PlayerPrefs.Save(); Apply(); }
        }

        public static void Init(Camera cam)
        {
            _camera = cam;
            if (_volume == null)
            {
                var go = new GameObject("PostFx");
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(0.72f);
                bloom.intensity.Override(0.75f);
                bloom.scatter.Override(0.62f);
                bloom.highQualityFiltering.Override(false);
                _volume.profile = profile;
            }
            Apply();
        }

        /// <summary>Переприменить после смены стиля карты: на светлой бумаге свечение выключено.</summary>
        public static void Refresh() => Apply();

        static void Apply()
        {
            bool on = Enabled && !MapLook.Current.Light;
            if (_volume != null) _volume.enabled = on;
            if (_camera != null)
            {
                var data = _camera.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = on;
            }
        }
    }
}
