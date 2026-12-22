// DA Aquarelle (pack Runtime/DA/Aquarelle du paquet MRKit) : papier Canson, trait crayon / encre, touches d'aquarelle.
// (instancing + Single Pass Instanced, SRP Batcher). Ne depend d'aucune XP. Doc : ../README.md et ../Documentation~/.
//
// Inspecteur : AquarelleShaderGUI (../Editor) range les reglages par sections et ne montre que ceux du mode choisi ;
// il pose aussi les mots-cles du mode de peinture (_MASK_MODE_*).
//
// Modes de peinture :
//  - Aplat               : une couleur unie (_PaintColor), quantite _FlatAmount (0 = papier nu). Blocking, papier.
//  - Couleur libre       : couleur des sommets telle quelle (mode « couleur libre » du Vertex Paint d'Evabox).
//  - Palette 4 pigments  : vertex paint, un pigment par canal (masque = 1 - couleur : blanc = papier vierge).
//  - Texture couleur     : persos Tripo, la texture porte traits ET couleurs (pixels sombres peu satures = encre).
// Encre : Aucun / Texture (_LineTex en UV) / Coque inversee (passe Cull Front), coque ajoutable aux autres modes.
// Triplanar (pinceau, grain, hachures) : Plateau (repere publie par le projet) / Objet / Monde. Objet + "Pose de repos" :
// position et normale de repos lues dans UV2 / UV3 (personnage anime : les textures ne glissent pas avec le skinning).
// Globales : _AquaBoardOn / _AquaBoardWorldToLocal (repere plateau), _GMBoardClipOn / _GMBoardClip (loupe du Kit),
// _DEBUG_RAW_VERTEX_COLOR (vue brute de l'outil Vertex Paint d'Evabox).
// Nettoye le 2026-12-08 : modes SphereTest (devenu Aplat) et ShapeTexture, atlas de motifs, texture de hachures,
// options « mesh noir » et « inverser le masque » retires (aucun materiau ne s'en servait).
Shader "GodMode/DA/Aquarelle"
{
    Properties
    {
        // Mode de peinture : mots-cles poses par AquarelleShaderGUI (valeurs gardees : 0, 2, 3, 4).
        [Enum(Aplat, 0, CouleurLibre, 2, Palette4Pigments, 3, TextureCouleur, 4)] _MASK_MODE ("Mode de peinture", Float) = 3

        // Couleurs
        _PaintColor ("Pigment 1 (aplat, ou canal R)", Color) = (0.88, 0.42, 0.25, 1)
        _PaintColorAlt ("Pigment 1 : nuance", Color) = (0.94, 0.68, 0.30, 1)
        _PaintColorG ("Pigment 2 (canal G)", Color) = (0.38, 0.56, 0.28, 1)
        _PaintColorGAlt ("Pigment 2 : nuance", Color) = (0.44, 0.60, 0.21, 1)
        _PaintColorB ("Pigment 3 (canal B)", Color) = (0.45, 0.36, 0.28, 1)
        _PaintColorBAlt ("Pigment 3 : nuance", Color) = (0.50, 0.34, 0.24, 1)
        _PaintColorA ("Pigment 4 (canal A)", Color) = (0.42, 0.52, 0.70, 1)
        _PaintColorAAlt ("Pigment 4 : nuance", Color) = (0.55, 0.62, 0.74, 1)
        _FlatAmount ("Quantite de pigment", Range(0.0, 1.0)) = 1.0
        _ColorShiftStrength ("Melange des nuances", Range(0.0, 1.0)) = 0.55
        _ColorShiftScale ("Taille des nuances", Float) = 0.08

        // Texture couleur (persos)
        _BaseMap ("Texture couleur (traits + couleurs)", 2D) = "white" {}
        _BaseColorGain ("Seuil : couleur qui fait tache", Range(0.5, 3.0)) = 1.6
        _BaseWashVariation ("Variation aquarelle", Range(0.0, 1.0)) = 0.6
        _BaseInkLum ("Encre : luminance max", Range(0.0, 0.6)) = 0.30
        _BaseInkSat ("Encre : saturation max", Range(0.0, 1.0)) = 0.45
        _BaseInkSoft ("Encre : douceur du seuil", Range(0.005, 0.2)) = 0.06
        // Texture couleur projetee en triplanar (espace triplanar choisi) au lieu des UV : surfaces sans UV utiles ou
        // tres grandes (ciel en sphere : pas d'etirement aux poles). La texture doit se raccorder (tuile).
        [Toggle(_BASEMAP_TRIPLANAR)] _BaseMapTriplanar ("Texture couleur en triplanar (sans UV)", Float) = 0
        _BaseMapTriScale ("Taille triplanar de la texture couleur (repetitions par unite)", Float) = 1.0
        // Anti-repetition : un second tirage de la meme tuile (tourne, autre echelle) se mele au premier par grandes zones.
        _BaseMapTriBreakup ("Casser la repetition", Range(0.0, 1.0)) = 0.0
        // Pigments du vertex paint (4 canaux, comme le mode palette) poses PAR-DESSUS la texture couleur : la texture
        // donne la matiere, le vertex paint la composition a grande echelle (ex. ciel : zones plus chargees, plages claires).
        [Toggle(_BASE_VERTEX_PALETTE)] _BaseVertexPalette ("Pigments des sommets par-dessus la texture", Float) = 0

        // Papier
        _PaperColor ("Couleur du papier", Color) = (0.97, 0.95, 0.90, 1)
        _GrainTex ("Grain (R hauteur, G relief eclaire)", 2D) = "gray" {}
        _GrainScale ("Finesse du grain", Range(0.5, 40.0)) = 10.0
        _GrainRelief ("Relief du grain", Range(0.0, 1.0)) = 0.45
        _GrainGranulation ("Pigment dans les creux", Range(0.0, 1.0)) = 0.5
        _GrainEdge ("Bords dechires par le grain", Range(0.0, 1.0)) = 0.35

        // Tache d'aquarelle
        _PigmentDensity ("Densite du pigment", Range(0.1, 1.5)) = 0.80
        _InnerVariation ("Contraste de dilution", Range(0.0, 1.5)) = 0.85
        _DryPockets ("Zones d'eau pure", Range(0.0, 1.0)) = 0.45
        _StainThreshold ("Seuil d'apparition", Range(0.02, 0.6)) = 0.3
        _IntensityResponse ("Reponse a l'intensite peinte", Range(0.3, 3.0)) = 1.0
        _BrushTex ("Texture pinceau / eau (N&B)", 2D) = "gray" {}
        _TexScale ("Echelle du pinceau", Float) = 0.08
        _EdgeDistortion ("Bavure des bords", Range(0.0, 1.0)) = 0.30
        _EdgeSharpness ("Fondu du bord", Range(0.002, 0.15)) = 0.02
        _EdgeWidth ("Largeur du cerne", Range(0.01, 0.5)) = 0.20
        _EdgeStrength ("Pigment au bord (cerne)", Range(0.0, 2.5)) = 1.25

        // Encre
        [KeywordEnum(Aucun, Texture, Coque)] _OUTLINE ("Contour", Float) = 1
        _LineColor ("Couleur de l'encre", Color) = (0.18, 0.13, 0.11, 1)
        _LineStrength ("Opacite de l'encre", Range(0.0, 1.0)) = 0.90
        _LinePaperBreakup ("Usure par le papier", Range(0.0, 1.0)) = 0.20
        _LineTex ("Traits (noir sur blanc, UV0)", 2D) = "white" {}
        _LineContrast ("Nettete du trait", Range(0.1, 3.0)) = 1.0
        [Toggle(_HULL_EXTRA)] _HullExtra ("Ajouter la coque (silhouette)", Float) = 0
        _OutlineWidth ("Epaisseur de la coque (m)", Range(0.0, 0.02)) = 0.002
        _OutlineWobble ("Tremblement de la coque", Range(0.0, 1.0)) = 0.4

        // Ombres et hachures
        [Toggle(_ENABLE_HATCHING)] _EnableHatching ("Ombres et hachures", Float) = 1
        _ShadowThreshold ("Seuil d'ombre", Range(0.0, 1.0)) = 0.55
        _ShadowSoftness ("Douceur de l'ombre", Range(0.01, 0.5)) = 0.15
        _ShadowWashColor ("Lavis d'ombre : teinte", Color) = (0.65, 0.68, 0.78, 1)
        _ShadowWashStrength ("Lavis d'ombre : intensite", Range(0.0, 1.0)) = 0.35
        _HatchColor ("Hachures : couleur", Color) = (0.20, 0.15, 0.13, 1)
        _HatchStrength ("Hachures : intensite", Range(0.0, 1.0)) = 0.75
        _HatchScale ("Hachures : densite", Float) = 12.0
        _HatchAngle ("Hachures : angle", Range(0.0, 180.0)) = 45.0
        _HatchThickness ("Hachures : epaisseur", Range(0.05, 0.8)) = 0.32
        _HatchWobble ("Hachures : tremblement", Range(0.0, 1.0)) = 0.35
        [Toggle] _IgnoreBoardClip ("Hors decoupe du plateau (guides autour de la table)", Float) = 0
        _Fade ("Fondu (1 = visible, 0 = efface ; tramage ecran, pilote par le code)", Range(0.0, 1.0)) = 1.0
        [HideInInspector] _StateTint ("Teinte d'etat (multiplie la couleur finale, posee par StateTarget)", Color) = (1, 1, 1, 1)
        // Apparition « dissous aquarelle » (pilotee par le code, bloc de proprietes par renderer) : la couleur s'etale
        // depuis une direction de l'objet, bord irregulier, front mouille plus charge en pigment. 1 = visible (aucun cout).
        _Reveal ("Apparition : avancee (1 = visible, 0 = efface)", Range(0.0, 1.0)) = 1.0
        _RevealDir ("Apparition : direction de depart (repere objet)", Vector) = (0, 1, 0, 0)
        _RevealNoise ("Apparition : irregularite du bord", Range(0.0, 1.0)) = 0.45
        _RevealNoiseScale ("Apparition : taille des bavures", Range(0.5, 12.0)) = 3.5
        _RevealEdge ("Apparition : largeur du front mouille", Range(0.005, 0.3)) = 0.07
        _RevealEdgeDarken ("Apparition : pigment au front", Range(0.0, 1.0)) = 0.5
        [ToggleUI] _EnableCrossHatch ("Hachures croisees (ombre profonde)", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Decoupe par l'alpha de la texture couleur (anneau, feuillage)", Float) = 0
        _Cutoff ("Seuil de decoupe", Range(0.0, 1.0)) = 0.5
        _BakedShadowThreshold ("Lumière cuite (lightmap sans shadowmask, light probes) : seuil d'ombre", Range(0.1, 1.5)) = 0.65

        // Occlusion (lightmap)
        _AOWashColor ("Lavis d'occlusion : teinte", Color) = (0.62, 0.50, 0.46, 1)
        _AOWashStrength ("Lavis d'occlusion : intensite", Range(0.0, 1.0)) = 0.6
        _AOReference ("Luminance a decouvert", Range(0.02, 1.0)) = 0.13
        _AOContrast ("Contraste", Range(0.3, 4.0)) = 1.4
        _AOEdgeNoise ("Bord irregulier", Range(0.0, 1.0)) = 0.5

        // Espace des textures triplanar
        [KeywordEnum(Plateau, Objet, Monde)] _TRI_SPACE ("Espace triplanar", Float) = 0
        // Objet + personnage anime : position et normale de repos lues dans UV2 / UV3 (ecrites par l'outil qui
        // produit le maillage, ex. Tripo Forge d'Evabox), sinon le skinning fait glisser les textures sur le corps
        [Toggle(_TRI_REST)] _TriRest ("Pose de repos (UV2 / UV3, maillage anime)", Float) = 0

        // Faces affichees : Back = recto seul (defaut), Off = double face (surface sans epaisseur vue des deux
        // cotes, ex. socle plat). Aucun cout de calcul en plus : seules les faces vues sont dessinees ; au verso
        // la normale est retournee dans le fragment (eclairage et hachures justes).
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Faces affichees", Float) = 2

        // Battement d'ailes (oiseaux en vol : avant = +Z, ailes le long de X)
        [Toggle(_FLAP)] _Flap ("Battement d'ailes", Float) = 0
        _FlapSpeed ("Vitesse (rad/s)", Float) = 11
        _FlapAngle ("Angle (rad)", Range(0, 1.2)) = 0.55
        _GlideCycle ("Alternance battement / plane (rad/s)", Float) = 0.6
        _BodyHalf ("Demi-largeur du corps (objet)", Float) = 0.04
        _WingHalfSpan ("Demi-envergure (objet)", Float) = 0.5
        [HideInInspector] _Phase ("Phase (par oiseau, posee par BirdFlocks)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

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
            float _FlatAmount;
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
            float4 _HatchColor;
            float _HatchStrength;
            float _HatchScale;
            float _HatchAngle;
            float _HatchThickness;
            float _HatchWobble;
            float _IgnoreBoardClip;
            float _Fade;
            float _Reveal;
            float4 _RevealDir;
            float _RevealNoise;
            float _RevealNoiseScale;
            float _RevealEdge;
            float _RevealEdgeDarken;
            float _EnableCrossHatch;

            float4 _LineTex_ST;
            float4 _LineColor;
            float _LineStrength;
            float _LineContrast;
            float _LinePaperBreakup;
            float _OutlineWidth;
            float _OutlineWobble;

            float _BaseColorGain;
            float _BaseWashVariation;
            float _BaseInkLum;
            float _BaseInkSat;
            float _BaseInkSoft;
            float _BaseMapTriScale;
            float _BaseMapTriBreakup;

            float _FlapSpeed;
            float _FlapAngle;
            float _GlideCycle;
            float _BodyHalf;
            float _WingHalfSpan;
            float _Phase;
            float _Cutoff;
            float4 _StateTint;
        CBUFFER_END

        // Decoupe par l'alpha de _BaseMap (option _ALPHATEST_ON), meme UV que le rendu (tiling de _LineTex).
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        #if defined(_ALPHATEST_ON)
            #define AQUA_ALPHA_CLIP(uv) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff)
        #else
            #define AQUA_ALPHA_CLIP(uv)
        #endif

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

        // Battement d'ailes (option _FLAP, 2026-12-08, repris de SH_EgypteBird) : modele sans squelette, avant = +Z,
        // ailes le long de X. La part de l'aile au-dela du corps (|x| > _BodyHalf) tourne autour de l'axe du corps, de
        // plus en plus vers le bout ; chaque oiseau a sa phase (_Phase, bloc de proprietes pose par BirdFlocks) et
        // alterne battements et planes. Meme deformation dans toutes les passes (ombre et profondeur comprises).
        void AquaFlap(inout float3 p, inout float3 n)
        {
            #if defined(_FLAP)
                float glide = saturate(sin(_Time.y * _GlideCycle + _Phase) * 1.6 + 0.6);        // 0 = plane, 1 = bat
                float ang = sin(_Time.y * _FlapSpeed + _Phase) * _FlapAngle * glide + 0.08;     // leger diedre au repos
                float ax = abs(p.x);
                float on = step(_BodyHalf, ax);
                float w = saturate((ax - _BodyHalf) / max(1e-4, _WingHalfSpan - _BodyHalf));
                float s, c;
                sincos(ang * w, s, c);
                float side = p.x >= 0.0 ? 1.0 : -1.0;
                float r = max(ax - _BodyHalf, 0.0);
                float3 q = p;
                q.x = side * (_BodyHalf + r * c) - side * p.y * s * on;
                q.y = p.y + r * s;
                n = float3(n.x * c - side * n.y * s * on, n.y * c + side * n.x * s * on, n.z);
                p = q;
            #endif
        }

        void AquaFlapPos(inout float3 p)
        {
            float3 n = float3(0.0, 1.0, 0.0);
            AquaFlap(p, n);
        }

        // Fondu par tramage ecran (matrice de Bayer 4x4) : reste opaque (ZWrite, pas de tri), cout negligeable.
        void AquaFade(float4 positionCS)
        {
            if (_Fade < 0.999)
            {
                const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                uint2 px = (uint2)positionCS.xy % 4u;
                clip(_Fade - (bayer[px.y * 4u + px.x] + 0.5) / 16.0);
            }
        }

        // Changement d'epoque (EpochWave, Kit Plateau3D) : la maquette pousse depuis un centre, derriere un front qui avance.
        // En avant du front, elle est rabattue au sol et redevenue papier : ce qui change dessous ne se voit pas.
        // _AquaRise : xy = centre (repere plateau, x et z), z = rayon du front, w = largeur du front.
        float _AquaRiseOn;
        float _AquaRiseOvershoot;
        float4 _AquaRise;
        float4 _AquaRiseHalfSize;    // emprise de la maquette (x, z) : au-dela, rien ne bouge (guides autour de la table)

        bool AquaRiseActive() { return _AquaRiseOn > 0.5 && _AquaBoardOn > 0.5 && _IgnoreBoardClip < 0.5; }

        // 0 = rabattu, 1 = debout.
        float AquaRiseAmount(float2 xz)
        {
            if (any(abs(xz) > _AquaRiseHalfSize.xy)) return 1.0;
            return saturate((_AquaRise.z - distance(xz, _AquaRise.xy)) / max(1e-4, _AquaRise.w));
        }

        void AquaRisePosition(inout float3 positionWS)
        {
            if (!AquaRiseActive()) return;
            float3 p = mul(_AquaBoardWorldToLocal, float4(positionWS, 1.0)).xyz;
            float k = AquaRiseAmount(p.xz) - 1.0;
            float height = max(0.02, 1.0 + (1.0 + _AquaRiseOvershoot) * k * k * k + _AquaRiseOvershoot * k * k);   // depasse puis se pose
            float3 up = _AquaBoardWorldToLocal[1].xyz;
            positionWS -= up / max(1e-12, dot(up, up)) * max(p.y, 0.0) * (1.0 - height);
        }

        float3 AquaRisePaper(float3 color, float3 positionWS)
        {
            if (!AquaRiseActive()) return color;
            float2 xz = mul(_AquaBoardWorldToLocal, float4(positionWS, 1.0)).xz;
            return lerp(_PaperColor.rgb, color, smoothstep(0.0, 0.7, AquaRiseAmount(xz)));
        }

        // Apparition « dissous aquarelle » : champ = distance angulaire a la direction de depart (repere objet), melangee
        // a un bruit de valeur pris sur la direction (taille des bavures independante de la taille de l'objet). Coupe ce
        // qui n'est pas encore atteint ; rend la position dans le front mouille (0 = derriere, 1 = au bord).
        float AquaRevealHash(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        float AquaRevealNoise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = lerp(AquaRevealHash(i), AquaRevealHash(i + float3(1, 0, 0)), f.x);
            float b = lerp(AquaRevealHash(i + float3(0, 1, 0)), AquaRevealHash(i + float3(1, 1, 0)), f.x);
            float c = lerp(AquaRevealHash(i + float3(0, 0, 1)), AquaRevealHash(i + float3(1, 0, 1)), f.x);
            float d = lerp(AquaRevealHash(i + float3(0, 1, 1)), AquaRevealHash(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
        }

        float AquaReveal(float3 positionWS)
        {
            if (_Reveal >= 0.999) return 0.0;
            float3 pOS = TransformWorldToObject(positionWS);
            float3 dir = pOS / max(length(pOS), 1e-5);
            float3 seed = normalize(_RevealDir.xyz + float3(0.0, 1e-4, 0.0));
            float sweep = 0.5 - 0.5 * dot(dir, seed);
            float n = AquaRevealNoise(dir * _RevealNoiseScale) * 0.65 + AquaRevealNoise(dir * _RevealNoiseScale * 2.7 + 7.3) * 0.35;
            float field = lerp(sweep, n, _RevealNoise);
            float th = _Reveal * (1.0 + _RevealEdge);
            clip(th - field - 1e-4);
            return smoothstep(th - _RevealEdge, th, field);
        }

        // Hors de la fenetre de la loupe : rien n'est dessine.
        void AquaBoardClip(float3 positionWS)
        {
            if (_GMBoardClipOn > 0.5 && _IgnoreBoardClip < 0.5)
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
            Cull [_Cull]
            // Decoupe par l'alpha : alpha-to-coverage, le MSAA lisse aussi le bord decoupe (sans MSAA : seuil a 0,5).
            AlphaToMask [_AlphaClip]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _MASK_MODE_APLAT _MASK_MODE_VERTEXDIRECTCOLOR _MASK_MODE_VERTEXPALETTERGB _MASK_MODE_BASECOLOR
            #pragma shader_feature_local _TRI_SPACE_PLATEAU _TRI_SPACE_OBJET _TRI_SPACE_MONDE
            #pragma shader_feature_local_fragment _OUTLINE_AUCUN _OUTLINE_TEXTURE _OUTLINE_COQUE
            #pragma shader_feature_local_fragment _ENABLE_HATCHING
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _BASEMAP_TRIPLANAR
            #pragma shader_feature_local_fragment _BASE_VERTEX_PALETTE
            #pragma shader_feature_local_vertex _FLAP
            #pragma shader_feature_local_vertex _TRI_REST
            // Global, pose par l'outil Vertex Paint d'Evabox (Editor seulement : jamais sur un materiau).
            #pragma shader_feature_fragment _DEBUG_RAW_VERTEX_COLOR

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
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
                float3 restPos      : TEXCOORD2;   // pose de repos (_TRI_REST)
                float3 restNrm      : TEXCOORD3;
                float4 color        : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float2 uvLine       : TEXCOORD2;   // _LineTex (et _BaseMap, meme tiling)
                float3 triPos       : TEXCOORD3;   // position dans l'espace triplanar choisi
                float3 triNrm       : TEXCOORD4;
                float4 color        : COLOR;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 5);
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BrushTex);   SAMPLER(sampler_BrushTex);
            TEXTURE2D(_LineTex);    SAMPLER(sampler_LineTex);
            TEXTURE2D(_GrainTex);   SAMPLER(sampler_GrainTex);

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

            // densityMul : modulation du pigment par le grain du papier (1 = sans effet).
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

            // Les 4 pigments du vertex paint (blanc = papier vierge), chacun avec son propre jeu de bruit.
            float3 VertexPaletteLayers(float4 vertexColor, float organicNoise, float texMedium, float texLarge,
                                       float innerDilution, float colorBlendMask, float densityMul)
            {
                float3 t = float3(1.0, 1.0, 1.0);
                float4 masks = 1.0 - vertexColor;
                if (masks.r > 0.01)
                    t *= ComputeWatercolorLayer(masks.r, _PaintColor.rgb, _PaintColorAlt.rgb, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);
                if (masks.g > 0.01)
                    t *= ComputeWatercolorLayer(masks.g, _PaintColorG.rgb, _PaintColorGAlt.rgb, -organicNoise, 1.0 - texMedium, innerDilution, colorBlendMask, densityMul);
                if (masks.b > 0.01)
                    t *= ComputeWatercolorLayer(masks.b, _PaintColorB.rgb, _PaintColorBAlt.rgb, organicNoise * 0.8, texLarge, innerDilution, colorBlendMask, densityMul);
                // Pigment 4 sur l'alpha (blanc opaque = vierge, comme les autres canaux).
                if (masks.a > 0.01)
                    t *= ComputeWatercolorLayer(masks.a, _PaintColorA.rgb, _PaintColorAAlt.rgb, -organicNoise * 0.8, 1.0 - texLarge, innerDilution, 1.0 - colorBlendMask, densityMul);
                return t;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                AquaFlap(input.positionOS.xyz, input.normalOS);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                AquaRisePosition(posInputs.positionWS);
                output.positionCS = TransformWorldToHClip(posInputs.positionWS);
                output.positionWS = posInputs.positionWS;
                output.normalWS   = normInputs.normalWS;
                output.uvLine     = TRANSFORM_TEX(input.uv, _LineTex);
                output.color      = input.color;

                #if defined(_TRI_SPACE_OBJET)
                    // Objet : colle a l'objet, mis a l'echelle de l'objet (pas d'etirement si echelle non
                    // uniforme) puis ramene a l'echelle de reference du plateau (densite constante au zoom).
                    float4x4 m = GetObjectToWorldMatrix();
                    float3 objScale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
                    #if defined(_TRI_REST)
                        output.triPos = input.restPos * objScale / AquaBoardScale();
                        output.triNrm = input.restNrm;
                    #else
                        output.triPos = input.positionOS.xyz * objScale / AquaBoardScale();
                        output.triNrm = input.normalOS;
                    #endif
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

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                AquaBoardClip(input.positionWS);
                AquaFade(input.positionCS);
                float revealFront = AquaReveal(input.positionWS);
                // Decoupe : alpha rendu net autour du seuil (largeur d'un pixel), lu par l'alpha-to-coverage.
                float aquaAlpha = 1.0;
                #if defined(_ALPHATEST_ON)
                    float aquaA = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvLine).a;
                    aquaAlpha = saturate((aquaA - _Cutoff) / max(fwidth(aquaA), 1e-4) + 0.5);
                    clip(aquaAlpha - 0.01);
                #endif

                #if defined(_DEBUG_RAW_VERTEX_COLOR)
                    return half4(input.color.rgb, 1.0);
                #endif

                float3 normalWS = normalize(input.normalWS);
                normalWS = IS_FRONT_VFACE(face, normalWS, -normalWS);   // verso (double face) : normale retournee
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

                // Grain du papier : le pigment se depose dans les creux, les bords de tache s'y accrochent.
                float2 grain = SampleTriplanarGrain(triP, triB, _TexScale * _GrainScale);
                float densityMul = lerp(1.0, lerp(1.55, 0.6, grain.x), _GrainGranulation);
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
                    #if defined(_BASEMAP_TRIPLANAR)
                        // Trois projections decalees (evite le meme motif sur les trois axes), fondues par la normale.
                        float3 bp = triP * _BaseMapTriScale;
                        float3 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, bp.zy).rgb * triB.x
                                       + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, bp.xz + float2(0.37, 0.61)).rgb * triB.y
                                       + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, bp.xy + float2(0.73, 0.19)).rgb * triB.z;
                        if (_BaseMapTriBreakup > 0.001)
                        {
                            // Second tirage : rotation ~37 degres, echelle 0,71 (rapport irrationnel : les deux grilles ne
                            // se recalent jamais), mele par un bruit lent (zones de ~3 tuiles) a transition courte.
                            const float2x2 rot = float2x2(0.799, -0.602, 0.602, 0.799);
                            float3 bq = triP * (_BaseMapTriScale * 0.71);
                            float3 baseCol2 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, mul(rot, bq.zy) + float2(0.21, 0.83)).rgb * triB.x
                                            + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, mul(rot, bq.xz) + float2(0.55, 0.12)).rgb * triB.y
                                            + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, mul(rot, bq.xy) + float2(0.08, 0.47)).rgb * triB.z;
                            float zones = SampleTriplanarBrush(triP + float3(5.1, 9.3, 2.7), triB, _BaseMapTriScale * 0.33);
                            float pick = smoothstep(0.42, 0.58, zones) * _BaseMapTriBreakup;
                            baseCol = lerp(baseCol, baseCol2, pick);
                        }
                    #else
                        float3 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uvLine).rgb;
                    #endif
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
                    #if defined(_BASE_VERTEX_PALETTE)
                        totalTransmittance *= VertexPaletteLayers(input.color, organicNoise, texMedium, texLarge, innerDilution, colorBlendMask, densityMul);
                    #endif

                #elif defined(_MASK_MODE_VERTEXPALETTERGB)
                    totalTransmittance = VertexPaletteLayers(input.color, organicNoise, texMedium, texLarge, innerDilution, colorBlendMask, densityMul);

                #else
                    // Aplat (mode par defaut) : la meme quantite partout, 0 = papier nu.
                    totalTransmittance = ComputeWatercolorLayer(_FlatAmount, _PaintColor.rgb, _PaintColorAlt.rgb, organicNoise, texMedium, innerDilution, colorBlendMask, densityMul);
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
                        // Objet sans lightmap (personnage, animal…). Avec un soleil temps réel : son éclairage, comme
                        // avant. Sans (lumière toute cuite, le soleil n'est pas envoyé) : l'ombre vient des light
                        // probes, avec le même seuil que la lightmap — sous un arbre, le personnage passe à l'ombre.
                        float3 probeGI = SampleSHPixel(input.vertexSH, normalWS);
                        float probeFactor = saturate(dot(probeGI, float3(0.2126, 0.7152, 0.0722)) / max(0.05, _BakedShadowThreshold));
                        float sunOn = step(1e-4, dot(mainLight.color, float3(1.0, 1.0, 1.0)));
                        float lightFactor = lerp(probeFactor, directLit, sunOn);
                    #endif

                    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                        // Lumieres additionnelles, en Forward (boucle) comme en Forward+ (clusters) ; calques de
                        // lumiere respectes (_LIGHT_LAYERS) : une lumiere n'eclaire que les renderers de son calque.
                        uint meshLayers = GetMeshRenderingLayer();
                        InputData inputData = (InputData)0;
                        inputData.positionWS = input.positionWS;
                        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                        #if USE_CLUSTER_LIGHT_LOOP
                            [loop] for (uint dirIndex = 0; dirIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dirIndex++)
                            {
                                Light dirLight = GetAdditionalLight(dirIndex, input.positionWS, shadowMask);
                                #ifdef _LIGHT_LAYERS
                                if (IsMatchingLightLayer(dirLight.layerMask, meshLayers))
                                #endif
                                    lightFactor += saturate(dot(normalWS, dirLight.direction)) * dirLight.distanceAttenuation * dirLight.shadowAttenuation;
                            }
                        #endif
                        uint pixelLightCount = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(pixelLightCount)
                            Light addLight = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                            #ifdef _LIGHT_LAYERS
                            if (IsMatchingLightLayer(addLight.layerMask, meshLayers))
                            #endif
                                lightFactor += saturate(dot(normalWS, addLight.direction)) * addLight.distanceAttenuation * addLight.shadowAttenuation;
                        LIGHT_LOOP_END
                        lightFactor = saturate(lightFactor);
                    #endif

                    float perturbedLight = lightFactor + organicNoise * 0.12;
                    float shadowAmount = 1.0 - smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, perturbedLight);
                    float deepShadowAmount = 1.0 - smoothstep(0.05, _ShadowThreshold * 0.55, perturbedLight);

                    if (shadowAmount > 0.005)
                    {
                        float3 shadowWash = lerp(float3(1.0, 1.0, 1.0), _ShadowWashColor.rgb, shadowAmount * _ShadowWashStrength);
                        finalColor *= shadowWash;

                        float hatch1 = ProceduralHatchTriplanar(triP, triB, _HatchScale, _HatchAngle, _HatchThickness, texMedium);
                        float hatch2 = 0.0;
                        if (_EnableCrossHatch > 0.5)
                            hatch2 = ProceduralHatchTriplanar(triP + float3(1.3, 2.1, 0.7), triB, _HatchScale * 1.15, _HatchAngle + 70.0, _HatchThickness * 0.85, texLarge);

                        float paperBreak = smoothstep(0.15, 0.65, texFine);
                        float combinedHatch = saturate(hatch1 * shadowAmount + hatch2 * deepShadowAmount);
                        float finalHatchMask = saturate(combinedHatch * lerp(0.65, 1.0, paperBreak) * _HatchStrength);
                        finalColor = lerp(finalColor, _HatchColor.rgb, finalHatchMask);
                    }
                #endif

                // 4. ENCRE : contour texture (UV) et traits de la texture couleur
                float paperErosion = lerp(1.0, smoothstep(0.15, 0.75, texFine), _LinePaperBreakup);
                float inkAlpha = 0.0;

                #if defined(_OUTLINE_TEXTURE)
                    float rawLineSample = SAMPLE_TEXTURE2D(_LineTex, sampler_LineTex, input.uvLine).r;
                    float lineMask = 1.0 - rawLineSample;
                    lineMask = saturate(pow(max(0.0, lineMask), 1.0 / max(0.1, _LineContrast)));
                    inkAlpha = max(inkAlpha, lineMask);
                #endif
                #if defined(_MASK_MODE_BASECOLOR)
                    inkAlpha = max(inkAlpha, baseInk);
                #endif

                finalColor = lerp(finalColor, _LineColor.rgb, saturate(inkAlpha * paperErosion * _LineStrength));
                // Front mouille de l'apparition : pigment concentre (plus sombre, plus sature).
                finalColor = lerp(finalColor, finalColor * finalColor, revealFront * _RevealEdgeDarken);
                return half4(AquaRisePaper(finalColor, input.positionWS) * _StateTint.rgb, aquaAlpha);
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
            #pragma shader_feature_local_vertex _FLAP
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
                    float3 restOS = input.positionOS.xyz;
                    AquaFlap(input.positionOS.xyz, input.normalOS);
                    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                    float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                    // Tremblement stable (par position objet au repos) : trait a main levee, pas de scintillement.
                    float wobble = lerp(1.0, 0.4 + 1.2 * Hash13(restOS * 97.0), _OutlineWobble);
                    positionWS += normalWS * _OutlineWidth * wobble * AquaBoardScale();
                    AquaRisePosition(positionWS);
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
                AquaFade(input.positionCS);
                AquaReveal(input.positionWS);
                return half4(AquaRisePaper(lerp(_PaperColor.rgb, _LineColor.rgb, _LineStrength), input.positionWS) * _StateTint.rgb, 1.0);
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
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma shader_feature_local_vertex _FLAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.uv = TRANSFORM_TEX(input.uv, _LineTex);
                AquaFlap(input.positionOS.xyz, input.normalOS);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                AquaRisePosition(positionWS);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionWS = positionWS;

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
                AquaReveal(input.positionWS);
                AQUA_ALPHA_CLIP(input.uv);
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
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _FLAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                AquaFlapPos(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                AquaRisePosition(output.positionWS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _LineTex);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                AquaBoardClip(input.positionWS);
                AquaFade(input.positionCS);
                AquaReveal(input.positionWS);
                AQUA_ALPHA_CLIP(input.uv);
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
            #pragma shader_feature_local _MASK_MODE_APLAT _MASK_MODE_VERTEXDIRECTCOLOR _MASK_MODE_VERTEXPALETTERGB _MASK_MODE_BASECOLOR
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
                    float4 m = 1.0 - input.color;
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

    CustomEditor "Evaveo.MRKit.DA.AquarelleShaderGUI"
}
