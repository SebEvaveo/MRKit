using Evaveo.MRKit.Core;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Samples.Tabletop
{
    /// <summary>Point d'entrée de l'XP Tabletop : appelé par XpBootstrap une fois le plateau posé et le rôle connu.</summary>
    public sealed class TabletopContent : MonoBehaviour, IXpContent
    {
        XpContext m_Context;

        public void Begin(XpContext ctx)
        {
            m_Context = ctx;
            XrUiSetup.EnsureEventSystem(transform);
            XrUiSetup.EnableFarPointing();
            SandboxLog.Ok("tabletop: started");
        }

        public void End()
        {
            m_Context = null;
        }
    }
}
