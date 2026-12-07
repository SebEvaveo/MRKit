using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    public enum FoliageKind { Feuillage, Herbe, Haie }

    /// <summary>
    /// ce qui change avec les saisons, déclaré sur le prefab (ou l'objet) lui-même. Le contrôleur de saison
    /// retrouve ces composants : il ne dépend ni d'un matériau précis ni d'overrides de scène, donc modifier le prefab
    /// (matériaux, LODs, mesh) ne casse rien tant que ce composant reste à sa racine.
    /// </summary>
    [ExecuteAlways]
    public class SeasonFoliage : MonoBehaviour
    {
        public FoliageKind kind = FoliageKind.Feuillage;
        [Tooltip("Slots concernés parmi les renderers enfants : ceux qui utilisent un de ces matériaux. " +
                 "Vide : feuillage = slots en alpha clipping (les feuilles, pas l'écorce), herbe et haie = tous les slots.")]
        public Material[] materials = new Material[0];

        [Header("Imposteurs (feuillage) : un matériau par saison")]
        [Tooltip("Renderers d'imposteur : jamais teintés, leur matériau change avec la saison.")]
        public Renderer[] impostors = new Renderer[0];
        [Tooltip("Matériau du prefab (été), remis en Été. Vide = imposteurs laissés tels quels.")]
        public Material impostorSummer;
        [Tooltip("Vide = matériau d'été.")] public Material impostorSpring, impostorAutumn, impostorWinter;

        /// Composants actifs (le contrôleur les parcourt, sans recherche dans la hiérarchie).
        public static readonly HashSet<SeasonFoliage> All = new HashSet<SeasonFoliage>();

        static readonly int AlphaClip = Shader.PropertyToID("_AlphaClip");

        void OnEnable() { All.Add(this); SeasonController.MarkDirty(); }
        void OnDisable() => All.Remove(this);

        /// Slots concernés (renderer, index, matériau), imposteurs exclus.
        public void CollectSlots(List<(Renderer r, int i, Material m)> into)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (System.Array.IndexOf(impostors, r) >= 0) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (Concerns(mats[i])) into.Add((r, i, mats[i]));
            }
        }

        bool Concerns(Material m)
        {
            if (!m) return false;
            if (materials.Length > 0) return System.Array.IndexOf(materials, m) >= 0;
            return kind != FoliageKind.Feuillage || (m.HasProperty(AlphaClip) && m.GetFloat(AlphaClip) > 0.5f);
        }

        public Material Impostor(Season s)
        {
            var m = s switch
            {
                Season.Printemps => impostorSpring,
                Season.Automne => impostorAutumn,
                Season.Hiver => impostorWinter,
                _ => null,
            };
            return m ? m : impostorSummer;
        }

        /// Pose le matériau d'imposteur de la saison. Les atlas vivent dans chaque matériau : le composant EvaboxImpostor
        /// des prefabs n'en porte pas (vidés par EXP_SeasonImpostorBaker), sinon il les réécrit dans le matériau du renderer
        /// à chaque OnEnable / OnValidate — un réimport du prefab en hiver mettait ainsi l'atlas d'été dans le matériau d'hiver.
        public void SetImpostor(Season s)
        {
            var m = Impostor(s);
            if (!m) return;
            foreach (var r in impostors)
                if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }
    }
}
