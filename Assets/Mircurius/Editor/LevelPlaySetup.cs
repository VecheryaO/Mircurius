using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Mircurius.EditorTools
{
    /// <summary>
    /// Пакетная установка нативной части LevelPlay — то же, что делает Network Manager в редакторе
    /// (в пакетном режиме пакет Ads Mediation этот шаг пропускает): SDK LevelPlay, адаптер Unity Ads (AdMob убран в 1.3.6),
    /// External Dependency Manager. Запуск без -quit: метод сам закрывает редактор, когда всё скачано.
    /// Unity.exe -batchmode -projectPath &lt;проект&gt; -executeMethod Mircurius.EditorTools.LevelPlaySetup.InstallNative
    /// </summary>
    public static class LevelPlaySetup
    {
        static readonly string[] Adapters = { "UnityAds" };   // 1.3.6: сеть Google AdMob убрана

        public static void InstallNative()
        {
            Task task = null;
            try { task = Run(); }
            catch (Exception e) { Fail(e); return; }
            EditorApplication.update += Wait;
            void Wait()
            {
                if (!task.IsCompleted) return;
                EditorApplication.update -= Wait;
                if (task.IsFaulted) { Fail(task.Exception); return; }
                AssetDatabase.Refresh();
                Debug.Log("[Mircurius] LevelPlay native install done");
                EditorApplication.Exit(0);
            }
        }

        static void Fail(Exception e)
        {
            Debug.LogError("[Mircurius] LevelPlay native install failed: " + e);
            EditorApplication.Exit(1);
        }

        static async Task Run()
        {
            var asm = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Unity.LevelPlay.Editor");
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var servicesType = asm.GetType("Unity.Services.LevelPlay.Editor.EditorServices", true);
            var services = servicesType.GetProperty("Instance", any).GetValue(null);
            var nm = servicesType.GetProperty("LevelPlayNetworkManager", any).GetValue(services);
            var logger = servicesType.GetProperty("LevelPlayLogger", any).GetValue(services);
            var nmType = nm.GetType();

            // Версии SDK и адаптеров — с сервера LevelPlay (как в Network Manager).
            nmType.GetMethod("LoadVersionsFromJson", any).Invoke(nm, null);
            await (Task)nmType.GetMethod("GetVersionsWebRequest", any).Invoke(nm, null);
            nmType.GetMethod("LoadVersionsFromJson", any).Invoke(nm, null);

            var sdk = ((IEnumerable)nmType.GetMethod("CompatibleIronSourceSdkVersions", any).Invoke(nm, null)).Cast<object>().FirstOrDefault()
                      ?? throw new Exception("no compatible LevelPlay SDK version");
            Debug.Log("[Mircurius] Installing LevelPlay SDK " + Describe(sdk));
            await (Task)nmType.GetMethods(any).First(m => m.Name == "Install" && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType == sdk.GetType()).Invoke(nm, new[] { sdk });

            var adapters = (IDictionary)nmType.GetProperty("Adapters", any).GetValue(nm);
            foreach (var key in Adapters)
            {
                var adapter = adapters[key] ?? throw new Exception("adapter not found: " + key);
                var version = ((IEnumerable)nmType.GetMethod("CompatibleAdapterVersions", any).Invoke(nm, new[] { adapter }))
                    .Cast<object>().FirstOrDefault() ?? throw new Exception("no compatible version for " + key);
                Debug.Log($"[Mircurius] Installing adapter {key} {Describe(version)}");
                await (Task)nmType.GetMethods(any).First(m => m.Name == "Install" && m.GetParameters().Length == 2)
                    .Invoke(nm, new[] { adapter, version });
            }

            // External Dependency Manager — разрешает Gradle-зависимости SDK и адаптеров при сборке.
            string edm = (string)nmType.GetProperty("ExternalDependencyManagerVersion", any).GetValue(nm);
            string id = string.IsNullOrEmpty(edm) ? "com.unity.external-dependency-manager" : "com.unity.external-dependency-manager@" + edm;
            var req = Client.Add(id);
            while (!req.IsCompleted) await Task.Yield();
            if (req.Status != StatusCode.Success) throw new Exception("EDM install failed: " + req.Error?.message);
            Debug.Log("[Mircurius] Package added: " + req.Result.packageId);
        }

        static string Describe(object v)
        {
            var p = v.GetType().GetProperty("Version", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return p != null ? p.GetValue(v)?.ToString() : v.ToString();
        }
    }
}
