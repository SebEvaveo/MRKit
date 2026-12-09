using System;
using System.Linq;
using System.Reflection;
using Evaveo.MRKit.Core;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Ce que la fenêtre montre selon les modules actifs de la fiche.</summary>
    internal static class ModuleGate
    {
        /// <summary>
        /// Module présent et activé. Vrai sans fiche, et vrai pour un id sans descripteur au catalogue (transition :
        /// un module pas encore créé, ex. Studio.RemoteBuild avant le plan 5, ne cache rien).
        /// </summary>
        public static bool IsOn(ExperienceDefinition def, string moduleId)
        {
            if (def == null || XpModules.Find(moduleId) == null) return true;
            return def.Modules.Any(m => m != null && m.ModuleId == moduleId && m.Enabled);
        }

        /// <summary>Onglet sans <see cref="XpTabForModuleAttribute"/>, ou dont le module est actif.</summary>
        public static bool TabVisible(Type tabType, ExperienceDefinition def)
        {
            var attribute = tabType?.GetCustomAttribute<XpTabForModuleAttribute>();
            return attribute == null || attribute.AlwaysVisible || IsOn(def, attribute.ModuleId);
        }
    }
}
