using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;

namespace Evaveo.MRKit.Editor
{
    public static partial class XpModules
    {
        /// <summary>
        /// Sorties autorisées d'une étape (première = proposée en premier, convention <c>ExitPolicy.Allow</c>) ;
        /// remplace la règle de l'étape, la retire si la liste est vide.
        /// </summary>
        public static string SetExitRule(ExperienceDefinition def, string stepId, IReadOnlyList<string> exitIds)
        {
            if (def == null) return "ERREUR fiche absente";
            if (string.IsNullOrEmpty(stepId)) return "ERREUR étape sans id";
            var ids = (exitIds ?? new string[0]).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            var so = new SerializedObject(def);
            var rules = so.FindProperty("m_ExitRules");
            var index = -1;
            for (var i = 0; i < rules.arraySize; i++)
                if (rules.GetArrayElementAtIndex(i).FindPropertyRelative("StepId").stringValue == stepId) index = i;
            if (ids.Count == 0)
            {
                if (index >= 0) DeleteAt(rules, index);
            }
            else
            {
                if (index < 0)
                {
                    index = rules.arraySize;
                    rules.arraySize++;
                    rules.GetArrayElementAtIndex(index).FindPropertyRelative("StepId").stringValue = stepId;
                }
                var array = rules.GetArrayElementAtIndex(index).FindPropertyRelative("ExitIds");
                array.arraySize = ids.Count;
                for (var i = 0; i < ids.Count; i++) array.GetArrayElementAtIndex(i).stringValue = ids[i];
            }
            Apply(so, def, $"Sorties de {stepId}");
            return ids.Count == 0 ? $"OK {stepId} : toutes les sorties" : $"OK {stepId} : {string.Join(", ", ids)}";
        }

        /// <summary>Met à niveau les réglages enregistrés par une version plus ancienne des modules.</summary>
        public static string Upgrade(ExperienceDefinition def)
        {
            if (def == null) return "ERREUR fiche absente";
            Undo.RecordObject(def, "Migrer les réglages des modules");
            var n = def.UpgradeModules();
            Save(def);
            return $"OK {n} module{(n > 1 ? "s" : "")} migré{(n > 1 ? "s" : "")}";
        }
    }
}
