using System.Threading;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Mircurius.EditorTools
{
    /// <summary>
    /// Установка пакетов из Unity Registry в пакетном режиме:
    /// unity run &lt;проект&gt; -- -executeMethod Mircurius.EditorTools.PackageInstaller.AddLevelPlay
    /// </summary>
    public static class PackageInstaller
    {
        /// <summary>С 1.4.0 покупок нет: пакет Unity IAP (и разрешение BILLING) убирается из проекта.</summary>
        public static void RemovePurchasing()
        {
            var req = Client.Remove("com.unity.purchasing");
            while (!req.IsCompleted) Thread.Sleep(200);
            if (req.Status == StatusCode.Success) Debug.Log("[Mircurius] Package removed: com.unity.purchasing");
            else { Debug.LogError("[Mircurius] Package remove failed: " + req.Error?.message); EditorApplication.Exit(1); }
        }

        /// <summary>Ads Mediation (Unity LevelPlay): вся реклама бесплатной версии.</summary>
        public static void AddLevelPlay() => Add("com.unity.services.levelplay");

        /// <summary>Проверка компиляции в пакетном режиме: при ошибках скриптов Unity сюда не дойдёт.</summary>
        public static void CompileCheck() => Debug.Log("[Mircurius] Compile OK");

        static void Add(string id)
        {
            var req = Client.Add(id);
            while (!req.IsCompleted) Thread.Sleep(200);
            if (req.Status == StatusCode.Success)
                Debug.Log($"[Mircurius] Package added: {req.Result.packageId}");
            else
            {
                Debug.LogError($"[Mircurius] Package add failed: {id}: {req.Error?.message}");
                EditorApplication.Exit(1);
            }
        }
    }
}
