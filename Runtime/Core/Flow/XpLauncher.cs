using System.IO;
using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Scène de départ du build Debug multi-XP (<c>XpBuild.BuildDebugAll</c>) : un panneau avec un bouton par scène du
    /// build (index 1 et suivants). Choisir une XP charge sa scène, qui reprend son chemin habituel (XpBootstrap).
    /// Hors de ce build, une XP reste seule dans son APK et ce composant n'est jamais chargé.
    /// </summary>
    public sealed class XpLauncher : MonoBehaviour
    {
        [Tooltip("Le prefab de panneau à boutons du kit (PF_MRButtonPanel).")]
        [SerializeField] GameObject m_PanelPrefab;

        [SerializeField] string m_Title = "GodMode — Debug";
        [SerializeField] float m_PanelDistance = 0.6f;
        [SerializeField] float m_PanelEyeOffset = -0.1f;

        MRButtonPanel m_Panel;

        void Start()
        {
            if (m_PanelPrefab == null)
            {
                Debug.LogError("XpLauncher: no panel prefab (PF_MRButtonPanel expected).");
                return;
            }
            var root = Instantiate(m_PanelPrefab);
            root.name = "XP Launcher Panel";
            m_Panel = root.GetComponentInChildren<MRButtonPanel>(true);
            if (m_Panel == null)
            {
                Debug.LogError("XpLauncher: the panel prefab has no MRButtonPanel.");
                Destroy(root);
                return;
            }
            m_Panel.Distance = m_PanelDistance;
            m_Panel.EyeOffset = m_PanelEyeOffset;
            m_Panel.SetTitle(m_Title);

            var count = SceneManager.sceneCountInBuildSettings;
            m_Panel.SetStatus(count > 1 ? "Choisir une XP." : "Aucune XP dans ce build.");
            for (var i = 1; i < count; i++)
            {
                var index = i;
                var name = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
                m_Panel.AddButton(name, () => SceneManager.LoadScene(index), hot: true);
            }
            m_Panel.Refresh();
            m_Panel.Recentre();
        }
    }
}
