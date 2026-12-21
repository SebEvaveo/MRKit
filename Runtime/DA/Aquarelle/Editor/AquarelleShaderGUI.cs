using System;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Evaveo.MRKit.DA
{
    /// <summary>
    /// Inspecteur des matériaux <c>GodMode/DA/Aquarelle</c> (2026-12-08) : réglages rangés par sections repliables, et
    /// seulement ceux qui comptent pour le mode de peinture choisi. Pose aussi les mots-clés du mode
    /// (<c>_MASK_MODE_*</c>) à partir de la valeur <c>_MASK_MODE</c>, y compris à la validation d'un matériau
    /// (<see cref="ValidateMaterial"/>), ce qui répare un matériau dont les mots-clés seraient périmés.
    /// </summary>
    public sealed class AquarelleShaderGUI : ShaderGUI
    {
        public const int Aplat = 0, CouleurLibre = 2, Palette = 3, TextureCouleur = 4;

        static readonly (int value, string label, string keyword, string help)[] k_Modes =
        {
            (Palette, "Palette 4 pigments (vertex paint)", "_MASK_MODE_VERTEXPALETTERGB",
                "Bâtiments, décor : un pigment par canal de couleur des sommets (blanc = papier vierge). Se peint avec l'outil Vertex Paint d'Evabox."),
            (TextureCouleur, "Texture couleur (personnages)", "_MASK_MODE_BASECOLOR",
                "Personnages Tripo : la texture porte traits et couleurs ; ses pixels sombres et peu saturés deviennent l'encre."),
            (Aplat, "Aplat (couleur unie)", "_MASK_MODE_APLAT",
                "Une seule couleur partout (blocking). Quantité 0 = papier nu."),
            (CouleurLibre, "Couleur libre (couleur des sommets)", "_MASK_MODE_VERTEXDIRECTCOLOR",
                "La couleur des sommets telle quelle, rejouée en aquarelle (mode « couleur libre » du Vertex Paint)."),
        };

        // Mots-clés retirés du shader, effacés à la validation : modes du 2026-12-08.
        static readonly string[] k_OldKeywords = { "_MASK_MODE_SPHERETEST", "_MASK_MODE_SHAPETEXTURE" };

        // Passe de la coque inversée (« OutlineHull »). Sans coque, son vertex shader sort hors champ mais la passe
        // coûte quand même un draw call et un vertex shader complet par objet : on la coupe sur le matériau.
        const string k_HullPass = "SRPDefaultUnlit";
        const int k_OutlineCoque = 2;

        MaterialEditor m_Editor;
        MaterialProperty[] m_Props;

        // ------------------------------------------------------------------ mots-clés

        public static void SetModeKeywords(Material m)
        {
            if (m == null || !m.HasProperty("_MASK_MODE")) return;
            var value = Mathf.RoundToInt(m.GetFloat("_MASK_MODE"));
            var known = Array.Exists(k_Modes, x => x.value == value);
            foreach (var mode in k_Modes)
            {
                var on = known ? mode.value == value : mode.value == Aplat;
                if (on) m.EnableKeyword(mode.keyword); else m.DisableKeyword(mode.keyword);
            }
            foreach (var k in k_OldKeywords) m.DisableKeyword(k);
        }

        /// <summary>Active la passe de coque seulement si le contour est « Coque » ou si « Ajouter la coque » est coché.</summary>
        public static bool SetHullPass(Material m)
        {
            if (m == null || !m.HasProperty("_OUTLINE")) return false;
            var wanted = Mathf.RoundToInt(m.GetFloat("_OUTLINE")) == k_OutlineCoque
                         || m.HasProperty("_HullExtra") && m.GetFloat("_HullExtra") > 0.5f;
            if (m.GetShaderPassEnabled(k_HullPass) == wanted) return false;
            m.SetShaderPassEnabled(k_HullPass, wanted);
            return true;
        }

        public override void ValidateMaterial(Material material)
        {
            SetModeKeywords(material);
            SetHullPass(material);
        }

        // ------------------------------------------------------------------ dessin

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            m_Editor = materialEditor;
            m_Props = properties;
            m_Editor.SetDefaultGUIWidths();

            var mode = ModeField();
            bool Is(params int[] modes) => mode < 0 || Array.IndexOf(modes, mode) >= 0; // < 0 : sélection mixte, tout montrer

            Section("Couleurs", true, () =>
            {
                if (Is(Palette))
                {
                    ColumnTitles();
                    PigmentRow("_PaintColor", "_PaintColorAlt", "Pigment 1 (R)");
                    PigmentRow("_PaintColorG", "_PaintColorGAlt", "Pigment 2 (G)");
                    PigmentRow("_PaintColorB", "_PaintColorBAlt", "Pigment 3 (B)");
                    PigmentRow("_PaintColorA", "_PaintColorAAlt", "Pigment 4 (A)");
                }
                if (Is(Aplat))
                {
                    if (mode < 0 || mode != Palette) PigmentRow("_PaintColor", "_PaintColorAlt", "Couleur");
                    P("_FlatAmount", "0 = papier nu, 1 = tache pleine.");
                }
                if (Is(CouleurLibre) && mode >= 0)
                    EditorGUILayout.LabelField("Couleur lue dans les sommets du modèle.", EditorStyles.miniLabel);
                if (Is(TextureCouleur))
                {
                    Tex("_BaseMap", "Texture couleur", "Traits et couleurs. Tiling partagé avec la texture de traits.");
                    var line = Find("_LineTex");
                    if (line != null) m_Editor.TextureScaleOffsetProperty(line);
                    P("_BaseColorGain", "Plus haut : les couleurs claires font aussi tache.");
                    P("_BaseWashVariation", "Variation de l'aquarelle autour de la couleur de la texture.");
                    P("_BaseMapTriplanar", "Projette la texture dans l'espace triplanar au lieu des UV (ciel en sphère, grandes surfaces). La texture doit se raccorder.");
                    var tri = Find("_BaseMapTriplanar");
                    if (tri != null && tri.floatValue > 0.5f)
                    {
                        P("_BaseMapTriScale", "Répétitions de la texture par unité de l'espace triplanar.");
                        P("_BaseMapTriBreakup", "Mêle par grandes zones un second tirage de la tuile, tourné et à une autre échelle : la répétition ne se voit plus.");
                    }
                    P("_BaseVertexPalette", "Les 4 pigments du vertex paint (comme le mode Palette) se posent par-dessus la texture : composition à grande échelle peinte dans Evabox.");
                    var vp = Find("_BaseVertexPalette");
                    if (vp != null && vp.floatValue > 0.5f)
                    {
                        ColumnTitles();
                        PigmentRow("_PaintColor", "_PaintColorAlt", "Pigment 1 (R)");
                        PigmentRow("_PaintColorG", "_PaintColorGAlt", "Pigment 2 (G)");
                        PigmentRow("_PaintColorB", "_PaintColorBAlt", "Pigment 3 (B)");
                        PigmentRow("_PaintColorA", "_PaintColorAAlt", "Pigment 4 (A)");
                        P("_PigmentDensity", "Charge moyenne en pigment.");
                        P("_IntensityResponse", "Comment la quantité peinte règle la charge (1 = proportionnelle).");
                    }
                    Sub("Encre lue dans la texture");
                    P("_BaseInkLum", "Un pixel plus sombre que ça devient de l'encre…");
                    P("_BaseInkSat", "…s'il est aussi moins saturé que ça (les bruns foncés restent du pigment).");
                    P("_BaseInkSoft");
                }
                Sub("Nuances");
                P("_ColorShiftStrength", "Part de la nuance mêlée au pigment, par grandes zones.");
                P("_ColorShiftScale", "Taille des zones de nuance (plus petit = zones plus grandes).");
            });

            Section("Papier", () =>
            {
                P("_PaperColor");
                Tex("_GrainTex", "Grain", "Grain type Canson : R = hauteur, G = relief éclairé.");
                P("_GrainScale");
                P("_GrainRelief", "La lumière accroche les dents du papier.");
                P("_GrainGranulation", "Le pigment se dépose dans les creux du grain.");
                P("_GrainEdge", "Le bord des taches suit le grain.");
            });

            Section("Tache d'aquarelle", () =>
            {
                if (Is(Palette, Aplat, CouleurLibre))
                {
                    P("_PigmentDensity", "Charge moyenne en pigment.");
                    P("_IntensityResponse", "Comment la quantité peinte règle la charge (1 = proportionnelle).");
                }
                P("_InnerVariation", "Écart entre zones chargées et zones diluées à l'intérieur d'une tache.");
                P("_DryPockets", "Plages presque sans pigment (eau pure).");
                P("_StainThreshold", "Quantité de peinture à partir de laquelle la tache apparaît.");
                Sub("Pinceau");
                Tex("_BrushTex", "Texture pinceau / eau", "Bruit N&B sans raccord, en triplanar.");
                P("_TexScale", "Échelle du pinceau, du grain et des nuances.");
                Sub("Bord de la tache");
                P("_EdgeDistortion");
                P("_EdgeSharpness");
                P("_EdgeWidth");
                P("_EdgeStrength", "Le pigment se concentre au bord en séchant (cerne).");
            });

            Section("Encre et contour", () =>
            {
                P("_OUTLINE", "Texture : traits dessinés dans une texture en UV. Coque : silhouette par coque inversée.");
                var outline = Find("_OUTLINE");
                var o = outline == null || outline.hasMixedValue ? -1 : Mathf.RoundToInt(outline.floatValue);
                P("_LineColor");
                P("_LineStrength");
                P("_LinePaperBreakup", "Le trait s'use sur le grain du papier.");
                if (o != 2)
                {
                    if (o < 0 || o == 1)
                    {
                        Sub("Traits en texture");
                        Tex("_LineTex", "Traits", "Traits noirs sur fond blanc, UV0.");
                        if (!Is(TextureCouleur) || mode < 0) { var t = Find("_LineTex"); if (t != null) m_Editor.TextureScaleOffsetProperty(t); }
                        P("_LineContrast");
                    }
                    P("_HullExtra", "Ajoute la silhouette en coque au contour choisi.");
                }
                var hull = Find("_HullExtra");
                if (o != 0 && o != 1 || hull != null && (hull.hasMixedValue || hull.floatValue > 0.5f))
                {
                    Sub("Coque");
                    P("_OutlineWidth", "Épaisseur à l'échelle de référence du plateau.");
                    P("_OutlineWobble", "Trait à main levée : l'épaisseur varie le long de la silhouette.");
                    EditorGUILayout.LabelField("Normales lissées sur le modèle, sinon la coque s'ouvre aux arêtes vives.", EditorStyles.miniLabel);
                }
            });

            Section("Ombres et hachures", () =>
            {
                P("_EnableHatching");
                var on = Find("_EnableHatching");
                if (on == null || on.hasMixedValue || on.floatValue > 0.5f)
                {
                    P("_ShadowThreshold", "Lumière en dessous de laquelle on entre dans l'ombre.");
                    P("_ShadowSoftness");
                    P("_ShadowWashColor");
                    P("_ShadowWashStrength");
                    Sub("Hachures");
                    P("_HatchColor");
                    P("_HatchStrength");
                    P("_HatchScale");
                    P("_HatchAngle");
                    P("_HatchThickness");
                    P("_HatchWobble");
                    P("_EnableCrossHatch", "Deuxième trame croisée dans les ombres profondes.");
                }
            });

            Section("Occlusion (lightmap)", () =>
            {
                EditorGUILayout.LabelField("Lavis dans les recoins et au pied des objets, lu dans la lightmap (objets cuits).", EditorStyles.miniLabel);
                P("_AOWashColor");
                P("_AOWashStrength");
                P("_AOReference", "Luminance de la lightmap à découvert : en dessous, le lavis apparaît.");
                P("_AOContrast");
                P("_AOEdgeNoise");
            });

            Section("Battement d'ailes", () =>
            {
                P("_Flap", "Oiseaux en vol, modèle sans squelette : avant = +Z, ailes le long de X. Phase par oiseau posée par BirdFlocks.");
                var flap = Find("_Flap");
                if (flap != null && (flap.hasMixedValue || flap.floatValue > 0.5f))
                {
                    P("_FlapSpeed");
                    P("_FlapAngle");
                    P("_GlideCycle");
                    P("_BodyHalf", "Au-delà de cette distance de l'axe (unités du modèle), l'aile bat.");
                    P("_WingHalfSpan", "Bout de l'aile (unités du modèle) : c'est lui qui bat le plus.");
                }
            });

            Section("Apparition (dissous aquarelle)", () =>
            {
                P("_Reveal", "Piloté par le code (bloc de propriétés par renderer, ex. PaintedReveal du module Diorama) : 0 = effacé, 1 = visible. Laisser à 1 sur le matériau.");
                P("_RevealDir", "Direction de l'objet d'où part la couleur (repère objet).");
                P("_RevealNoise", "0 : front net qui balaie l'objet ; 1 : taches éparses.");
                P("_RevealNoiseScale");
                P("_RevealEdge", "Largeur du bord mouillé qui avance.");
                P("_RevealEdgeDarken", "Pigment concentré au bord (plus sombre, plus saturé).");
            });

            Section("Avancé", () =>
            {
                P("_TRI_SPACE", "Repère du pinceau, du grain et des hachures. Plateau : collé à la maquette (si le projet publie son repère), sinon monde.");
                var space = Find("_TRI_SPACE");
                if (space != null && (space.hasMixedValue || Mathf.RoundToInt(space.floatValue) == 1))
                    P("_TriRest", "Personnage animé : position et normale de repos lues dans UV2 / UV3 du maillage (Tripo Forge d'Evabox les écrit), sinon les textures glissent avec le skinning.");
                P("_Cull", "Back : recto seul (défaut). Off : double face, pour une surface sans épaisseur vue des deux côtés (socle plat…) ; la normale est retournée au verso. Pas de calcul en plus. Penser à « Double Sided Global Illumination » si l'objet est cuit.");
                P("_AlphaClip", "Découpe les pixels dont l'alpha de la texture couleur est sous le seuil (anneau de planète, feuillage). Rendu, ombre et profondeur. Opaque : pas de transparence partielle.");
                P("_Cutoff", "Seuil de découpe (alpha de la texture couleur).");
                var clip = Find("_AlphaClip");
                if (clip != null && clip.floatValue > 0.5f && mode >= 0 && mode != TextureCouleur)
                    Tex("_BaseMap", "Masque de découpe", "Seul l'alpha est lu (UV0, tiling de la texture de traits) : la couleur reste celle du mode choisi.");
                P("_BakedShadowThreshold", "Seulement pour une lightmap sans Shadowmask (la DA demande le Shadowmask).");
                m_Editor.RenderQueueField();
                m_Editor.EnableInstancingField();
                m_Editor.DoubleSidedGIField();
            });
        }

        // ------------------------------------------------------------------ aides

        int ModeField()
        {
            var prop = Find("_MASK_MODE");
            if (prop == null) return -1;
            var index = prop.hasMixedValue ? -1 : Array.FindIndex(k_Modes, x => x.value == Mathf.RoundToInt(prop.floatValue));
            var labels = Array.ConvertAll(k_Modes, x => x.label);
            EditorGUI.showMixedValue = prop.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            var field = EditorGUI.PrefixLabel(Row(), new GUIContent("Mode de peinture"));
            var picked = EditorGUI.Popup(field, Mathf.Max(0, index), Array.ConvertAll(labels, l => new GUIContent(l)));
            EditorGUI.showMixedValue = false;
            m_Editor.SetDefaultGUIWidths();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObjects(m_Editor.targets, "Mode de peinture"); // valeur ET mots-clés
                prop.floatValue = k_Modes[picked].value;
                foreach (var t in m_Editor.targets) SetModeKeywords(t as Material);
                index = picked;
            }
            if (index >= 0) EditorGUILayout.HelpBox(k_Modes[index].help, MessageType.None);
            EditorGUILayout.Space(2);
            return index < 0 ? -1 : k_Modes[index].value;
        }

        MaterialProperty Find(string name) => FindProperty(name, m_Props, false);

        void P(string name, string tooltip = null)
        {
            var prop = Find(name);
            if (prop == null) return;
            m_Editor.ShaderProperty(prop, new GUIContent(prop.displayName, tooltip));
        }

        void Tex(string name, string label, string tooltip)
        {
            var prop = Find(name);
            if (prop != null) m_Editor.TexturePropertySingleLine(new GUIContent(label, tooltip), prop);
        }

        // Largeur du libellé des lignes faites main : l'inspecteur de matériau (SetDefaultGUIWidths) donne presque toute
        // la largeur au libellé, ce qui écrase menus et pastilles de couleur.
        const float k_LabelWidth = 150f;

        // Ligne pleine largeur dont le libellé fait k_LabelWidth (retrait compris).
        static Rect Row(float height = 0f)
        {
            var rect = EditorGUILayout.GetControlRect(true, height > 0f ? height : EditorGUIUtility.singleLineHeight);
            EditorGUIUtility.labelWidth = k_LabelWidth;
            return rect;
        }

        void ColumnTitles()
        {
            var field = EditorGUI.PrefixLabel(Row(), GUIContent.none);
            var half = (field.width - 6f) * 0.5f;
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            EditorGUI.LabelField(new Rect(field.x, field.y, half, field.height), "Couleur", EditorStyles.miniLabel);
            EditorGUI.LabelField(new Rect(field.x + half + 6f, field.y, half, field.height), "Nuance", EditorStyles.miniLabel);
            EditorGUI.indentLevel = indent;
            m_Editor.SetDefaultGUIWidths();
        }

        // Pigment et sa nuance sur une ligne, pastilles pleine largeur.
        void PigmentRow(string color, string alt, string label)
        {
            var a = Find(color);
            var b = Find(alt);
            if (a == null || b == null) return;
            var field = EditorGUI.PrefixLabel(Row(20f), new GUIContent(label, "Couleur du pigment, puis sa nuance (mêlée par grandes zones)."));
            m_Editor.SetDefaultGUIWidths();
            var half = (field.width - 6f) * 0.5f;
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            ColorBox(new Rect(field.x, field.y, half, field.height), a);
            ColorBox(new Rect(field.x + half + 6f, field.y, half, field.height), b);
            EditorGUI.indentLevel = indent;
        }

        // Pastille sans libellé (MaterialEditor.ColorProperty garde la place d'un libellé, même vide).
        void ColorBox(Rect rect, MaterialProperty prop)
        {
            EditorGUI.showMixedValue = prop.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            var c = EditorGUI.ColorField(rect, GUIContent.none, prop.colorValue, true, false, false);
            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck()) prop.colorValue = c;
        }

        static void Sub(string title)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel);
        }

        // En-tête repliable comme ceux de URP Lit (bande, flèche, « ? » vers la doc du pack), contenu en retrait.
        static void Section(string title, Action body) => Section(title, false, body);

        static void Section(string title, bool openByDefault, Action body)
        {
            var key = "Evaveo.MRKit.DA.Aquarelle.GUI." + title;
            var open = CoreEditorUtils.DrawHeaderFoldout(new GUIContent(title), SessionState.GetBool(key, openByDefault),
                documentationURL: DocUrl());
            SessionState.SetBool(key, open);
            if (!open) return;
            EditorGUI.indentLevel++;
            body();
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(6);
        }

        // README du pack, trouvé à côté de ce script (le pack peut changer de dossier).
        static string s_DocUrl;

        static string DocUrl([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        {
            if (s_DocUrl != null) return s_DocUrl;
            var readme = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(here) ?? "", "..", "README.md"));
            return s_DocUrl = System.IO.File.Exists(readme) ? new Uri(readme).AbsoluteUri : "";
        }
    }
}
