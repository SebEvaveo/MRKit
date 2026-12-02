using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Samples.FullVR
{
    /// <summary>Point d'entrée de l'XP FullVR : appelé par XpBootstrap une fois le plateau posé et le rôle connu.</summary>
    public sealed class FullVRContent : MonoBehaviour, IXpContent
    {
        XpContext m_Context;

        public void Begin(XpContext ctx)
        {
            m_Context = ctx;
            XrUiSetup.EnsureEventSystem(transform);
            XrUiSetup.EnableFarPointing();
            SandboxLog.Ok("fullvr: started");
        }

        public void End()
        {
            m_Context = null;
        }
    }
}
