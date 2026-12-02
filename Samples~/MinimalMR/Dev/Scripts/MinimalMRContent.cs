using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Samples.MinimalMR
{
    /// <summary>Exemple minimal : le socle seul (rig, mains, rayon) et un panneau « Bonjour » avec une touche.</summary>
    public sealed class MinimalMRContent : MonoBehaviour, IXpContent
    {
        [Tooltip("Panneau du paquet (Runtime/Core/UI/Prefabs/PF_MRButtonPanel).")]
        [SerializeField] GameObject m_PanelPrefab;
        [SerializeField, Min(0.2f)] float m_PanelDistance = 0.8f;

        MRButtonPanel m_Panel;
        int m_Presses;

        public void Begin(XpContext ctx)
        {
            XrUiSetup.EnsureEventSystem(transform);
            XrUiSetup.EnableFarPointing();
            m_Panel = XrUiSetup.SpawnPanel(m_PanelPrefab, "Minimal Panel", m_PanelDistance, 0f, "minimal");
            if (m_Panel == null)
                return;
            m_Panel.SetTitle("Bonjour");
            m_Panel.AddButton(() => m_Presses == 0 ? "Appuyer" : $"Appuyé {m_Presses} fois", () => m_Presses++);
            SandboxLog.Ok("minimal: started");
        }

        public void End()
        {
            if (m_Panel != null)
                Destroy(m_Panel.gameObject);
        }
    }
}
