using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Réglage de debug (2026-12-08) : facteur d'échelle de tous les personnages de la maquette, déclaré dans le panneau
    /// de debug du Kit (<see cref="MRDebugTweaks"/>). Les personnages sont les enfants des groupes dont le nom commence
    /// par <see cref="m_GroupPrefix"/> (un groupe par époque, cachés compris). Facteur 1 = échelle posée dans le
    /// plateau ; rien n'est enregistré, le facteur repart de 1 à chaque lancement.
    /// </summary>
    public sealed class PersonnagesScaleTweak : MonoBehaviour
    {
        [SerializeField, Tooltip("Racine où chercher les groupes (vide = toute la scène).")]
        Transform m_Root;

        [SerializeField]
        string m_GroupPrefix = "Personnages_";

        [SerializeField]
        string m_Label = "Échelle des personnages";

        [SerializeField]
        Vector2 m_Range = new(0.25f, 3f);

        [SerializeField]
        float m_Step = 0.05f;

        readonly List<(Transform t, Vector3 scale)> m_People = new();
        MRDebugTweaks.Tweak m_Tweak;
        float m_Factor = 1f;

        void OnEnable()
        {
            Collect();
            m_Tweak = MRDebugTweaks.Add(m_Label, m_Range.x, m_Range.y, m_Step, () => m_Factor, Apply, "×0.00");
        }

        void OnDisable()
        {
            Apply(1f);
            MRDebugTweaks.Remove(m_Tweak);
            m_Tweak = null;
        }

        void Collect()
        {
            m_People.Clear();
            var all = m_Root != null ? m_Root.GetComponentsInChildren<Transform>(true) : FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var group in all)
            {
                if (!group.name.StartsWith(m_GroupPrefix, System.StringComparison.Ordinal)) continue;
                foreach (Transform person in group) m_People.Add((person, person.localScale));
            }
        }

        void Apply(float factor)
        {
            m_Factor = factor;
            foreach (var (t, scale) in m_People)
                if (t != null) t.localScale = scale * factor;
        }
    }
}
