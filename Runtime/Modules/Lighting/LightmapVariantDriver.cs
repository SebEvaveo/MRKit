using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Choisit la lumière cuite d'un prefab (<see cref="PrefabLightmaps"/>) selon des paramètres propres à chaque XP
    /// (Kit Lighting, généralisé depuis <c>EpochLightmaps</c> de Plateau3D le 2026-12-07) :
    /// <list type="bullet">
    /// <item>un seul jeu de lightmaps (pas de variante) : <see cref="PrefabLightmaps"/> le pose seul, ce composant est inutile ;</item>
    /// <item>plusieurs jeux (variantes nommées) : la variante suit une clé — donnée par une source
    /// (<see cref="ILightmapKeySource"/>, ex. l'époque d'un plateau Plateau3D) ou par le code de l'XP (<see cref="Show"/>).</item>
    /// </list>
    /// Une clé sans cuisson passe par les alias (plusieurs clés pour une même cuisson), puis par le repli choisi
    /// (variante précédente / suivante dans l'ordre de la source, ou la variante par défaut). Les variantes se cuisent
    /// avec <c>LightmapVariantCapture</c> (Editor).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LightmapVariantDriver : MonoBehaviour
    {
        public enum Fallback
        {
            [Tooltip("La dernière variante cuite avant la clé, sinon la première après.")]
            PreviousThenNext,
            Previous,
            Next,
            [Tooltip("La variante par défaut de PrefabLightmaps.")]
            Default,
            [Tooltip("Rien ne change.")]
            None,
        }

        [Serializable]
        public struct Alias
        {
            [Tooltip("Clé de la source (ex. id d'époque).")]
            public string Key;
            [Tooltip("Variante cuite à montrer pour cette clé.")]
            public string Variant;
        }

        [Tooltip("Lightmaps à piloter (vide = celles de cet objet ou d'un parent).")]
        [SerializeField] PrefabLightmaps m_Lightmaps;
        [Tooltip("Source de la clé : un composant qui implémente ILightmapKeySource (ex. CarteBoard). Vide = le premier de " +
                 "cet objet ou d'un parent ; aucun = la clé ne vient que du code (Show).")]
        [SerializeField] MonoBehaviour m_Source;
        [Tooltip("Clé sans cuisson : quelle variante montrer.")]
        [SerializeField] Fallback m_Fallback = Fallback.PreviousThenNext;
        [Tooltip("Optionnel : plusieurs clés pour une même cuisson (clé → variante).")]
        [SerializeField] Alias[] m_Aliases = Array.Empty<Alias>();

        ILightmapKeySource m_KeySource;

        public PrefabLightmaps Lightmaps => m_Lightmaps;

        void OnEnable()
        {
            if (m_Lightmaps == null) m_Lightmaps = GetComponentInParent<PrefabLightmaps>(true);
            m_KeySource = m_Source as ILightmapKeySource;
            if (m_KeySource == null)
                foreach (var c in GetComponentsInParent<MonoBehaviour>(true))
                    if (c is ILightmapKeySource source) { m_KeySource = source; break; }
            if (m_KeySource == null) return;
            m_KeySource.LightmapKeyChanged += Show;
            if (!string.IsNullOrEmpty(m_KeySource.LightmapKey)) Show(m_KeySource.LightmapKey);
        }

        void OnDisable()
        {
            if (m_KeySource != null) m_KeySource.LightmapKeyChanged -= Show;
        }

        /// <summary>Montre la cuisson de <paramref name="key"/> (ou son repli). Appelable par le code de l'XP.</summary>
        public void Show(string key)
        {
            if (m_Lightmaps == null) return;
            var variant = Pick(key);
            if (variant != null) m_Lightmaps.UseVariant(variant);
        }

        /// <summary>La variante à montrer pour <paramref name="key"/> (null : rien ne change).</summary>
        public string Pick(string key)
        {
            if (m_Lightmaps == null) return null;
            return Choose(key, m_Lightmaps.HasVariant, m_KeySource?.LightmapKeyOrder, m_Aliases, m_Fallback, m_Lightmaps.DefaultVariant);
        }

        /// <summary>Choix pur (testé) : alias, clé exacte, puis repli dans <paramref name="order"/> ou par défaut.</summary>
        public static string Choose(string key, Func<string, bool> baked, IReadOnlyList<string> order,
            IReadOnlyList<Alias> aliases, Fallback fallback, string defaultVariant)
        {
            if (string.IsNullOrEmpty(key) || baked == null) return null;
            if (aliases != null)
                foreach (var a in aliases)
                    if (a.Key == key && baked(a.Variant)) return a.Variant;
            if (baked(key)) return key;
            var at = -1;
            if (order != null)
                for (var i = 0; i < order.Count; i++)
                    if (order[i] == key) { at = i; break; }
            string Before() { for (var i = at - 1; i >= 0; i--) if (baked(order[i])) return order[i]; return null; }
            string After() { for (var i = at + 1; i < order.Count; i++) if (baked(order[i])) return order[i]; return null; }
            switch (fallback)
            {
                case Fallback.PreviousThenNext when at >= 0: return Before() ?? After();
                case Fallback.Previous when at >= 0: return Before();
                case Fallback.Next when at >= 0: return After();
                case Fallback.Default: return baked(defaultVariant) ? defaultVariant : null;
                default: return null;
            }
        }
    }
}
