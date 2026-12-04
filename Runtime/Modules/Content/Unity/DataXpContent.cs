using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Point d'entrée d'une XP en données (spec <c>docs/kit/spec-xp-data.md</c>) : à brancher sur l'<c>XpBootstrap</c>
    /// à la place d'un contenu codé. Lit le <c>content.json</c> du module Content de la fiche, résout les ancrages dans
    /// la maquette, fait tourner le scénario sur le casque qui a la main et enregistre <see cref="ContentRuntime"/>
    /// pour les systèmes d'affichage. Hôte : refuse toute clé du contenu venant d'un participant.
    /// </summary>
    public sealed class DataXpContent : MonoBehaviour, IXpContent, IXpRequestValidator
    {
        XpContext m_Ctx;
        XpContextContentState m_Shared;
        ScenarioRunner m_Runner;
        bool m_Begun;

        /// <summary>Le contenu en cours ; null avant <see cref="Begin"/> ou si le contenu est illisible.</summary>
        public ContentRuntime Runtime { get; private set; }

        public void Begin(XpContext ctx)
        {
            m_Ctx = ctx;
            var config = ctx.Definition != null ? ctx.Definition.GetModule<ContentConfig>() : null;
            if (config == null || config.Content == null)
            {
                MRKitLog.Error("Content : la fiche n'a pas de module Content avec un fichier de contenu.");
                return;
            }
            var load = ContentLoader.Load(config.Content.text);
            foreach (var p in load.Problems) MRKitLog.Warn("Content : " + p);
            if (load.Document == null) return;
            var doc = load.Document;

            var missing = new List<string>();
            var anchors = ContentRuntime.ResolveAnchors(doc, ctx.Board, missing);
            foreach (var m in missing) MRKitLog.Warn("Content : ancrage introuvable dans la maquette : " + m);

            m_Shared = new XpContextContentState(ctx);
            var router = new ContentStateRouter(m_Shared);
            router.Track(m_Shared.Keys);
            m_Runner = new ScenarioRunner(doc, router, () => IsPresenter ? "presenter" : "guest");
            m_Runner.Problem += p => MRKitLog.Warn("Content : " + p);
            Runtime = new ContentRuntime(doc, router, m_Runner, () => ContentAuthority.CanAct(IsPresenter, router.IsFree), anchors);
            if (ctx.Services != null && !ctx.Services.TryGet<ContentRuntime>(out _)) ctx.Services.Register(Runtime);

            ctx.RoleChanged += OnRoleChanged;
            StartIfPresenter();
        }

        /// <summary>Hôte ou seul : c'est le présentateur.</summary>
        bool IsPresenter => m_Ctx != null && !m_Ctx.IsParticipant;

        void OnRoleChanged(NetRole role) => StartIfPresenter();

        /// <summary>Le présentateur pose les états de départ et joue le départ (une fois par session, cf. <see cref="ScenarioRunner.Begin"/>).</summary>
        void StartIfPresenter()
        {
            if (m_Begun || !IsPresenter) return;
            m_Begun = true;
            m_Runner.Begin();
        }

        public bool Validate(string key, string value) => ContentAuthority.AcceptFromParticipant(key);

        public void End()
        {
            if (m_Ctx != null) m_Ctx.RoleChanged -= OnRoleChanged;
            m_Shared?.Dispose();
            m_Shared = null;
            Runtime = null;
        }
    }
}
