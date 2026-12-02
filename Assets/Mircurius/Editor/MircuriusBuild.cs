using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mircurius.EditorTools
{
    /// <summary>
    /// Сборки Android. APK — для установки на телефон и проверки, AAB — для Google Play.
    /// Подпись: если в Publishing Settings указан upload-ключ (keystore), Unity подпишет им;
    /// иначе сборка подписывается отладочным ключом — такой AAB Google Play не примет.
    /// </summary>
    public static class MircuriusBuild
    {
        public const string PackageName = "com.vecheryao.mircurius";
        public const string Version = "1.1.0";
        public const int VersionCode = 2;

        [MenuItem("Mircurius/Android/Настроить проект")]
        public static void ConfigureAndroid()
        {
            PlayerSettings.productName = "Mircurius";
            PlayerSettings.companyName = "VecheryaO";
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.031f, 0.102f, 0.149f);
            // Игра ничего не собирает: выключаем аналитику, отчёты о производительности и сбоях Unity
            // (так анкета Data safety в Google Play честно заполняется как «данные не собираются»).
            UnityEditor.Analytics.AnalyticsSettings.enabled = false;
            UnityEditor.Analytics.PerformanceReportingSettings.enabled = false;
            UnityEditor.CrashReporting.CrashReportingSettings.enabled = false;
            PlayerSettings.enableCrashReportAPI = false;
            PlayerSettings.Android.forceInternetPermission = false;
            // Таблица символов нативного кода внутри AAB: Google Play сам расшифрует стеки сбоев и ANR
            // (без этого Play Console предупреждает «App Bundle содержит нативный код…»).
            UnityEditor.Android.UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.SymbolTable;
            UnityEditor.Android.UserBuildSettings.DebugSymbols.format = Unity.Android.Types.DebugSymbolFormat.IncludeInBundle;
            SetIcons();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Mircurius] Android configured: {PackageName} v{Version} ({VersionCode})");
        }

        /// <summary>Иконка приложения (сгенерирована FLUX 2): обычная, круглая и адаптивная (фон + передний слой).</summary>
        static void SetIcons()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Mircurius/Art/AppIcon.png");
            var bg = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Mircurius/Art/AppIconBackground.png");
            if (icon == null) { Debug.LogWarning("[Mircurius] App icon not found"); return; }
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

            // В Unity 6.6 на Android остались только адаптивные иконки: слой фона + передний слой.
            var kind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            foreach (var pi in icons) pi.SetTextures(bg != null ? bg : icon, icon);
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }

        [MenuItem("Mircurius/Android/Собрать APK (тест)")]
        public static string BuildApk() => Build(false);

        [MenuItem("Mircurius/Android/Собрать AAB (Google Play)")]
        public static string BuildAab() => Build(true);

        /// <summary>Пакетная сборка (unity run … -executeMethod): AAB для Google Play и APK для телефона.</summary>
        public static void BuildAllBatch()
        {
            string a = BuildAab();
            string b = BuildApk();
            Debug.Log("[Mircurius] Batch: " + a + " || " + b);
            if (!a.StartsWith("Succeeded") || !b.StartsWith("Succeeded")) EditorApplication.Exit(1);
        }

        static string Build(bool aab)
        {
            ConfigureAndroid();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            EditorUserBuildSettings.buildAppBundle = aab;

            Directory.CreateDirectory("Builds/Android");
            string path = $"Builds/Android/Mircurius-{Version}-{VersionCode}.{(aab ? "aab" : "apk")}";
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Mircurius/Scenes/Main.unity" },
                locationPathName = path,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            // Пакет тестов при сборке кладёт служебный файл в Assets/Resources — убираем, чтобы не копился.
            foreach (var junk in new[] { "Assets/Resources/PerformanceTestRunInfo.json", "Assets/Resources/PerformanceTestRunSettings.json" })
                if (File.Exists(junk)) AssetDatabase.DeleteAsset(junk);
            // BuildSummary.totalSize — несжатый объём ресурсов, а не размер файла; показываем реальный размер.
            long bytes = File.Exists(path) ? new FileInfo(path).Length : 0;
            string msg = $"{s.result} {path} {bytes / (1024f * 1024f):0.0} MB in {s.totalTime.TotalMinutes:0.0} min, errors={s.totalErrors}, signed={(PlayerSettings.Android.useCustomKeystore ? "upload key" : "debug key")}";
            if (s.result == BuildResult.Succeeded) Debug.Log("[Mircurius] Build " + msg); else Debug.LogError("[Mircurius] Build " + msg);
            return msg;
        }
    }
}
