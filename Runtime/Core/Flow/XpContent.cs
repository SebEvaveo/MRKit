using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Point d'entrée générique d'une XP, sans une ligne de code propre : met en place l'UI XR (EventSystem, rayons)
    /// puis lance chaque <see cref="IXpContent"/> du Kit posé sur cet objet, listé, ou présent dans le plateau
    /// (ex. <c>Plateau3DContent</c>, <c>DataXpContent</c>). Une XP faite ainsi se publie en données sans rebuild du Hub.
    /// Les demandes d'un participant sont acceptées seulement si chaque partie validante les accepte.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XpContent : MonoBehaviour, IXpContent, IXpRequestValidator
    {
        [Tooltip("Crée l'EventSystem XR s'il manque (panneaux et POI visables).")]
        [SerializeField] bool m_EventSystem = true;
        [Tooltip("Active les rayons de loin (sinon les panneaux ne répondent qu'au doigt).")]
        [SerializeField] bool m_FarPointing = true;
        [Tooltip("Parties lancées dans l'ordre (composants IXpContent du Kit). Vide : celles de cet objet.")]
        [SerializeField] List<MonoBehaviour> m_Parts = new List<MonoBehaviour>();
        [Tooltip("Lance aussi les IXpContent posés dans le plateau de l'XP.")]
        [SerializeField] bool m_PartsOnBoard = true;

        readonly List<IXpContent> m_Running = new List<IXpContent>();

        public void Begin(XpContext ctx)
        {
            if (m_EventSystem) XrUiSetup.EnsureEventSystem(transform);
            if (m_FarPointing) XrUiSetup.EnableFarPointing();
            m_Running.Clear();
            foreach (var p in m_Parts) Add(p);
            if (m_Parts.Count == 0)
                foreach (var p in GetComponents<MonoBehaviour>()) Add(p);
            if (m_PartsOnBoard && ctx.Board != null)
                foreach (var p in ctx.Board.GetComponentsInChildren<MonoBehaviour>(true)) Add(p);
            foreach (var part in m_Running) part.Begin(ctx);
            MRKitLog.Ok($"xp: started ({m_Running.Count} partie(s))");
        }

        void Add(MonoBehaviour b)
        {
            if (b == null || b == this || b is XpContent || !(b is IXpContent c) || m_Running.Contains(c)) return;
            m_Running.Add(c);
        }

        public void End()
        {
            for (var i = m_Running.Count - 1; i >= 0; i--)
                if (!(m_Running[i] is Object o) || o != null) m_Running[i].End();
            m_Running.Clear();
        }

        public bool Validate(string key, string value)
        {
            foreach (var part in m_Running)
                if (part is IXpRequestValidator v && !v.Validate(key, value)) return false;
            return true;
        }
    }
}
