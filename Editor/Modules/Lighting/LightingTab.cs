using Evaveo.MRKit.Editor;
using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Lighting;
using Evaveo.MRKit.Lighting.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Éclairage tab: the fiche's render pipeline; is the board's lighting baked, and still up to date with the board;
    /// bake it (the XP's own options through its extension); its variants (one bake per state of the board, e.g. an
    /// epoch: list, preview out of Play, capture of the scene's bake); what stays unbaked (BakeExclude, Animator);
    /// Android lightmap settings; the lightmap shader variants kept in builds.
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
        ObjectField m_Pipeline;
        VisualElement m_VariantList;
        TextField m_CaptureKey;
        Button m_Capture;
        Label m_Unbaked;
        VisualElement m_SkyList;
        ObjectField m_SkyDome;
        TextField m_SkyName;
        Button m_SkyCreate;
        VisualElement m_SkyCreateRow;
        Button m_SkyAnother;
        Label m_LayerState;
        Button m_NameLayers;
        TextField[] m_LayerUsage;

        static readonly List<int> k_AndroidSizes = new() { 512, 1024, 2048 };

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            root.Add(Title("Pipeline de rendu"));
            m_Pipeline = new ObjectField("Render Pipeline") { objectType = typeof(RenderPipelineAsset), allowSceneObjects = false };
            m_Pipeline.tooltip = "Vide : celui du projet. Posé sur tous les niveaux de qualité le temps du build, et en Play (RenderPipelineOverride).";
            m_Pipeline.RegisterValueChangedCallback(e =>
            {
                if (m_Xp == null || e.newValue == m_Xp.LightingRead().RenderPipeline) return;
                SetOnFiche("m_RenderPipeline", p => p.objectReferenceValue = e.newValue);
            });
            root.Add(m_Pipeline);

            root.Add(Title("Calques de lumière (Kit, partagés entre XP)"));
            root.Add(Note("Une lumière isolée sur un calque n'éclaire que les objets de ce calque (Rendering Layers). " +
                          "La plage est commune à toutes les XP : noter ici ce que celle-ci met sur chaque calque."));
            m_LayerState = new Label();
            m_LayerState.AddToClassList("xp-build-info");
            root.Add(m_LayerState);
            m_NameLayers = new Button(() => { m_Say(LightLayerNames.Ensure()); Show(m_Xp); }) { text = "Nommer les calques du projet" };
            root.Add(m_NameLayers);
            m_LayerUsage = new TextField[LightLayers.Count];
            for (int slot = 1; slot <= LightLayers.Count; slot++)
            {
                int s = slot;
                var f = new TextField(LightLayers.Name(slot)) { isDelayed = true };
                f.tooltip = $"Rendering Layer {LightLayers.Index(slot)}. Vide = libre dans cette XP.";
                f.RegisterValueChangedCallback(e => SetLightLayerUsage(s, e.newValue));
                m_LayerUsage[slot - 1] = f;
                root.Add(f);
            }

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

            root.Add(Title("Variantes de cuisson (une par état du plateau)"));
            root.Add(Note("Le plateau choisit sa variante d'après une clé (LightmapVariantDriver : l'époque d'un plateau Plateau 3D…). " +
                          "Pour en faire une : montrer l'état dans la scène, cuire la scène (Window > Rendering > Lighting), puis la capturer ici " +
                          "sous sa clé, et appliquer les overrides du prefab."));
            m_VariantList = new VisualElement();
            root.Add(m_VariantList);
            var capture = new VisualElement();
            capture.AddToClassList("xp-row");
            m_CaptureKey = new TextField("Clé de la variante") { style = { minWidth = 320 }, tooltip = "Ex. l'id de l'époque montrée." };
            capture.Add(m_CaptureKey);
            m_Capture = new Button(CaptureClicked) { text = "Capturer la cuisson de la scène", tooltip = "Copie les lightmaps de la scène cuite dans la variante de cette clé, sur l'instance du prefab cuit ouverte dans la scène." };
            capture.Add(m_Capture);
            capture.Add(new Button(EndPreview) { text = "Fin de l'aperçu" });
            root.Add(capture);

            root.Add(Title("Ciel de la plongée (skybox cuite)"));
            root.Add(Note("Un dôme peint dans la DA, dans une scène de cuisson à part, avec une reflection probe à son centre : la cuisson en " +
                          "tire un cubemap, affiché par un matériau Skybox/Cubemap que BoardDive pose pendant la plongée (il tourne avec la maquette). " +
                          "Le soleil peint suit la lumière directionnelle du plateau. Un ciel périmé (lumière déplacée, dôme ou matériau modifiés) bloque le build. " +
                          "Peindre le dôme : recette « Ciel » du pack DA."));
            m_SkyList = new VisualElement();
            root.Add(m_SkyList);
            var create = m_SkyCreateRow = new VisualElement();
            create.AddToClassList("xp-row");
            m_SkyName = new TextField("Nom du ciel") { value = "Plongee", style = { minWidth = 260 }, tooltip = "Nom court, sans espace : BakedSky_<nom>, SkyBake_<nom>, M_Sky_<nom>, TX_Sky_<nom>." };
            create.Add(m_SkyName);
            m_SkyDome = new ObjectField("Dôme") { objectType = typeof(UnityEngine.GameObject), allowSceneObjects = false, style = { minWidth = 300 },
                tooltip = "Modèle du dôme peint (FBX ou prefab), placé dans la scène de cuisson. Facultatif : il peut y être ajouté ensuite." };
            create.Add(m_SkyDome);
            m_SkyCreate = new Button(CreateSkyClicked) { text = "Créer le ciel…", tooltip = "Choisir le dossier : la fiche, la scène de cuisson et le matériau y sont créés." };
            create.Add(m_SkyCreate);
            root.Add(create);
            m_SkyAnother = new Button(() => { m_SkyCreateRow.style.display = DisplayStyle.Flex; m_SkyAnother.style.display = DisplayStyle.None; })
            {
                text = "Créer un autre ciel…",
                tooltip = "Un plateau peut avoir plusieurs ciels (essai, autre ambiance) ; la plongée n'affiche que celui qui est branché sur BoardDive."
            };
            root.Add(m_SkyAnother);

            root.Add(Title("Non cuit (objets mobiles)"));
            m_Unbaked = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            m_Unbaked.AddToClassList("xp-build-info");
            root.Add(m_Unbaked);
            root.Add(Note("Sous un marqueur « Pas cuit » (BakeExclude) ou un Animator : ni lightmap ni ombre cuite, éclairé en temps réel."));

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
            m_Pipeline.SetEnabled(xp != null);
            m_Pipeline.SetValueWithoutNotify(xp != null ? xp.LightingRead().RenderPipeline : null);
            var missing = LightLayerNames.Missing();
            m_LayerState.text = missing.Count == 0
                ? $"✔ Light Layer 01 à {LightLayers.Count:00} nommés dans le projet."
                : $"⚠ {missing.Count} calque(s) à nommer dans le projet.";
            m_NameLayers.style.display = missing.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            for (int slot = 1; slot <= LightLayers.Count; slot++)
            {
                m_LayerUsage[slot - 1].SetEnabled(xp != null);
                m_LayerUsage[slot - 1].SetValueWithoutNotify(xp != null ? xp.LightingRead().LightLayerUsage(slot) : "");
            }
            ShowVariants(prefab);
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
            ShowSkies(xp);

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

        /// <summary>Variants of the baked prefab, with a preview button each; what stays unbaked.</summary>
        void ShowVariants(string prefab)
        {
            m_VariantList.Clear();
            var asset = string.IsNullOrEmpty(prefab) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
            m_Capture.SetEnabled(asset != null && !Lightmapping.isRunning);
            if (asset == null)
            {
                m_Unbaked.text = "";
                return;
            }
            var stores = asset.GetComponentsInChildren<PrefabLightmaps>(true);
            var variants = stores.SelectMany(s => s.Variants.Select(v => (v.Key, v.BakedAt))).ToList();
            var driver = asset.GetComponentInChildren<LightmapVariantDriver>(true);
            if (variants.Count == 0)
            {
                m_VariantList.Add(new Label("Aucune variante : un seul jeu de lightmaps (la cuisson ci-dessus).") { style = { opacity = 0.8f } });
            }
            else
            {
                var defaultKey = stores.Select(s => s.DefaultVariant).FirstOrDefault(k => !string.IsNullOrEmpty(k));
                m_VariantList.Add(new Label(driver != null
                        ? $"{variants.Count} variante(s), choisie(s) en jeu par LightmapVariantDriver sur « {driver.name} »."
                        : $"⚠ {variants.Count} variante(s) mais pas de LightmapVariantDriver dans le prefab : rien ne les choisit en jeu.")
                    { style = { whiteSpace = WhiteSpace.Normal } });
                foreach (var (key, bakedAt) in variants)
                {
                    var row = new VisualElement();
                    row.AddToClassList("xp-row");
                    row.Add(new Label($"{key}{(key == defaultKey ? "  (défaut)" : "")}") { style = { width = 240, unityTextAlign = TextAnchor.MiddleLeft } });
                    row.Add(new Label(string.IsNullOrEmpty(bakedAt) ? "date inconnue" : $"cuite le {bakedAt}") { style = { width = 200, unityTextAlign = TextAnchor.MiddleLeft, opacity = 0.8f } });
                    var k = key;
                    row.Add(new Button(() => Preview(k)) { text = "Aperçu", tooltip = "Montre cette lumière dans la scène, hors Play (instance du prefab ouverte)." });
                    row.Add(new Button(() => m_CaptureKey.value = k) { text = "Recapturer…", tooltip = "Met cette clé dans le champ de capture." });
                    m_VariantList.Add(row);
                }
            }
            var mobile = asset.GetComponentsInChildren<Renderer>(true).Where(BakeExclude.IsMobile).ToList();
            var markers = asset.GetComponentsInChildren<BakeExclude>(true);
            m_Unbaked.text = mobile.Count == 0
                ? "Tout le plateau est cuit."
                : $"{mobile.Count} renderer(s) non cuits, sous {markers.Length} marqueur(s) « Pas cuit » et des Animator : " +
                  string.Join(", ", mobile.Select(r => r.name).Distinct().Take(12)) + (mobile.Count > 12 ? "…" : "");
        }

        /// <summary>The scene instance (open scene) of a component of the baked prefab: what preview and capture act on.</summary>
        static T SceneInstance<T>(string prefabPath) where T : Component
        {
            foreach (var c in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                for (var t = c.transform; t != null; t = t.parent)
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
                        && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == prefabPath)
                        return c;
            return null;
        }

        void Preview(string key)
        {
            var prefab = m_Xp == null ? null : XpExtensions.BakePrefabOf(m_Xp.Id);
            var driver = string.IsNullOrEmpty(prefab) ? null : SceneInstance<LightmapVariantDriver>(prefab);
            if (driver == null)
            {
                m_Say($"ERREUR ouvrir la scène de l'XP : le prefab {prefab} doit y être, avec son LightmapVariantDriver.");
                return;
            }
            m_Say(driver.ShowLightmapPreview(key)
                ? $"OK aperçu de la variante « {key} » (« Fin de l'aperçu » pour revenir)."
                : $"ERREUR variante « {key} » introuvable.");
            SceneView.RepaintAll();
        }

        void EndPreview()
        {
            foreach (var d in UnityEngine.Object.FindObjectsByType<LightmapVariantDriver>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                d.EndLightmapPreview();
            SceneView.RepaintAll();
            m_Say("OK aperçu terminé.");
        }

        void CaptureClicked()
        {
            if (m_Xp == null) return;
            var prefab = XpExtensions.BakePrefabOf(m_Xp.Id);
            var store = string.IsNullOrEmpty(prefab) ? null : SceneInstance<PrefabLightmaps>(prefab);
            if (store == null)
            {
                m_Say($"ERREUR ouvrir la scène de l'XP, cuite, avec le prefab {prefab} et son PrefabLightmaps.");
                return;
            }
            var lighting = m_Xp.LightingRead();
            m_Say(LightmapVariantCapture.Capture(store.transform, (m_CaptureKey.value ?? "").Trim(), XpExtensions.BakeFolderOf(m_Xp.Id, prefab),
                      lighting.LightmapMaxSizeAndroid, (TextureImporterFormat)lighting.LightmapCompressionAndroid)
                  + " — appliquer ensuite les overrides de l'instance au prefab.");
            Show(m_Xp);
        }

        /// <summary>The baked skies of the XP's board: state, and the actions that keep them right.</summary>
        void ShowSkies(ExperienceDefinition xp)
        {
            m_SkyList.Clear();
            var board = xp == null ? null : XpExtensions.BakePrefabOf(xp.Id);
            m_SkyCreate.SetEnabled(!string.IsNullOrEmpty(board));
            if (string.IsNullOrEmpty(board))
            {
                m_SkyCreateRow.style.display = DisplayStyle.Flex;
                m_SkyAnother.style.display = DisplayStyle.None;
                return;
            }
            var skies = BakedSkies.ForBoard(board).ToList();
            // Un ciel existe : la création passe derrière un bouton, sinon la page a l'air de demander un ciel manquant.
            m_SkyCreateRow.style.display = skies.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            m_SkyAnother.style.display = skies.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (skies.Count == 0)
            {
                m_SkyList.Add(Note("Aucun ciel cuit pour ce plateau : la plongée garde la skybox du champ « ciel » de BoardDive (ou celle de la scène)."));
                return;
            }
            foreach (var sky in skies)
            {
                var path = AssetDatabase.GetAssetPath(sky);
                var problems = BakedSkies.Problems(sky);
                if (problems.Count == 0) problems = BakedSkies.Warnings(sky);
                var light = BakedSkies.LightDirection(sky, out _);
                var painted = BakedSkies.PaintedSun(sky);
                var hooked = BakedSkies.IsHooked(sky);
                var info = new Label(
                    $"{sky.name}   " + (problems.Count == 0 ? $"✔ à jour (cuit le {sky.m_BakedDate})" : "⚠ " + string.Join(" ; ", problems)) +
                    $"\nLumière {sky.m_LightPath} : " + (light != null ? $"azimut {light.Value.az:0.#}°, élévation {light.Value.el:0.#}°" : "introuvable") +
                    $"   relevé : {sky.m_SunAzimuth:0.#}° / {sky.m_SunElevation:0.#}°" +
                    "   soleil peint : " + (painted != null ? $"{painted.Value.az:0.#}° / {painted.Value.el:0.#}°" : "aucun") +
                    "\nPlongée : " + (hooked == null ? "pas de BoardDive sur le plateau" : hooked.Value ? $"✔ {sky.m_SkyMaterial.name} posé sur BoardDive" : "⚠ BoardDive affiche un autre ciel"))
                    { style = { whiteSpace = WhiteSpace.Normal } };
                info.AddToClassList("xp-build-info");
                m_SkyList.Add(info);
                var row = new VisualElement();
                row.AddToClassList("xp-row");
                var bake = new Button(() => { m_Say(BakedSkies.Bake(path)); Show(m_Xp); }) { text = problems.Count == 0 ? "Recuire le ciel" : "Cuire le ciel",
                    tooltip = "Cuit la reflection probe de la scène de cuisson (ouverte en additif le temps de la cuisson) dans le cubemap." };
                if (problems.Count > 0) bake.AddToClassList("xp-primary");
                row.Add(bake);
                row.Add(new Button(() => { m_Say(BakedSkies.Survey(path)); Show(m_Xp); }) { text = "Relever le soleil",
                    tooltip = "Note dans la fiche la direction de la lumière : le script de peinture du dôme la lit. Repeindre le dôme ensuite." });
                row.Add(new Button(() => { m_Say(BakedSkies.OpenBakeScene(path)); }) { text = "Ouvrir la scène de cuisson" });
                var hook = new Button(() => { m_Say(BakedSkies.Hook(path)); Show(m_Xp); }) { text = "Brancher sur la plongée" };
                hook.SetEnabled(hooked == false);
                row.Add(hook);
                row.Add(new Button(() => { Selection.activeObject = sky; EditorGUIUtility.PingObject(sky); }) { text = "Fiche" });
                m_SkyList.Add(row);
            }
        }

        void CreateSkyClicked()
        {
            if (m_Xp == null)
                return;
            var xpFolder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(m_Xp))?.Replace('\\', '/');
            var start = AssetDatabase.IsValidFolder(xpFolder + "/Art/Environments/Sky") ? xpFolder + "/Art/Environments/Sky" : xpFolder;
            var abs = EditorUtility.OpenFolderPanel("Dossier du ciel", start, "");
            if (string.IsNullOrEmpty(abs))
                return;
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..")).Replace('\\', '/');
            abs = abs.Replace('\\', '/');
            if (!abs.StartsWith(root + "/Assets"))
            {
                m_Say("ERREUR choisir un dossier du projet (sous Assets).");
                return;
            }
            m_Say(BakedSkies.Create(m_Xp.Id, abs.Substring(root.Length + 1), m_SkyName.value, m_SkyDome.value as UnityEngine.GameObject));
            Show(m_Xp);
        }

        static Label Note(string text) => new(text) { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.7f } };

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

        /// <summary>Writes the usage of one light layer on the fiche (the array grows to the slot).</summary>
        void SetLightLayerUsage(int slot, string usage)
        {
            if (m_Xp == null || usage == m_Xp.LightingRead().LightLayerUsage(slot))
                return;
            SetOnFiche("m_LightLayerUsage", p =>
            {
                while (p.arraySize < slot)
                {
                    p.InsertArrayElementAtIndex(p.arraySize);                  // copies the previous entry: blank it
                    p.GetArrayElementAtIndex(p.arraySize - 1).stringValue = "";
                }
                p.GetArrayElementAtIndex(slot - 1).stringValue = (usage ?? "").Trim();
            });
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
