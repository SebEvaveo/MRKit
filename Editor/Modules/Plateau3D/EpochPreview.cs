using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.SceneManagement;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Plateau3D.Editor
{
    /// <summary>
    /// Aperçu des époques hors Play, pour travailler dans l'Editor (Kit Plateau3D, 2026-12-04). Montre une époque sur le
    /// <see cref="CarteBoard"/> de la scène comme en jeu (états des ancrages, <see cref="EpochFilter"/>), puis remet la scène
    /// telle qu'elle était : objets actifs, échelles, renderers, composants et échafaudages ajoutés. La remise se fait
    /// d'elle-même avant chaque sauvegarde de scène, avant Play et avant une recompilation : l'aperçu n'est jamais enregistré.
    /// Interface : panneau « Époques » de la vue Scene (<see cref="EpochOverlay"/>).
    /// </summary>
    [InitializeOnLoad]
    public static class EpochPreview
    {
        sealed class Snapshot
        {
            public CarteBoard Board;
            public readonly Dictionary<GameObject, bool> Active = new();
            public readonly Dictionary<Transform, Vector3> Scales = new();
            public readonly Dictionary<Transform, Vector3> Positions = new();   // murs en chantier : recalés sur leur base
            public readonly Dictionary<Renderer, (bool enabled, bool block)> Renderers = new();
            public readonly HashSet<int> Existing = new();
            public int Count;
            // lumière cuite montrée par l'aperçu (Kit Lighting, par une interface du socle : Plateau3D n'en dépend pas)
            public ILightmapPreview Lightmaps;
            public bool LightmapsShown;

            /// <summary>Objets posés par l'aperçu lui-même (échafaudages et leurs enfants).</summary>
            public int Added()
            {
                var n = 0;
                if (Board == null) return 0;
                foreach (var v in Board.GetComponentsInChildren<AnchorView>(true))
                    if (v.Scaffold != null && !Existing.Contains(v.Scaffold.GetInstanceID()))
                        n += v.Scaffold.GetComponentsInChildren<Transform>(true).Length;
                return n;
            }
        }

        static Snapshot s_Snap;

        /// <summary>Époque montrée par l'aperçu (null = scène dans son état normal).</summary>
        public static string Current { get; private set; }
        public static CarteBoard Board => s_Snap?.Board;

        static EpochPreview()
        {
            EditorSceneManager.sceneSaving += (_, _) => Restore();
            EditorSceneManager.sceneClosing += (scene, _) => { if (s_Snap?.Board != null && s_Snap.Board.gameObject.scene == scene) Restore(); };
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) Restore(); };
            AssemblyReloadEvents.beforeAssemblyReload += Restore;
        }

        /// <summary>
        /// Montre une époque. En Play, passe simplement par le <see cref="CarteBoard"/>. Hors Play, montre aussi sa lumière
        /// cuite (<see cref="ILightmapPreview"/>, ex. <c>LightmapVariantDriver</c>, comme en jeu) sauf si <paramref name="lightmaps"/> est faux (cuisson).
        /// </summary>
        public static void Show(CarteBoard board, string epochId, bool lightmaps = true)
        {
            if (board == null) return;
            if (Application.isPlaying) { board.ShowEpoch(epochId); return; }
            if (s_Snap != null && s_Snap.Board != board) Restore();
            // la scène a changé depuis l'aperçu (objets ajoutés ou retirés) : on remet, puis on relève à neuf
            if (s_Snap != null && s_Snap.Count != board.GetComponentsInChildren<Transform>(true).Length - s_Snap.Added()) Restore();
            if (s_Snap == null)
            {
                Take(board);
                board.Collect(); // relève les pièces sur la scène d'origine (échelles de base des murs)
            }
            board.ShowEpoch(epochId);
            Current = epochId;
            PutBackLightmaps(s_Snap);
            if (lightmaps) ShowLightmaps(board, epochId);
            SceneView.RepaintAll();
        }

        /// <summary>
        /// La variante de lightmaps de l'époque (celle que la lumière cuite choisirait en jeu), appliquée hors Play. Les
        /// lightmaps du prefab ne sont pas celles de la scène : sans ça, on ne les voit qu'en Play.
        /// </summary>
        static void ShowLightmaps(CarteBoard board, string epochId)
        {
            var p = s_Snap.Lightmaps;
            if (p == null) return;
            s_Snap.LightmapsShown = p.ShowLightmapPreview(epochId);
        }

        static void PutBackLightmaps(Snapshot s)
        {
            if (s?.Lightmaps == null || !s.LightmapsShown) return;
            s.Lightmaps.EndLightmapPreview();
            s.LightmapsShown = false;
        }

        /// <summary>Remet la scène dans l'état d'avant l'aperçu.</summary>
        public static void Restore()
        {
            var s = s_Snap;
            s_Snap = null;
            Current = null;
            if (s == null || s.Board == null) return;
            PutBackLightmaps(s);
            // ce que l'aperçu a ajouté, et seulement ça : les échafaudages posés par les AnchorView, puis les AnchorView
            // ajoutés. Jamais « tout objet nouveau » : ce qu'on a posé dans la scène pendant l'aperçu doit rester.
            foreach (var v in s.Board.GetComponentsInChildren<AnchorView>(true))
                if (v.Scaffold != null && !s.Existing.Contains(v.Scaffold.GetInstanceID()))
                    Object.DestroyImmediate(v.Scaffold);
            foreach (var v in s.Board.GetComponentsInChildren<AnchorView>(true))
                if (!s.Existing.Contains(v.GetInstanceID()))
                    Object.DestroyImmediate(v);
            foreach (var kv in s.Scales) if (kv.Key != null) kv.Key.localScale = kv.Value;
            foreach (var kv in s.Positions) if (kv.Key != null && kv.Key.localPosition != kv.Value) kv.Key.localPosition = kv.Value;
            foreach (var kv in s.Renderers)
                if (kv.Key != null)
                {
                    kv.Key.enabled = kv.Value.enabled;
                    if (!kv.Value.block) kv.Key.SetPropertyBlock(null);
                }
            foreach (var kv in s.Active) if (kv.Key != null && kv.Key.activeSelf != kv.Value) kv.Key.SetActive(kv.Value);
            SceneView.RepaintAll();
        }

        static void Take(CarteBoard board)
        {
            var s = new Snapshot { Board = board };
            foreach (var t in board.GetComponentsInChildren<Transform>(true))
            {
                s.Active[t.gameObject] = t.gameObject.activeSelf;
                s.Scales[t] = t.localScale;
                s.Positions[t] = t.localPosition;
                s.Existing.Add(t.gameObject.GetInstanceID());
                foreach (var c in t.GetComponents<Component>()) if (c != null) s.Existing.Add(c.GetInstanceID());
            }
            foreach (var r in board.GetComponentsInChildren<Renderer>(true)) s.Renderers[r] = (r.enabled, r.HasPropertyBlock());
            foreach (var c in board.GetComponentsInParent<MonoBehaviour>(true))
                if (c is ILightmapPreview p) { s.Lightmaps = p; break; }
            if (s.Lightmaps == null)
                foreach (var c in board.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c is ILightmapPreview p) { s.Lightmaps = p; break; }
            s.Count = s.Scales.Count;
            s_Snap = s;
        }

        /// <summary>Le CarteBoard à piloter : celui de l'aperçu en cours, sinon le premier de la scène.</summary>
        public static CarteBoard FindBoard()
        {
            if (s_Snap?.Board != null) return s_Snap.Board;
            var all = Object.FindObjectsByType<CarteBoard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            return all.Length > 0 ? all[0] : null;
        }
    }

    /// <summary>Panneau « Époques » de la vue Scene : un bouton par époque de la carte, « Tout » remet la scène.</summary>
    [Overlay(typeof(SceneView), "godmode-plateau3d-epochs", "Époques", true)]
    sealed class EpochOverlay : Overlay
    {
        string m_Key;

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement { style = { minWidth = 120 } };
            m_Key = null;
            Rebuild(root);
            root.schedule.Execute(() => Rebuild(root)).Every(500);
            return root;
        }

        void Rebuild(VisualElement root)
        {
            var board = EpochPreview.FindBoard();
            var epochs = board != null ? board.Epochs : null;
            var key = board == null ? "-" : board.GetInstanceID() + "|" + (epochs?.Count ?? 0) + "|" + EpochPreview.Current + "|" + Application.isPlaying + "|" + board.Epoch;
            if (key == m_Key) return;
            m_Key = key;
            root.Clear();
            if (board == null) { root.Add(new Label("Pas de CarteBoard dans la scène")); return; }
            if (epochs == null || epochs.Count == 0) { root.Add(new Label("Carte sans époque")); return; }
            var current = Application.isPlaying ? board.Epoch : EpochPreview.Current;
            foreach (var e in epochs)
            {
                var id = e.Id;
                var b = new Button(() => EpochPreview.Show(board, id)) { text = string.IsNullOrEmpty(e.Label) ? id : e.Label, tooltip = id };
                if (id == current) b.style.unityFontStyleAndWeight = FontStyle.Bold;
                b.style.unityTextAlign = TextAnchor.MiddleLeft;
                root.Add(b);
            }
            if (!Application.isPlaying)
            {
                var all = new Button(EpochPreview.Restore) { text = "Tout (scène normale)" };
                if (current == null) all.style.unityFontStyleAndWeight = FontStyle.Bold;
                all.style.marginTop = 4;
                root.Add(all);
            }
        }
    }
}
