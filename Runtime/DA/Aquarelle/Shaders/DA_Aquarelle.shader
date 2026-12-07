// DA Aquarelle (pack Runtime/DA/Aquarelle du paquet MRKit) : papier Canson, trait crayon / encre, touches d'aquarelle.
// Ne depend d'aucune XP. Historique : copie R&D (2026-12-03) de Art/Shaders/Aquarelle_Step6_QuestVertexPaint.shader
// de l'XP GalloRomaine, devenue le shader du pack le 2026-12-04. Doc : ../README.md et ../Documentation~/.
// Aquarelle Step6 : Step5 (taches, ombres, hachures) + vertex paint Evabox, pour Quest.
// Nouveautes par rapport a Aquarelle_Step1_Taches.shader (noms de proprietes conserves) :
//  - Espace triplanar : Plateau (repere publie par AquarelleBoardSpace) / Objet / Monde ;
//    en Plateau et Objet le grain reste colle a la maquette, a densite constante quand on zoome.
//  - Contour : Aucun / Texture (_LineTex en UV, comme avant) / Coque inversee (passe Cull Front).
//  - Atlas de motifs (_PatternTex, UV0) : briques, tuiles, joints... modulent le pigment et l'encre.
//  - Decoupe de la loupe du Kit (_GMBoardClipOn / _GMBoardClip, BoardZoomPan).
//  - Instancing + stereo (Single Pass Instanced), CBUFFER commun a toutes les passes (SRP Batcher).
//  - Palette 4 pigments (R, G, B, A) avec une nuance par pigment ; le profil Evabox
//    VP_Aquarelle_Step6.asset donne des boutons de pigments nommes dans l'outil Vertex Paint.
//  - Grain de papier type Canson (_GrainTex : R = hauteur, G = relief eclaire) : relief du papier,
//    pigment qui se depose dans les creux (granulation), bords de taches dechires par le grain.
//  - Intensite progressive : la quantite peinte (force / quantite de pigment du pinceau) regle la
//    charge en pigment, pas seulement le contour de la tache.
//  - Vue debug Evabox : mot-cle global _DEBUG_RAW_VERTEX_COLOR = couleurs de sommets brutes.
//  - Mode BaseColor (2026-12-04, persos Tripo) : la texture porte traits ET couleurs. Ses pixels sombres et peu
//    satures deviennent l'encre (_LineColor) ; le reste est rejoue comme un pigment (meme traitement que
//    VertexDirectColor : tache, cerne, grain, nuances). _BaseMap suit les UV et le tiling de _LineTex.
Shader "GodMode/DA/Aquarelle"
{
    Properties
    {
        [Header(Support Papier)]
        _PaperColor ("Couleur Papier (Fond)", Color) = (0.97, 0.95, 0.90, 1)

        [Header(Grain du Papier _ type Canson)]
        _GrainTex ("Grain (R hauteur, G relief eclaire)", 2D) = "gray" {}
        _GrainScale ("Finesse du Grain (x Echelle Texture)", Range(0.5, 40.0)) = 10.0
        _GrainRelief ("Relief du Grain", Range(0.0, 1.0)) = 0.45
        _GrainGranulation ("Pigment dans les Creux (Granulation)", Range(0.0, 1.0)) = 0.5
        _GrainEdge ("Bords de Tache dechires par le Grain", Range(0.0, 1.0)) = 0.35

        [Header(Choix du Mode Aquarelle)]
        [KeywordEnum(SphereTest, ShapeTexture, VertexDirectColor, VertexPaletteRGB, BaseColor)] _MASK_MODE ("Mode de Peinture", Float) = 3

        [Header(Mode BaseColor _ texture traits et couleurs)]
        _BaseMap ("Couleur de Base (traits + couleurs)", 2D) = "white" {}
        _BaseColorGain ("Seuil : Couleur qui fait Tache", Range(0.5, 3.0)) = 1.6
        _BaseWashVariation ("Variation Aquarelle autour de la Texture", Range(0.0, 1.0)) = 0.6
        _BaseInkLum ("Encre : Luminance max", Range(0.0, 0.6)) = 0.30
        _BaseInkSat ("Encre : Saturation max", Range(0.0, 1.0)) = 0.45
        _BaseInkSoft ("Encre : Douceur du Seuil", Range(0.005, 0.2)) = 0.06

        [Header(Espace des Textures Triplanar)]
        [KeywordEnum(Plateau, Objet, Monde)] _TRI_SPACE ("Espace Triplanar", Float) = 0

        [Header(Pigment Principal _ Modes Sphere Shape ou Canal R)]
        _PaintColor ("Couleur Principale (ou Canal R)", Color) = (0.88, 0.42, 0.25, 1)
        _PaintColorAlt ("Nuance Secondaire Auto", Color) = (0.94, 0.68, 0.30, 1)
        _ColorShiftStrength ("Melange Nuance Auto", Range(0.0, 1.0)) = 0.55
        _ColorShiftScale ("Echelle Nuances", Float) = 0.08

        [Header(Palette Additionnelle _ Mode VertexPaletteRGB uniquement)]
        _PaintColorG ("Pigment 2 (Canal Vert)", Color) = (0.38, 0.56, 0.28, 1)
        _PaintColorGAlt ("Pigment 2 Nuance", Color) = (0.44, 0.60, 0.21, 1)
        _PaintColorB ("Pigment 3 (Canal Bleu)", Color) = (0.45, 0.36, 0.28, 1)
        _PaintColorBAlt ("Pigment 3 Nuance", Color) = (0.50, 0.34, 0.24, 1)
        _PaintColorA ("Pigment 4 (Canal Alpha)", Color) = (0.42, 0.52, 0.70, 1)
        _PaintColorAAlt ("Pigment 4 Nuance", Color) = (0.55, 0.62, 0.74, 1)
        [Toggle] _DefaultBlackMesh ("Mesh Noir par defaut (Sinon Blanc)", Float) = 0

        [Header(Dilution et Intensite au Centre)]
        _PigmentDensity ("Densite Moyenne", Range(0.1, 1.5)) = 0.80
        _InnerVariation ("Contraste Dilution Interne", Range(0.0, 1.5)) = 0.85
        _DryPockets ("Zones Tres Diluees (Eau Pure)", Range(0.0, 1.0)) = 0.45
        _StainThreshold ("Seuil d Apparition de la Tache", Range(0.02, 0.6)) = 0.3
        _IntensityResponse ("Reponse a l Intensite Peinte", Range(0.3, 3.0)) = 1.0

        [Header(Textures Pinceau et Eau en Triplanar)]
        _BrushTex ("Texture Grunge / Eau (N&B Seamless)", 2D) = "gray" {}
        _TexScale ("Echelle Texture", Float) = 0.08
        _EdgeDistortion ("Dechirure / Bavure des Bords", Range(0.0, 1.0)) = 0.30

        [Header(Cerne d Eau (Edge Darkening))]
        _EdgeSharpness ("Fondu Fibre Papier (Bord)", Range(0.002, 0.15)) = 0.02
        _EdgeWidth ("Largeur du Cerne", Range(0.01, 0.5)) = 0.20
        _EdgeStrength ("Concentration Pigment au Bord", Range(0.0, 2.5)) = 1.25

        [Header(Atlas de Motifs (UV0) _ briques tuiles joints)]
        _PatternTex ("Atlas de Motifs (N&B, noir = motif)", 2D) = "white" {}
        _PatternPigment ("Motif module le Pigment", Range(0.0, 1.0)) = 0.0
        _PatternInk ("Motif trace a l Encre", Range(0.0, 1.0)) = 0.0
        _PatternContrast ("Nettete du Motif", Range(0.1, 3.0)) = 1.0

        [Space(10)]
        [Header(Ombres et Hachures _ Realtime et Baked)]
        [Toggle(_ENABLE_HATCHING)] _EnableHatching ("Activer Ombres et Hachures", Float) = 1
        _ShadowThreshold ("Seuil Entree d Ombre", Range(0.0, 1.0)) = 0.55
        _ShadowSoftness ("Douceur Transition Ombre", Range(0.01, 0.5)) = 0.15
        _BakedShadowThreshold ("Seuil Luminance Lightmap (Baked)", Range(0.1, 1.5)) = 0.65
        _ShadowWashColor ("Teinte Lavis d Ombre (Aquarelle)", Color) = (0.65, 0.68, 0.78, 1)
        _ShadowWashStrength ("Intensite Lavis d Ombre", Range(0.0, 1.0)) = 0.35

        [Space(5)]
        [Header(Occlusion Baked _ Lavis de Contact)]
        _AOWashColor ("Teinte du Lavis d Occlusion", Color) = (0.62, 0.50, 0.46, 1)
        _AOWashStrength ("Intensite Lavis d Occlusion", Range(0.0, 1.0)) = 0.6
        _AOReference ("Luminance Lightmap a Decouvert", Range(0.02, 1.0)) = 0.13
        _AOContrast ("Contraste Occlusion", Range(0.3, 4.0)) = 1.4
        _AOEdgeNoise ("Bord Irregulier du Lavis", Range(0.0, 1.0)) = 0.5

        [Space(5)]
        [Header(Reglages des Hachures)]
        [Toggle] _UseHatchTexture ("Utiliser Texture de Hachures (Sinon Procedural)", Float) = 0
        _HatchTex ("Texture Hachures (Traits Noirs sur Blanc)", 2D) = "white" {}
        _HatchColor ("Couleur des Hachures", Color) = (0.20, 0.15, 0.13, 1)
        _HatchStrength ("Intensite des Hachures", Range(0.0, 1.0)) = 0.75
        _HatchScale ("Densite / Echelle Hachures", Float) = 12.0
        _HatchAngle ("Angle des Hachures (Degres)", Range(0.0, 180.0)) = 45.0
        _HatchThickness ("Epaisseur des Traits Hachures", Range(0.05, 0.8)) = 0.32
        _HatchWobble ("Tremblement Manuel du Trait", Range(0.0, 1.0)) = 0.35
        [Toggle] _EnableCrossHatch ("Activer Hachures Croisees (Ombres Profondes)", Float) = 1

        [Space(10)]
        [Header(Contour _ Encre)]
        [KeywordEnum(Aucun, Texture, Coque)] _OUTLINE ("Type de Contour", Float) = 1
        _LineColor ("Couleur des Traits (Encre)", Color) = (0.18, 0.13, 0.11, 1)
        _LineStrength ("Intensite / Opacite des Traits", Range(0.0, 1.0)) = 0.90
        _LinePaperBreakup ("Usure du Trait par le Papier", Range(0.0, 1.0)) = 0.20
        [Header(Contour Texture (UV))]
        _LineTex ("Texture de Traits (Masque N&B)", 2D) = "white" {}
        [Toggle] _InvertLineMask ("Inverser Masque (Cocher si Traits Blancs sur Noir)", Float) = 0
        _LineContrast ("Nettete / Seuil du Trait", Range(0.1, 3.0)) = 1.0
        [Header(Contour Coque Inversee)]
        _OutlineWidth ("Epaisseur Coque (m, echelle de reference)", Range(0.0, 0.02)) = 0.002
        _OutlineWobble ("Tremblement de la Coque", Range(0.0, 1.0)) = 0.4
        [Toggle(_HULL_EXTRA)] _HullExtra ("Ajouter la Coque (silhouette) aux autres modes", Float) = 0

        [Space(10)]
        [Header(Options Test Sphere et Shape UV)]
        _TestCenter ("Position Tache Test (World XYZ)", Vector) = (0, 0, 0, 0)
        _TestRadius ("Rayon de la Flaque", Float) = 4.5
        _TestFalloff ("Etalement de l Eau", Range(0.1, 4.0)) = 1.8
        _ShapeTex ("Texture de Forme Aquarelle (N&B)", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Meme CBUFFER dans toutes les passes : condition du SRP Batcher.
        CBUFFER_START(UnityPerMaterial)
            float4 _PaperColor;
            float4 _GrainTex_ST;
            float _GrainScale;
            float _GrainRelief;
            float _GrainGranulation;
            float _GrainEdge;
            float4 _PaintColor;
            float4 _PaintColorAlt;
            float _ColorShiftStrength;
            float _ColorShiftScale;
            float4 _PaintColorG;
            float4 _PaintColorGAlt;
            float4 _PaintColorB;
            float4 _PaintColorBAlt;
            float4 _PaintColorA;
            float4 _PaintColorAAlt;
            float _DefaultBlackMesh;
            float _PigmentDensity;
            float _InnerVariation;
            float _DryPockets;
            float _StainThreshold;
            float _IntensityResponse;
            float _TexScale;
            float _EdgeDistortion;
            float _EdgeSharpness;
            float _EdgeWidth;
            float _EdgeStrength;

            float4 _PatternTex_ST;
            float _PatternPigment;
            float _PatternInk;
            float _PatternContrast;

            float _ShadowThreshold;
            float _ShadowSoftness;
            float _BakedShadowThreshold;
            float4 _ShadowWashColor;
            float _ShadowWashStrength;
            float4 _AOWashColor;
            float _AOWashStrength;
            float _AOReference;
            float _AOContrast;
            float _AOEdgeNoise;
            float _UseHatchTexture;
            float4 _HatchColor;
            float _HatchStrength;
            float _HatchScale;
            float _HatchAngle;
            float _HatchThickness;
            float _HatchWobble;
            float _EnableCrossHatch;

            float4 _LineTex_ST;
            float _InvertLineMask;
            float4 _LineColor;
            float _LineStrength;
            float _LineContrast;
            float _LinePaperBreakup;
            float _OutlineWidth;
            float _OutlineWobble;

            float4 _TestCenter;
            float _TestRadius;
            float _TestFalloff;
            float4 _ShapeTex_ST;
            float _BaseColorGain;
            float _BaseWashVariation;
            float _BaseInkLum;
            float _BaseInkSat;
            float _BaseInkSoft;
        CBUFFER_END

        // Globals : repere plateau (AquarelleBoardSpace, XP) et loupe (BoardZoomPan, Kit).
        float _AquaBoardOn;
        float4x4 _AquaBoardWorldToLocal;
        float _GMBoardClipOn;
        float4x4 _GMBoardClip;

        // Unites monde par unite du repere plateau (1 a l'echelle de reference).
        float AquaBoardScale()
        {
            if (_AquaBoardOn < 0.5) return 1.0;
            float3 c0 = float3(_AquaBoardWorldToLocal._m00, _AquaBoardWorldToLocal._m10, _AquaBoardWorldToLocal._m20);
            return 1.0 / max(1e-6, length(c0));
        }

        // Hors de la fenetre de la loupe : rien n'est dessine.
        void AquaBoardClip(float3 positionWS)
        {
            if (_GMBoardClipOn > 0.5)
            {
                float3 p = mul(_GMBoardClip, float4(positionWS, 1.0)).xyz;
                clip(1.0 - max(abs(p.x), abs(p.z)));
                clip(p.y + 1.0);
            }
        }
        ENDHLSL

        // =====================================================================
        // PASS 1 : RENDU PRINCIPAL (AQUARELLE + OMBRES HACHUREES + TRAITS)
        // =====================================================================
        Pass
        {
            Name "ForwardLitWatercolor"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _MASK_MODE_SPHERETEST _MASK_MODE_SHAPETEXTURE _MASK_MODE_VERTEXDIRECTCOLOR _MASK_MODE_VERTEXPALETTERGB _MASK_MODE_BASECOLOR
            #pragma shader_feature_local _TRI_SPACE_PLATEAU _TRI_SPACE_OBJET _TRI_SPACE_MONDE
            #pragma shader_feature_local_fragment _OUTLINE_AUCUN _OUTLINE_TEXTURE _OUTLINE_COQUE
            #pragma shader_feature_local_fragment _ENABLE_HATCHING
            // Global, pose par l'outil Vertex Paint d'Evabox (Editor seulement : jamais sur un materiau).
            #pragma shader_feature_fragment _DEBUG_RAW_VERTEX_COLOR

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float2 uv           : TEXCOORD0;
                float2 staticLightmapUV : TEXCOORD1;
                float4 color        : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float4 uvShapeLine  : TEXCOORD2;   // xy = _ShapeTex, zw = _LineTex
                float2 uvPattern    : TEXCOORD3;
                float3 triPos       : TEXCOORD4;   // position dans l'espace triplanar choisi
                float3 triNrm       : TEXCOORD5;
                float4 color        : COLOR;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 6);
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BrushTex);   SAMPLER(sampler_BrushTex);
            TEXTURE2D(_ShapeTex);   SAMPLER(sampler_ShapeTex);
            TEXTURE2D(_LineTex);    SAMPLER(sampler_LineTex);
            TEXTURE2D(_HatchTex);   SAMPLER(sampler_HatchTex);
            TEXTURE2D(_PatternTex); SAMPLER(sampler_PatternTex);
            TEXTURE2D(_GrainTex);   SAMPLER(sampler_GrainTex);
            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);

            // Encre lue dans la couleur de base : sombre ET peu saturee (les bruns fonces des bottes restent du pigment).
            float BaseInkMask(float3 c)
            {
                float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
                float sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
                float dark = 1.0 - smoothstep(_BaseInkLum - _BaseInkSoft, _BaseInkLum + _BaseInkSoft, lum);
                float grey = 1.0 - smoothstep(_BaseInkSat - 0.1, _BaseInkSat + 0.1, sat / max(0.05, max(c.r, max(c.g, c.b))));
                return dark * grey;
            }

            float3 TriBlend(float3 n)
            {
                float3 blend = pow(abs(n), 4.0);
                return blend / max(0.0001, dot(blend, float3(1.0, 1.0, 1.0)));
            }

            float SampleTriplanarBrush(float3 p, float3 blend, float scale)
            {
                float x = SAMPLE_TEXTURE2D(_BrushTex, sampler_BrushTex, p.zy * scale).r;
                float y = SAMPLE_TEXTURE2D(_BrushTex, sampler_BrushTex, p.xz * scale).r;
                float z = SAMPLE_TEXTURE2D(_BrushTex, sampler_BrushTex, p.xy * scale).r;
                return x * blend.x + y * blend.y + z * blend.z;
            }

            // Grain de papier : x = hauteur (1 = sommet), y = relief eclaire (0.5 = neutre).
            float2 SampleTriplanarGrain(float3 p, float3 blend, float scale)
            {
                float2 x = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, p.zy * scale).rg;
                float2 y = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, p.xz * scale).rg;
                float2 z = SAMPLE_TEXTURE2D(_GrainTex, sampler_GrainTex, p.xy * scale).rg;
                return x * blend.x + y * blend.y + z * blend.z;
            }

            float2 Rotate2D(float2 uv, float angleRad)
            {
                float s = sin(angleRad);
                float c = cos(angleRad);
                return float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);
            }

            float ProceduralHatchTriplanar(float3 p, float3 blend, float scale, float angleDeg, float thickness, float wobbleNoise)
            {
                float rad = radians(angleDeg);
                float wobble = (wobbleNoise - 0.5) * _HatchWobble * 0.6;
                float2 pX = Rotate2D(p.zy * scale, rad);
                float2 pY = Rotate2D(p.xz * scale, rad);
                float2 pZ = Rotate2D(p.xy * scale, rad);
                float waveX = abs(frac(pX.x + wobble) * 2.0 - 1.0);
                float waveY = abs(frac(pY.x + wobble) * 2.0 - 1.0);
                float waveZ = abs(frac(pZ.x + wobble) * 2.0 - 1.0);
                float aa = 0.08;
                float lineX = 1.0 - smoothstep(thickness - aa, thickness + aa, waveX);
                float lineY = 1.0 - smoothstep(thickness - aa, thickness + aa, waveY);
                float lineZ = 1.0 - smoothstep(thickness - aa, thickness + aa, waveZ);
                return lineX * blend.x + lineY * blend.y + lineZ * blend.z;
            }

            float SampleTriplanarHatchTex(float3 p, float3 blend, float scale, float angleDeg)
            {
                float rad = radians(angleDeg);
                float x = SAMPLE_TEXTURE2D(_HatchTex, sampler_HatchTex, Rotate2D(p.zy * scale, rad)).r;
                float y = SAMPLE_TEXTURE2D(_HatchTex, sampler_HatchTex, Rotate2D(p.xz * scale, rad)).r;
                float z = SAMPLE_TEXTURE2D(_HatchTex, sampler_HatchTex, Rotate2D(p.xy * scale, rad)).r;
                return 1.0 - (x * blend.x + y * blend.y + z * blend.z);
            }

            // densityMul : modulation du pigment par l'atlas de motifs (1 = sans effet).
            float3 ComputeWatercolorLayer(float rawMask, float3 basePigment, float3 altPigment, float organicNoise,
                                          float texMedium, float innerDilution, float colorBlendMask, float densityMul)
            {
                float amount = saturate(rawMask);
                float edgeActivity = saturate(amount * 2.5);
                float waterField = amount + organicNoise * _EdgeDistortion * edgeActivity;

                // Contour de la tache : la ou la peinture depasse le seuil.
                float threshold = _StainThreshold;
                float stainMask = smoothstep(threshold - _EdgeSharpness, threshold + _EdgeSharpness, waterField);

                // Charge en pigment : proportionnelle a ce qui a ete peint (1 = peinture a fond).
                // Peindre avec peu de force ou peu de pigment donne un lavis clair, pas un aplat.
                float load = pow(saturate((waterField - threshold) / max(0.01, 1.0 - threshold)), _IntensityResponse);

                float distInside = max(0.0, waterField - threshold);
                float rawRing = exp(-distInside / max(0.005, _EdgeWidth * 0.35)) * stainMask;
                float brokenRing = rawRing * smoothstep(0.2, 0.85, texMedium) * _EdgeStrength * lerp(0.35, 1.0, load);

                float3 pigmentCol = lerp(basePigment, altPigment, colorBlendMask * _ColorShiftStrength);
                float thickness = max(0.05, _PigmentDensity * innerDilution * densityMul * load + brokenRing) * stainMask;

                float3 transmittance = pow(clamp(pigmentCol, 0.02, 0.99), thickness * 1.5);
                return lerp(float3(1.0, 1.0, 1.0), transmittance, stainMask);
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS   = normInputs.normalWS;
                output.uvShapeLine = float4(TRANSFORM_TEX(input.uv, _ShapeTex), TRANSFORM_TEX(input.uv, _LineTex));
                output.uvPattern  = TRANSFORM_TEX(input.uv, _PatternTex);
                output.color      = input.color;

                #if defined(_TRI_SPACE_OBJET)
                    // Objet : colle a l'objet, mis a l'echelle de l'objet (pas d'etirement si echelle non
                    // uniforme) puis ramene a l'echelle de reference du plateau (densite constante au zoom).
                    float4x4 m = GetObjectToWorldMatrix();
                    float3 objScale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
                    output.triPos = input.positionOS.xyz * objScale / AquaBoardScale();
                    output.triNrm = input.normalOS;
                #elif defined(_TRI_SPACE_PLATEAU)
                    if (_AquaBoardOn > 0.5)
                    {
                        output.triPos = mul(_AquaBoardWorldToLocal, float4(posInputs.positionWS, 1.0)).xyz;
                        output.triNrm = mul((float3x3)_AquaBoardWorldToLocal, normInputs.normalWS);
                    }
                    else
                    {
                        output.triPos = posInputs.positionWS;
                        output.triNrm = normInputs.normalWS;
                    }
                #else
                    output.triPos = posInputs.positionWS;
                    output.triNrm = normInputs.normalWS;
                #endif

                OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
                OUTPUT_SH(output.normalWS, output.vertexSH);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                AquaBoardClip(input.positionWS);

                #if defined(_DEBUG_RAW_VERTEX_COLOR)
                    return half4(input.color.rgb, 1.0);
                #endif

                float3 normalWS = normalize(input.normalWS);
                float3 triP = input.triPos;
                float3 triB = TriBlend(normalize(input.triNrm));

                // 1. TEXTURES D'EAU (espace triplanar choisi)
                float texMacro  = SampleTriplanarBrush(triP + float3(11.3, 4.7, 8.1), triB, _ColorShiftScale);
                float texLarge  = SampleTriplanarBrush(triP, triB, _TexScale);
                float texMedium = SampleTriplanarBrush(triP + float3(3.7, 1.2, 5.4), triB, _TexScale * 2.7);
                float texFine   = SampleTriplanarBrush(triP, triB, _TexScale * 7.5);

                float organicNoise = (texLarge * 0.55 + texMedium * 0.30 + texFine * 0.15) - 0.5;
                float colorBlendMask = smoothstep(0.25, 0.75, texMacro * 0.65 + texMedium * 0.35);

                float washPattern = texLarge * 0.6 + texMacro * 0.4;
                float waterWash = smoothstep(0.5 - _DryPockets * 0.4, 0.9, washPattern);
                float innerDilution = lerp(1.0, lerp(0.25, 1.45, waterWash), _InnerVariation);

                // Atlas de motifs : 1 = motif (brique, tuile, joint), 0 = fond.
                float pattern = 1.0 - SAMPLE_TEXTURE2D(_PatternTex, sampler_PatternTex, input.uvPattern).r;
                pattern = saturate(pow(max(0.0, pattern), 1.0 / max(0.1, _PatternContrast)));
                float densityMul = lerp(1.0, lerp(0.45, 1.6, pattern), _PatternPigment);

                // Grain du papier : le pigment se depose dans les creux, les bords de tache s'y accrochent.
                float2 grain = SampleTriplanarGrain(triP, triB, _TexScale * _GrainScale);
                densityMul *= lerp(1.0, lerp(1.55, 0.6, grain.x), _GrainGranulation);
                organicNoise += (grain.x - 0.5) * 0.6 * _GrainEdge;

                float3 totalTransmittance = float3(1.0, 1.0, 1.0);

                // 2. COUCHES D'AQUARELLE
                #if defined(_MASK_MODE_VERTEXDIRECTCOLOR)
                    float distFromWhite = 1.0 - min(input.color.r, min(input.color.g, input.color.b));
                    float alphaPresence = 1.0 - input.color.a;
                    float paintAmount = saturate(max(distFromWhite, alphaPresence));
                    float3 pureBrushColor = (paintAmount > 0.01) ? saturate(1.0 - (1.0 - input.color.rgb) / paintAmount) : float3(1, 1, 1);
                    float3 autoAltColor = saturate(pureBrushColor * float3(1.08, 1.12, 0.82));
                    totalTransmittance = ComputeWatercolorLayer(paintAmount, pureBrushColor, autoAltColor, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);

                #elif defined(_MASK_MODE_BASECOLOR)
                    float3 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvShapeLine.zw).rgb;
                    float baseInk = BaseInkMask(baseCol);
                    // La couleur de la texture EST la teinte du lavis (pas de pigment pur reconstruit : il sature).
                    // L'aquarelle la fait seulement varier autour : dilution, granulation, cerne au bord, nuance.
                    float baseAmount = saturate((1.0 - min(baseCol.r, min(baseCol.g, baseCol.b))) * _BaseColorGain);
                    float baseField = baseAmount + organicNoise * _EdgeDistortion * saturate(baseAmount * 2.5);
                    float baseStain = smoothstep(_StainThreshold - _EdgeSharpness, _StainThreshold + _EdgeSharpness, baseField);
                    float baseRing = exp(-max(0.0, baseField - _StainThreshold) / max(0.005, _EdgeWidth * 0.35)) * baseStain
                                   * smoothstep(0.2, 0.85, texMedium) * _EdgeStrength * 0.35;
                    float baseThick = lerp(1.0, innerDilution, _BaseWashVariation) * lerp(1.0, densityMul, _BaseWashVariation) + baseRing;
                    float3 baseTint = lerp(baseCol, saturate(baseCol * float3(1.05, 1.07, 0.9)), colorBlendMask * _ColorShiftStrength);
                    totalTransmittance = lerp(float3(1, 1, 1), pow(clamp(baseTint, 0.02, 1.0), baseThick), baseStain);

                #elif defined(_MASK_MODE_VERTEXPALETTERGB)
                    float4 masks = (_DefaultBlackMesh > 0.5) ? input.color : (1.0 - input.color);
                    if (masks.r > 0.01)
                        totalTransmittance *= ComputeWatercolorLayer(masks.r, _PaintColor.rgb, _PaintColorAlt.rgb, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);
                    if (masks.g > 0.01)
                    {
                        totalTransmittance *= ComputeWatercolorLayer(masks.g, _PaintColorG.rgb, _PaintColorGAlt.rgb, -organicNoise, 1.0 - texMedium, innerDilution, colorBlendMask, densityMul);
                    }
                    if (masks.b > 0.01)
                    {
                        totalTransmittance *= ComputeWatercolorLayer(masks.b, _PaintColorB.rgb, _PaintColorBAlt.rgb, organicNoise * 0.8, texLarge, innerDilution, colorBlendMask, densityMul);
                    }
                    // Pigment 4 sur l'alpha (blanc opaque = vierge, comme les autres canaux).
                    if (masks.a > 0.01)
                        totalTransmittance *= ComputeWatercolorLayer(masks.a, _PaintColorA.rgb, _PaintColorAAlt.rgb, -organicNoise * 0.8, 1.0 - texLarge, innerDilution, 1.0 - colorBlendMask, densityMul);

                #elif defined(_MASK_MODE_SHAPETEXTURE)
                    float baseMask = SAMPLE_TEXTURE2D(_ShapeTex, sampler_ShapeTex, input.uvShapeLine.xy).r;
                    totalTransmittance = ComputeWatercolorLayer(baseMask, _PaintColor.rgb, _PaintColorAlt.rgb, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);

                #else
                    float dist = distance(input.positionWS, _TestCenter.xyz);
                    float baseMask = saturate(1.0 - (dist - _TestRadius) / max(0.05, _TestFalloff));
                    totalTransmittance = ComputeWatercolorLayer(baseMask, _PaintColor.rgb, _PaintColorAlt.rgb, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);
                #endif

                // Relief du grain sur le papier ET sur la peinture (la lumiere accroche les dents du papier).
                float3 finalColor = _PaperColor.rgb * totalTransmittance * (1.0 + (grain.y - 0.5) * 0.5 * _GrainRelief);

                // 2b. LAVIS D'OCCLUSION (lightmap) : le pigment s'accumule dans les recoins et au pied des
                // objets, comme l'eau qui stagne. En Shadowmask la lightmap ne porte que l'indirect + l'AO
                // (l'ombre du soleil est dans le shadowmask) : on lit donc l'occlusion seule.
                #if defined(LIGHTMAP_ON)
                    float3 aoGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, normalWS);
                    float aoLum = dot(aoGI, float3(0.2126, 0.7152, 0.0722));
                    float aoOpen = saturate(aoLum / max(0.01, _AOReference) + organicNoise * 0.35 * _AOEdgeNoise + (grain.x - 0.5) * 0.25 * _AOEdgeNoise);
                    float aoPool = pow(1.0 - aoOpen, _AOContrast) * _AOWashStrength;
                    finalColor *= lerp(float3(1.0, 1.0, 1.0), _AOWashColor.rgb, aoPool);
                #endif

                // 3. OMBRES ET HACHURES
                #if defined(_ENABLE_HATCHING)
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                    half4 shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
                    Light mainLight = GetMainLight(shadowCoord, input.positionWS, shadowMask);

                    float NdotL = saturate(dot(normalWS, mainLight.direction));
                    float directLit = NdotL * mainLight.shadowAttenuation;

                    #if defined(LIGHTMAP_ON) && defined(SHADOWS_SHADOWMASK)
                        // Shadowmask : soleil direct + ombre baked du shadowmask ; l'occlusion est traitee au 2b.
                        float lightFactor = directLit;
                    #elif defined(LIGHTMAP_ON)
                        float3 bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, normalWS);
                        float bakedLum = dot(bakedGI, float3(0.2126, 0.7152, 0.0722));
                        float bakedFactor = saturate(bakedLum / max(0.05, _BakedShadowThreshold));
                        float lightFactor = min(bakedFactor, (mainLight.shadowAttenuation < 0.99) ? directLit : bakedFactor);
                    #else
                        float lightFactor = directLit;
                    #endif

                    #ifdef _ADDITIONAL_LIGHTS
                        uint pixelLightCount = GetAdditionalLightsCount();
                        for (uint lightIndex = 0u; lightIndex < pixelLightCount; ++lightIndex)
                        {
                            Light addLight = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                            float addNdotL = saturate(dot(normalWS, addLight.direction));
                            lightFactor += addNdotL * addLight.distanceAttenuation * addLight.shadowAttenuation;
                        }
                        lightFactor = saturate(lightFactor);
                    #endif

                    float perturbedLight = lightFactor + organicNoise * 0.12;
                    float shadowAmount = 1.0 - smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, perturbedLight);
                    float deepShadowAmount = 1.0 - smoothstep(0.05, _ShadowThreshold * 0.55, perturbedLight);

                    if (shadowAmount > 0.005)
                    {
                        float3 shadowWash = lerp(float3(1.0, 1.0, 1.0), _ShadowWashColor.rgb, shadowAmount * _ShadowWashStrength);
                        finalColor *= shadowWash;

                        float hatch1 = 0.0;
                        float hatch2 = 0.0;
                        if (_UseHatchTexture > 0.5)
                        {
                            hatch1 = SampleTriplanarHatchTex(triP, triB, _HatchScale * 0.1, _HatchAngle);
                            if (_EnableCrossHatch > 0.5)
                                hatch2 = SampleTriplanarHatchTex(triP, triB, _HatchScale * 0.1, _HatchAngle + 75.0);
                        }
                        else
                        {
                            hatch1 = ProceduralHatchTriplanar(triP, triB, _HatchScale, _HatchAngle, _HatchThickness, texMedium);
                            if (_EnableCrossHatch > 0.5)
                                hatch2 = ProceduralHatchTriplanar(triP + float3(1.3, 2.1, 0.7), triB, _HatchScale * 1.15, _HatchAngle + 70.0, _HatchThickness * 0.85, texLarge);
                        }

                        float paperBreak = smoothstep(0.15, 0.65, texFine);
                        float combinedHatch = saturate(hatch1 * shadowAmount + hatch2 * deepShadowAmount);
                        float finalHatchMask = saturate(combinedHatch * lerp(0.65, 1.0, paperBreak) * _HatchStrength);
                        finalColor = lerp(finalColor, _HatchColor.rgb, finalHatchMask);
                    }
                #endif

                // 4. ENCRE : motif de l'atlas, puis contour texture (UV)
                float paperErosion = lerp(1.0, smoothstep(0.15, 0.75, texFine), _LinePaperBreakup);
                float inkAlpha = pattern * _PatternInk;

                #if defined(_OUTLINE_TEXTURE)
                    float rawLineSample = SAMPLE_TEXTURE2D(_LineTex, sampler_LineTex, input.uvShapeLine.zw).r;
                    float lineMask = (_InvertLineMask > 0.5) ? rawLineSample : (1.0 - rawLineSample);
                    lineMask = saturate(pow(max(0.0, lineMask), 1.0 / max(0.1, _LineContrast)));
                    inkAlpha = max(inkAlpha, lineMask);
                #endif
                #if defined(_MASK_MODE_BASECOLOR)
                    inkAlpha = max(inkAlpha, baseInk);
                #endif

                finalColor = lerp(finalColor, _LineColor.rgb, saturate(inkAlpha * paperErosion * _LineStrength));
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2 : CONTOUR EN COQUE INVERSEE (actif seulement en mode Coque)
        // Faces arriere extrudees le long de la normale. Sur une arete vive a normales
        // separees, la coque s'ouvre : lisser les normales du mesh ou elargir le chanfrein.
        // =====================================================================
        Pass
        {
            Name "OutlineHull"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag
            #pragma shader_feature_local _OUTLINE_AUCUN _OUTLINE_TEXTURE _OUTLINE_COQUE
            #pragma shader_feature_local _HULL_EXTRA
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            Varyings OutlineVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                #if defined(_OUTLINE_COQUE) || defined(_HULL_EXTRA)
                    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                    float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                    // Tremblement stable (par position objet) : trait a main levee, pas de scintillement.
                    float wobble = lerp(1.0, 0.4 + 1.2 * Hash13(input.positionOS.xyz * 97.0), _OutlineWobble);
                    positionWS += normalWS * _OutlineWidth * wobble * AquaBoardScale();
                    output.positionWS = positionWS;
                    output.positionCS = TransformWorldToHClip(positionWS);
                #else
                    output.positionCS = float4(2.0, 2.0, 2.0, 1.0); // hors champ : rien n'est rasterise
                #endif
                return output;
            }

            half4 OutlineFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                AquaBoardClip(input.positionWS);
                return half4(lerp(_PaperColor.rgb, _LineColor.rgb, _LineStrength), 1.0);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 3 : SHADOW CASTER
        // =====================================================================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 4 : DEPTH ONLY
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                AquaBoardClip(input.positionWS);
                return 0;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 5 : META (bake des lightmaps). Albedo = papier teinte par les pigments du vertex
        // paint (approximation : le rebond colore de la terre cuite et de l'herbe sur le papier).
        // =====================================================================
        Pass
        {
            Name "Meta"
            Tags { "LightMode"="Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex MetaVert
            #pragma fragment MetaFrag
            #pragma shader_feature_local _MASK_MODE_SPHERETEST _MASK_MODE_SHAPETEXTURE _MASK_MODE_VERTEXDIRECTCOLOR _MASK_MODE_VERTEXPALETTERGB _MASK_MODE_BASECOLOR
            #pragma shader_feature EDITOR_VISUALIZATION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv0        : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                float2 uv2        : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv0        : TEXCOORD3;
            #ifdef EDITOR_VISUALIZATION
                float2 VizUV      : TEXCOORD1;
                float4 LightCoord : TEXCOORD2;
            #endif
            };

            Varyings MetaVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionCS = UnityMetaVertexPosition(input.positionOS.xyz, input.uv1, input.uv2);
                output.color = input.color;
                output.uv0 = TRANSFORM_TEX(input.uv0, _LineTex);
            #ifdef EDITOR_VISUALIZATION
                UnityEditorVizData(input.positionOS.xyz, input.uv0, input.uv1, input.uv2, output.VizUV, output.LightCoord);
            #endif
                return output;
            }

            half4 MetaFrag(Varyings input) : SV_Target
            {
                float3 albedo = _PaperColor.rgb;
                #if defined(_MASK_MODE_VERTEXPALETTERGB)
                    float4 m = (_DefaultBlackMesh > 0.5) ? input.color : (1.0 - input.color);
                    m = saturate(m) * 0.8;
                    albedo *= lerp(1.0, _PaintColor.rgb,  m.r);
                    albedo *= lerp(1.0, _PaintColorG.rgb, m.g);
                    albedo *= lerp(1.0, _PaintColorB.rgb, m.b);
                    albedo *= lerp(1.0, _PaintColorA.rgb, m.a);
                #elif defined(_MASK_MODE_VERTEXDIRECTCOLOR)
                    albedo *= lerp(float3(1, 1, 1), input.color.rgb, 1.0 - input.color.a);
                #elif defined(_MASK_MODE_BASECOLOR)
                    albedo *= lerp(float3(1, 1, 1), SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).rgb, 0.8);
                #endif

                MetaInput metaInput = (MetaInput)0;
                metaInput.Albedo = albedo;
                metaInput.Emission = 0;
            #ifdef EDITOR_VISUALIZATION
                metaInput.VizUV = input.VizUV;
                metaInput.LightCoord = input.LightCoord;
            #endif
                return UnityMetaFragment(metaInput);
            }
            ENDHLSL
        }
    }
}
