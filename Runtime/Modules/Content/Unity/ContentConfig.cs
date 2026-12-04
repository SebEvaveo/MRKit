using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Réglages du module Content sur la fiche : le fichier de contenu d'une XP en données (<c>content.json</c>, spec
    /// <c>docs/kit/spec-xp-data.md</c>). Le point d'entrée de la scène est alors <see cref="DataXpContent"/>, sans code d'XP.
    /// </summary>
    [Serializable]
    public sealed class ContentConfig : ModuleConfig
    {
        public const string Id = "Content";

        [Tooltip("Le contenu de l'XP (content.json) : entités, composants, scénario.")]
        [SerializeField] TextAsset m_Content;

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public TextAsset Content => m_Content;

        public override IMRModule CreateModule() => new ContentModule();

        public override string Validate()
        {
            if (m_Content == null) return "fichier de contenu manquant.";
            var r = ContentLoader.Load(m_Content.text);
            return r.Ok ? null : string.Join(" ; ", r.Problems);
        }

        internal void SetForTest(TextAsset content) => m_Content = content;
    }
}
