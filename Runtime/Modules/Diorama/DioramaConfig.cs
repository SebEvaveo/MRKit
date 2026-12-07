using System;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>Réglages du module Diorama sur la fiche de l'XP (champs sérialisés, visibles dans l'Inspector).</summary>
    [Serializable]
    public sealed class DioramaConfig : ModuleConfig
    {
        public override string ModuleId => "Diorama";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new DioramaModule();
    }
}
