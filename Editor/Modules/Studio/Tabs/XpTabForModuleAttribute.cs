using System;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Onglet du Gestionnaire d'XP apporté par un module : montré seulement si le module est actif sur la fiche.
    /// Posé sur une classe <see cref="IXpTab"/> hors des onglets intégrés, il lui crée une page (après « Langues »).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class XpTabForModuleAttribute : Attribute
    {
        public XpTabForModuleAttribute(string moduleId) => ModuleId = moduleId;

        public string ModuleId { get; }

        /// <summary>Libellé de la navigation ; défaut = id du module.</summary>
        public string Label { get; set; }

        /// <summary>Icône intégrée de l'Editor (nom pour <c>EditorGUIUtility.IconContent</c>).</summary>
        public string Icon { get; set; }

        /// <summary>
        /// Page montrée même si la fiche n'a pas le module (elle porte aussi des réglages du projet, ex. les langues) ;
        /// défaut : cachée avec le module.
        /// </summary>
        public bool AlwaysVisible { get; set; }

        /// <summary>Clé des <see cref="IXpToolSection"/> posées dans cet onglet (ex. <c>XpToolSections.Lighting</c>).</summary>
        public string Sections { get; set; }
    }
}
