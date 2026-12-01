using Mircurius.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mircurius.EditorTools
{
    /// <summary>Собирает главную сцену игры: камера, пост-обработка (свечение), контроллер партии.</summary>
    public static class MircuriusSetup
    {
        const string ScenePath = "Assets/Mircurius/Scenes/Main.unity";
        const string ProfilePath = "Assets/Mircurius/Settings/MapVolume.asset";

        [MenuItem("Mircurius/Собрать главную сцену")]
        public static void BuildScene()
        {
            System.IO.Directory.CreateDirectory("Assets/Mircurius/Scenes");
            System.IO.Directory.CreateDirectory("Assets/Mircurius/Settings");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Камера
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 8.5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.OceanDeep;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            camGo.transform.position = new Vector3(4f, 1.5f, -10f);
            camGo.AddComponent<AudioListener>();
            var data = camGo.GetComponent<UniversalAdditionalCameraData>() ?? camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            camGo.AddComponent<MapCamera>();

            // Пост-обработка: мягкое свечение маршрутов и портов
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            var bloom = profile.TryGet<Bloom>(out var b) ? b : profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.65f);
            var tone = profile.TryGet<Tonemapping>(out var t) ? t : profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var vig = profile.TryGet<Vignette>(out var v) ? v : profile.Add<Vignette>(true);
            vig.intensity.Override(0.28f);
            vig.smoothness.Override(0.5f);
            vig.color.Override(Palette.OceanDeep);
            foreach (var c in profile.components)
                if (!AssetDatabase.Contains(c)) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);

            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;

            // HDR нужен для свечения
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && !urp.supportsHDR)
            {
                urp.supportsHDR = true;
                EditorUtility.SetDirty(urp);
            }

            new GameObject("Game").AddComponent<GameController>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Mircurius] Сцена собрана: " + ScenePath);
        }
    }
}
