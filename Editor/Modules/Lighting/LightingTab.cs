using Evaveo.MRKit.Editor;
using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Lighting;
using Evaveo.MRKit.Lighting.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Éclairage tab: is the board's lighting baked, and still up to date with the board; bake it (the XP's own
    /// options through its extension); the lightmap shader variants kept in builds.
    /// </summary>
    [XpTabForModule("Lighting", Label = "Éclairage", Icon = "d_DirectionalLight Icon", Sections = XpToolSections.Lighting)]
    public sealed class LightingTab : IXpTab
    {
        Label m_State;
        ObjectField m_BakeField;
        Label m_Variants;
        Button m_Bake;
        Button m_FixVariants;
        Action<string> m_Say;
        ExperienceDefinition m_Xp;
        PopupField<int> m_AndroidSize;
        EnumField m_AndroidFormat;
        Label m_AndroidState;
        Button m_ApplyAndroid;

        static readonly List<int> k_AndroidSizes = new() { 512, 1024, 2048 };

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            root.Add(Title("Éclairage cuit du plateau"));
            m_BakeField = new ObjectField("Prefab cuit") { objectType = typeof(UnityEngine.GameObject), allowSceneObjects = false };
            m_BakeField.tooltip = "Le prefab qui porte les lightmaps (en général le plateau imbriqué dans le board). " +
                                  "Vide : le choix de l'extension de l'XP, sinon le board. Enregistré dans la fiche.";
            m_BakeField.RegisterValueChangedCallback(e =>
            {
                if (m_Xp == null || e.newValue == m_Xp.LightingRead().BakePrefab)
                    return;
                var go = e.newValue as UnityEngine.GameObject;
                if (go != null && !PrefabUtility.IsPartOfPrefabAsset(go))
                {
                    m_Say("ERREUR choisir un prefab du projet (pas un objet de scène).");
                    m_BakeField.SetValueWithoutNotify(m_Xp.LightingRead().BakePrefab);
                    return;
                }
                SetOnFiche("m_BakePrefab", p => p.objectReferenceValue = go);
            });
            root.Add(m_BakeField);
            m_State = new Label();
            m_State.AddToClassList("xp-build-info");
            root.Add(m_State);
            var row = new VisualElement();
            row.AddToClassList("xp-row");
            m_Bake = new Button(BakeClicked) { text = "Cuire l'éclairage" };
            m_Bake.AddToClassList("xp-primary");
            row.Add(m_Bake);
            row.Add(new Button(() => Show(m_Xp)) { text = "Rafraîchir" });
            root.Add(row);
            root.Add(new Label("La cuisson dure plusieurs minutes (asynchrone) ; la fin s'affiche dans la console : « OK cuisson terminée ».")
                { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.7f } });

            root.Add(Title("Lightmaps sur Android (appliqué à chaque cuisson)"));
            var options = new VisualElement();
            options.AddToClassList("xp-row");
            m_AndroidSize = new PopupField<int>("Taille max", k_AndroidSizes, 1, s => $"{s} px", s => $"{s} px");
            m_AndroidSize.RegisterValueChangedCallback(e => SetOnFiche("m_LightmapMaxSizeAndroid", p => p.intValue = e.newValue));
            options.Add(m_AndroidSize);
            m_AndroidFormat = new EnumField("Compression", XpLightmapCompression.Astc6x6);
            m_AndroidFormat.RegisterValueChangedCallback(e =>
                SetOnFiche("m_LightmapCompressionAndroid", p => p.intValue = (int)(XpLightmapCompression)e.newValue));
            options.Add(m_AndroidFormat);
            root.Add(options);
            m_AndroidState = new Label();
            m_AndroidState.AddToClassList("xp-build-info");
            root.Add(m_AndroidState);
            m_ApplyAndroid = new Button(() =>
            {
                m_Say(XpExtensions.ApplyLightmapsAndroid(m_Xp.Id));
                Show(m_Xp);
            }) { text = "Appliquer aux lightmaps déjà cuites" };
            root.Add(m_ApplyAndroid);
            root.Add(new Label("Chaque cuisson écrit de nouvelles lightmaps : ces réglages leur sont appliqués automatiquement. " +
                               "Le bouton sert aux lightmaps cuites avant, ou après un changement de réglage. Rebuilder ensuite.")
                { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.7f } });

            root.Add(Title("Variantes de shader lightmap (Kit — toutes les XP)"));
            m_Variants = new Label();
            m_Variants.AddToClassList("xp-build-info");
            root.Add(m_Variants);
            m_FixVariants = new Button(() => { m_Say(PrefabLightmapBaker.EnsureLightmapVariants()); Show(m_Xp); }) { text = "Régler : Plain + Subtractive" };
            root.Add(m_FixVariants);
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_State == null)
                return;
            var prefab = xp == null ? null : XpExtensions.BakePrefabOf(xp.Id);
            m_BakeField.SetEnabled(xp != null);
            m_BakeField.SetValueWithoutNotify(xp != null ? xp.LightingRead().BakePrefab : null);
            if (string.IsNullOrEmpty(prefab))
            {
                m_State.text = xp == null ? "Sélectionner une XP." : "Aucun plateau dans la fiche.";
                m_Bake.SetEnabled(false);
            }
            else
            {
                var s = PrefabLightmapBaker.Status(prefab);
                var ext = XpEditorExtensions.For(xp.Id);
                m_State.text = $"Prefab cuit : {prefab}"
                               + (xp.LightingRead().BakePrefab != null ? "  (choisi dans la fiche)"
                                   : ext != null && !string.IsNullOrEmpty(ext.BakePrefab) ? $"  (choisi par l'extension de {xp.Id})"
                                   : "  (le board de la fiche)")
                               + $"\nÉtat : {(s.baked ? (s.upToDate ? "✔ " : "⚠ ") + s.detail : "non cuit — tout est éclairé en temps réel")}"
                               + $"\nLightmaps : {XpExtensions.BakeFolderOf(xp.Id, prefab)}";
                m_Bake.SetEnabled(!PrefabLightmapBaker.Busy && XpEditorExtensions.BusyReason() == null);
                m_Bake.text = PrefabLightmapBaker.Busy ? "Cuisson en cours…" : s.baked && !s.upToDate ? "Recuire l'éclairage" : "Cuire l'éclairage";
            }
            ShowAndroid(xp, prefab);

            var so = PrefabLightmapBaker.GraphicsSettingsObject();
            var ok = so != null && LightmapVariantPolicy.IsSatisfied(PrefabLightmapBaker.CurrentLightmapVariants(so, out var stripping), stripping);
            m_Variants.text = ok
                ? "✔ Plain + Subtractive seulement : les lightmaps des prefabs restent dans le build, sans variantes en trop."
                : "⚠ Pas réglées : soit les lightmaps sont retirées du build (plateau noir sur le casque), soit les variantes en trop rallongent le build.";
            m_FixVariants.SetEnabled(!ok);
        }

        /// <summary>The fiche's Android lightmap setting in the fields, and how many baked lightmaps already follow it.</summary>
        void ShowAndroid(ExperienceDefinition xp, string prefab)
        {
            var has = xp != null && !string.IsNullOrEmpty(prefab);
            m_AndroidSize.SetEnabled(has);
            m_AndroidFormat.SetEnabled(has);
            m_ApplyAndroid.SetEnabled(has && !PrefabLightmapBaker.Busy && XpEditorExtensions.BusyReason() == null);
            if (!has)
            {
                m_AndroidState.text = "";
                return;
            }
            var size = k_AndroidSizes.Contains(xp.LightingRead().LightmapMaxSizeAndroid) ? xp.LightingRead().LightmapMaxSizeAndroid : 1024;
            m_AndroidSize.SetValueWithoutNotify(size);
            m_AndroidFormat.SetValueWithoutNotify(xp.LightingRead().LightmapCompressionAndroid);

            var maps = PrefabLightmapBaker.AndroidState(prefab, XpExtensions.BakeFolderOf(xp.Id, prefab));
            var format = (TextureImporterFormat)xp.LightingRead().LightmapCompressionAndroid;
            var off = maps.Count(m => m.maxSize != xp.LightingRead().LightmapMaxSizeAndroid || m.format != format);
            m_AndroidState.text = maps.Count == 0
                ? "Pas encore de lightmaps cuites."
                : off == 0
                    ? $"✔ {maps.Count} lightmaps en {xp.LightingRead().LightmapMaxSizeAndroid} px, {format} sur Android."
                    : $"⚠ {off} / {maps.Count} lightmaps ne suivent pas ce réglage (cuites avant, ou réglage changé) : " +
                      "« Appliquer », puis rebuilder.";
        }

        /// <summary>Writes one field of the selected XP's fiche, saved at once.</summary>
        void SetOnFiche(string property, Action<SerializedProperty> set)
        {
            if (m_Xp == null)
                return;
            var so = new SerializedObject(m_Xp);
            var lighting = ModuleConfigEditing.FindModule(so, LightingConfig.Id);
            if (lighting == null)
            {
                m_Say($"ERREUR fiche {m_Xp.Id} sans module Lighting : l'ajouter à la fiche");
                return;
            }
            set(lighting.FindPropertyRelative(property));
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(m_Xp);
            AssetDatabase.SaveAssetIfDirty(m_Xp);
            Show(m_Xp);
        }

        void BakeClicked()
        {
            if (m_Xp == null)
                return;
            m_Say(XpExtensions.Bake(m_Xp.Id));
            Show(m_Xp);
        }

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("xp-title");
            l.style.marginTop = 8;
            return l;
        }
    }
}
