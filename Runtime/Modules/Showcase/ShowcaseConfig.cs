using System;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>Réglages du module Showcase sur la fiche de l'XP (champs sérialisés, visibles dans l'Inspector).</summary>
    [Serializable]
    public sealed class ShowcaseConfig : ModuleConfig
    {
        public override string ModuleId => "Showcase";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new ShowcaseModule();
    }
}
