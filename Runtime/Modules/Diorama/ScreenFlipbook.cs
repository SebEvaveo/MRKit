using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// écrans animés : la texture de l'écran est une planche d'images (colonnes × lignes, image 0 = écran fixe
    /// d'origine, `Documents/Tools/gen_screen_frames.py`, une « fenêtre » d'application par image). En Play, une partie
    /// seulement des écrans sous ce composant (<see cref="animatedFraction"/>) change de fenêtre, chacun à son rythme :
    /// les écrans animés sont répartis en <see cref="groups"/> groupes ; chaque groupe change de fenêtre à un moment tiré au
    /// sort (intervalle <see cref="interval"/>, décalage initial aléatoire) vers une autre fenêtre tirée au sort. Les autres
    /// écrans restent sur l'image 0. Tirages déterministes (<see cref="seed"/>). Rien n'est modifié hors Play.
    /// <para>
    /// La fenêtre est posée par <b>MaterialPropertyBlock</b> (<c>_BaseMap_ST</c>) sur le seul slot de l'écran, pas par des
    /// copies du matériau (2026-11-12) : sur la table, le plateau d'Experis remplace les matériaux par ses copies de coupe
    /// (zoom), puis les échange selon la vue ; un écran est reconnu par son matériau ou une copie qui en porte le nom
    /// (« M_EXP_Screen_A (clip) »), et le bloc reste valable quel que soit le matériau posé.
    /// </para>
    /// </summary>
    public class ScreenFlipbook : MonoBehaviour
    {
        static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");

        [Tooltip("Matériau des écrans (planche d'images dans _BaseMap, tiling = 1 / colonnes, 1 / lignes).")] public Material screenMaterial;
        public int columns = 4, rows = 2;
        [Tooltip("Part des écrans qui changent de fenêtre (les autres restent sur l'image 0).")] [Range(0f, 1f)] public float animatedFraction = 0.4f;
        [Tooltip("Groupes d'écrans au rythme indépendant.")] [Range(1, 12)] public int groups = 6;
        [Tooltip("Temps entre deux changements de fenêtre d'un groupe (s), tiré entre x et y.")] public Vector2 interval = new Vector2(8f, 20f);
        public int seed = 7;

        readonly List<List<(Renderer renderer, int slot)>> members = new List<List<(Renderer, int)>>();
        MaterialPropertyBlock block;
        float[] next;
        int[] frame;
        int frames;
        System.Random rnd;

        void Start()
        {
            if (!screenMaterial) return;
            rnd = new System.Random(seed);
            block = new MaterialPropertyBlock();
            frames = Mathf.Max(1, columns * rows);
            next = new float[groups]; frame = new int[groups];
            for (int g = 0; g < groups; g++)
            {
                members.Add(new List<(Renderer, int)>());
                frame[g] = rnd.Next(frames);
                next[g] = Time.time + Draw() * (float)rnd.NextDouble();   // décalage initial : pas tous au même moment
            }
            var screens = new List<(Renderer, int)>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (IsScreen(mats[i])) { screens.Add((r, i)); break; }
            }
            foreach (var s in screens)
            {
                if (rnd.NextDouble() >= animatedFraction) continue;   // écran fixe
                members[rnd.Next(groups)].Add(s);
            }
            for (int g = 0; g < groups; g++) Show(g);
        }

        bool IsScreen(Material m) => m != null && (m == screenMaterial || m.name.StartsWith(screenMaterial.name));

        float Draw() => Mathf.Lerp(interval.x, interval.y, (float)rnd.NextDouble());

        void Update()
        {
            if (next == null) return;
            for (int g = 0; g < groups; g++)
            {
                if (Time.time < next[g]) continue;
                int f = rnd.Next(frames - 1); frame[g] = f >= frame[g] ? f + 1 : f;   // une autre fenêtre
                next[g] = Time.time + Draw();
                Show(g);
            }
        }

        void Show(int g)
        {
            var sx = 1f / columns; var sy = 1f / rows;
            int f = frame[g];
            // image 0 en haut à gauche de la planche (UV : origine en bas à gauche)
            var st = new Vector4(sx, sy, (f % columns) * sx, 1f - (f / columns + 1) * sy);
            foreach (var (r, slot) in members[g])
            {
                if (!r) continue;
                r.GetPropertyBlock(block, slot);
                block.SetVector(BaseMapST, st);
                r.SetPropertyBlock(block, slot);
            }
        }

        void OnDestroy()
        {
            foreach (var group in members)
                foreach (var (r, slot) in group)
                    if (r) r.SetPropertyBlock(null, slot);
        }
    }
}
