using Evaveo.MRKit.Core;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Retour au Hub (APK unique) depuis une XP en données : la bibliothèque note sa scène avant d'ouvrir l'XP
    /// (<see cref="Launching"/>) ; l'XP montre alors un bouton « Retour au Hub » (<see cref="SpawnButton"/>, posé par
    /// <c>XpBootstrap</c>) qui recharge cette scène (<see cref="Return"/>). Une XP en APK seule n'a pas de bouton.
    /// </summary>
    public static class XpHub
    {
        /// <summary>Prefab du bouton (Resources du Kit) : variante de <c>PF_MRButtonPanel</c>.</summary>
        public const string ButtonResource = "PF_MRHubButton";

        /// <summary>Nom de l'objet du bouton (la variante bureau le cache et met l'action dans sa barre du bas).</summary>
        public const string PanelName = "Hub Return";

        /// <summary>Libellé du bouton.</summary>
        public static string ReturnLabel = "Retour au Hub";

        /// <summary>Scène de la bibliothèque à recharger, vide hors XP ouverte depuis le Hub.</summary>
        public static string HubScene { get; private set; }

        public static bool CanReturn => !string.IsNullOrEmpty(HubScene);

        /// <summary>
        /// Une barre de l'XP porte déjà le retour au Hub (bouton <c>hub</c> du <c>controlPanel</c>) : pas de panneau
        /// séparé au coin du plateau. Posé par la barre, retiré quand elle disparaît.
        /// </summary>
        public static bool InBar;

        static AsyncOperationHandle s_XpScene;

        /// <summary>La bibliothèque va ouvrir une XP : elle note sa scène (et la poignée de la scène chargée, libérée au retour).</summary>
        public static void Launching(string hubScene) => HubScene = hubScene;

        /// <summary>Poignée Addressables de la scène de l'XP ouverte, libérée au retour.</summary>
        public static void Opened(AsyncOperationHandle scene) => s_XpScene = scene;

        /// <summary>La bibliothèque est revenue : plus d'XP ouverte.</summary>
        public static void Back()
        {
            HubScene = null;
            if (s_XpScene.IsValid())
            {
                try { UnityEngine.AddressableAssets.Addressables.Release(s_XpScene); }
                catch (System.Exception e) { Debug.LogWarning($"XpHub: libération de la scène de l'XP : {e.Message}"); }
            }
            s_XpScene = default;
        }

        /// <summary>Recharge la bibliothèque (rien hors XP ouverte depuis le Hub).</summary>
        public static void Return()
        {
            if (!CanReturn) return;
            MRKitLog.Ok("hub: retour à la bibliothèque");
            SceneManager.LoadScene(HubScene, LoadSceneMode.Single);
        }

        /// <summary>
        /// Le bouton « Retour au Hub », attaché au coin droit du plateau côté visiteur (ou devant lui sans plateau).
        /// Null hors XP ouverte depuis le Hub.
        /// </summary>
        public static MRButtonPanel SpawnButton(Transform board)
        {
            if (!CanReturn || InBar) return null;
            var prefab = Resources.Load<GameObject>(ButtonResource);
            var panel = XrUiSetup.SpawnPanel(prefab, PanelName, 0.45f, 0.3f, "hub");
            if (panel == null) return null;
            panel.SetTitle("");
            panel.AddButton(ReturnLabel, Return, hot: false);
            panel.Refresh();
            var root = MRGrabbablePanel.RootOf(panel);
            root.localScale *= 0.6f;
            if (board != null)
            {
                var camera = XrUiSetup.ResolveCamera();
                var frame = MRBoardFrame.Measure(board, camera != null ? camera.transform.position : (Vector3?)null);
                MRPanelAnchor.AttachToEdge(panel, board, frame, 1.1f, 0.05f, 0.08f, 20f);   // pupitre au coin du plateau
            }
            else
                panel.Recentre();
            return panel;
        }
    }
}
