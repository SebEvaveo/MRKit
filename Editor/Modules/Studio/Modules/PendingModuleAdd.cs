using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Réglages des modules au niveau projet (<c>ProjectSettings/GodModeModules.asset</c>).</summary>
    [FilePath("ProjectSettings/GodModeModules.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class ModulesSettings : ScriptableSingleton<ModulesSettings>
    {
        [Tooltip("Délai au-delà duquel une installation de paquets en attente est abandonnée (secondes).")]
        [SerializeField] double m_TimeoutSeconds = 600;

        public double TimeoutSeconds => m_TimeoutSeconds;
    }

    /// <summary>
    /// Ajout d'un module en attente de ses paquets Unity. L'état vit en <see cref="SessionState"/> : il survit au
    /// rechargement de domaine provoqué par l'installation, pas à la fermeture de l'Editor (une opération d'une
    /// session morte ne reprend pas au hasard). Reprise une seule fois : la clé est effacée avant l'ajout.
    /// </summary>
    [InitializeOnLoad]
    internal static class PendingModuleAdd
    {
        internal const string Key = "GodMode.XpModules.Pending";

        [Serializable]
        sealed class State
        {
            public string xpId;
            public string moduleId;
            public string[] packages;
            public double startedAt;
            public bool attempted;
        }

        static PendingModuleAdd()
        {
            if (Active) Hook();
        }

        /// <summary>Message final d'une opération reprise (« OK … » ou « ERREUR … »).</summary>
        public static event Action<string> Finished;

        public static bool Active => Read() != null;

        /// <summary>« Fake.A pour TestXp : com.x@1.0 » ; vide sans opération.</summary>
        public static string Describe()
        {
            var s = Read();
            return s == null ? "" : $"{s.moduleId} pour {s.xpId} : {string.Join(", ", s.packages ?? Array.Empty<string>())}";
        }

        public static void Begin(string xpId, string moduleId, IReadOnlyList<string> packages)
        {
            Write(new State
            {
                xpId = xpId,
                moduleId = moduleId,
                packages = packages.ToArray(),
                startedAt = EditorApplication.timeSinceStartup,
            });
            Hook();
            var s = Read();
            s.attempted = true;
            Write(s);
            try { XpModules.Packages.Install(packages); }
            catch (Exception)
            {
                SessionState.EraseString(Key);   // pas d'opération fantôme jusqu'au délai
                throw;
            }
        }

        /// <summary>null tant qu'il faut attendre ; sinon le message final (aussi levé par <see cref="Finished"/>).</summary>
        public static string Resume(double nowSeconds)
        {
            var s = Read();
            if (s == null) return null;
            string result = null;
            var error = XpModules.Packages.LastError;
            if (error != null) result = $"ERREUR installation : {error}";
            else if (XpModules.Packages.Busy) { }
            else if (Arrived(s))
            {
                SessionState.EraseString(Key);
                var def = XpCatalog.Find(s.xpId);
                result = def == null ? $"ERREUR XP introuvable : {s.xpId}" : XpModules.Add(def, s.moduleId);
            }
            if (result == null && nowSeconds - s.startedAt > ModulesSettings.instance.TimeoutSeconds)
                result = $"ERREUR délai dépassé : {string.Join(", ", s.packages ?? Array.Empty<string>())}";
            if (result == null) return null;
            SessionState.EraseString(Key);
            Finished?.Invoke(result);
            return result;
        }

        /// <summary>Tous les paquets installés et les types de config du module et de ses requis résolus.</summary>
        static bool Arrived(State s)
        {
            foreach (var id in s.packages ?? Array.Empty<string>())
            {
                var at = id.IndexOf('@');
                if (!XpModules.Packages.IsInstalled(at < 0 ? id : id.Substring(0, at), at < 0 ? null : id.Substring(at + 1)))
                    return false;
            }
            var closure = XpModules.Closure(s.moduleId, out _);
            return closure == null || closure.All(d => ModuleCatalog.ConfigTypeOf(d) != null);
        }

        static void Hook()
        {
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
        }

        static void Update()
        {
            if (!Active)
            {
                EditorApplication.update -= Update;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            var result = Resume(EditorApplication.timeSinceStartup);
            if (result == null) return;
            EditorApplication.update -= Update;
            if (result.StartsWith("ERREUR")) Debug.LogWarning("[Modules] " + result);
            else Debug.Log("[Modules] " + result);
        }

        static State Read()
        {
            var json = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<State>(json); }
            catch (Exception) { return null; }
        }

        static void Write(State s) => SessionState.SetString(Key, JsonUtility.ToJson(s));
    }
}
