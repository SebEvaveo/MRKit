using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>Réglages d'éclairage de la fiche, pour l'affichage : ceux du module Lighting, sinon les défauts.</summary>
    public static class LightingSheet
    {
        static readonly LightingConfig s_Default = new();

        public static LightingConfig LightingRead(this ExperienceDefinition def) =>
            (def != null ? def.GetModule<LightingConfig>() : null) ?? s_Default;
    }

    /// <summary>Contrôles avant build du module Lighting : plateau cuit à jour, variantes de lightmaps.</summary>
    public sealed class LightmapBuildCheck : IXpBuildCheck
    {
        public IEnumerable<Check> Run(string xpId)
        {
            yield return LightingCheck(xpId);
            yield return VariantsCheck();
        }

        static Check LightingCheck(string xpId)
        {
            var prefab = XpExtensions.BakePrefabOf(xpId);
            if (string.IsNullOrEmpty(prefab))
                return new Check("Éclairage", CheckLevel.Ok, "pas de plateau");
            var status = PrefabLightmapBaker.Status(prefab);
            if (!status.baked)
                return new Check("Éclairage", CheckLevel.Ok, "plateau non cuit (éclairage temps réel)");
            return status.upToDate
                ? new Check("Éclairage", CheckLevel.Ok, status.detail)
                : new Check("Éclairage", CheckLevel.Warn, status.detail);
        }

        static Check VariantsCheck()
        {
            var so = PrefabLightmapBaker.GraphicsSettingsObject();
            if (so == null)
                return new Check("Variantes lightmap", CheckLevel.Warn, "GraphicsSettings illisible");
            return LightmapVariantPolicy.IsSatisfied(PrefabLightmapBaker.CurrentLightmapVariants(so, out var stripping), stripping)
                ? new Check("Variantes lightmap", CheckLevel.Ok, "Plain + Subtractive")
                : new Check("Variantes lightmap", CheckLevel.Warn, "pas réglées : lightmaps retirées du build ou variantes en trop (onglet Éclairage)");
        }
    }
}
