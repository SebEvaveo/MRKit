using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// animation des personnages à cadence réduite (optimisation Quest) : en Play, les Animators sous ce composant
    /// sont mis à jour une image sur <see cref="divisor"/> avec le temps cumulé, en tranches décalées (un personnage sur
    /// deux à chaque image), ce qui divise leur coût par <see cref="divisor"/>. À 8 mm de haut sur la table la différence ne
    /// se voit pas. Décocher <see cref="reduced"/> (ou désactiver le composant) = cadence normale, Animators intacts.
    /// Les IK posées en LateUpdate (SeatedIK, mains du conducteur) restent appliquées à chaque image.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class AnimationRate : MonoBehaviour
    {
        [Tooltip("Cadence réduite. Décoché : chaque Animator se met à jour seul, à chaque image (version normale).")] public bool reduced = true;
        [Tooltip("Une mise à jour toutes les N images.")] [Range(2, 4)] public int divisor = 2;

        readonly List<Animator> anims = new List<Animator>();
        float[] pending;
        bool applied;

        void OnEnable() { Collect(); }
        void OnDisable() { Release(); }

        void Collect()
        {
            anims.Clear();
            GetComponentsInChildren(true, anims);
            pending = new float[anims.Count];
            applied = false;
        }

        void Release()
        {
            foreach (var a in anims) if (a) a.enabled = true;
            applied = false;
        }

        void Update()
        {
            if (!reduced) { if (applied) Release(); return; }
            if (!applied) { foreach (var a in anims) if (a) a.enabled = false; applied = true; }
            float dt = Time.deltaTime;
            int slot = Time.frameCount % divisor;
            for (int i = 0; i < anims.Count; i++)
            {
                var a = anims[i];
                if (!a || !a.gameObject.activeInHierarchy) continue;
                pending[i] += dt;
                if (i % divisor != slot) continue;
                a.Update(pending[i]);
                pending[i] = 0f;
            }
        }
    }
}
