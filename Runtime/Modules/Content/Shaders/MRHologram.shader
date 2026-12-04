// Kit (module Content, effets d'état) — hologramme : additif, quadrillage, lignes de balayage qui défilent, bande de
// scan, liseré de Fresnel, dissolution par un front en x au bord bruité. Repris d'Experis (EXP_Hologram, 2026-12-04).
// Coordonnées dans un repère choisi (mètres à l'échelle 1) par la matrice _HoloSpace, posée sur chaque copie du
// matériau par l'effet qui l'utilise (HologramLift, HologramAppear) : deux effets ne se gênent pas.
Shader "MRKit/Hologram"
{
    Properties
    {
        [HDR] _Color ("Couleur", Color) = (0.3, 0.9, 1.6, 1)
        [HDR] _EdgeColor ("Couleur du front", Color) = (1.2, 2.6, 3.6, 1)
        _Intensity ("Intensité", Range(0, 2)) = 1
        _Dissolve ("Dissolution (0 = entier, 1 = disparu)", Range(0, 1)) = 0
        _LineSpacing ("Écart des lignes de balayage (m)", Float) = 1.6
        _LineSpeed ("Vitesse des lignes (m/s)", Float) = 4
        _GridSize ("Maille du quadrillage (m)", Float) = 8
        _Band ("Position de la bande de scan (m, x)", Float) = -1000
        _BandWidth ("Largeur de la bande (m)", Float) = 7
        _SweepMin ("Début du front (m, x)", Float) = 20
        _SweepMax ("Fin du front (m, x)", Float) = 213
        _EdgeWidth ("Épaisseur du front (m)", Float) = 2.5
        _NoiseAmp ("Irrégularité du front (m)", Float) = 7
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Hologram"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _EdgeColor;
                float _Intensity, _Dissolve, _LineSpacing, _LineSpeed, _GridSize, _Band, _BandWidth;
                float _SweepMin, _SweepMax, _EdgeWidth, _NoiseAmp;
            CBUFFER_END
            float4x4 _HoloSpace;
            // Zoom de la maquette (ExperisBoard, mêmes globales que GodMode/ExperisSiteClip) : rien hors de l'emprise
            // du plateau. Sans ça le toit holographique, grossi par le zoom, débordait de la table pendant le retrait.
            float4x4 _ExperisClipWorldToBoard;
            float4 _ExperisClipHalfSize;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            float Hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            half4 frag (Varyings i) : SV_Target
            {
                if (_ExperisClipHalfSize.x > 0)
                {
                    float3 b = mul(_ExperisClipWorldToBoard, float4(i.positionWS, 1.0)).xyz;
                    clip(1 - max(abs(b.x) / _ExperisClipHalfSize.x, abs(b.z) / _ExperisClipHalfSize.y));
                }
                float3 p = mul(_HoloSpace, float4(i.positionWS, 1.0)).xyz;   // mètres de la maquette

                // front de dissolution : ce qui est derrière le front (x plus petit) a disparu
                float n = Noise(p.xz * 0.09) * 0.65 + Noise(p.xz * 0.35) * 0.35;
                float span = _EdgeWidth * 2.0 + _NoiseAmp;
                float front = lerp(_SweepMin - span, _SweepMax + span, _Dissolve);
                float d = p.x + (n - 0.5) * 2.0 * _NoiseAmp - front;
                clip(d);
                float edge = exp(-(d * d) / (_EdgeWidth * _EdgeWidth)) * step(0.0001, _Dissolve);

                // lignes de balayage (défilent en z), quadrillage, bande de scan, Fresnel
                float l = frac(p.z / _LineSpacing - _Time.y * _LineSpeed / _LineSpacing);
                float lines = pow(l, 10.0);
                float2 g = abs(frac(p.xz / _GridSize) - 0.5);
                float grid = smoothstep(0.465, 0.5, max(g.x, g.y));
                float band = exp(-pow((p.x - _Band) / _BandWidth, 2.0));
                float3 V = normalize(GetCameraPositionWS() - i.positionWS);
                float fres = pow(1.0 - saturate(abs(dot(normalize(i.normalWS), V))), 3.0);
                float flicker = 0.93 + 0.07 * sin(_Time.y * 37.0 + p.z * 0.4);

                half3 col = _Color.rgb * (0.10 + 0.55 * lines + 0.5 * grid + 0.6 * fres + 1.3 * band) * flicker * _Intensity
                          + _EdgeColor.rgb * edge * 2.0;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
