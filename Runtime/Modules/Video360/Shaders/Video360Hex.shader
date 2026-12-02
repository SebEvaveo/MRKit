// 360 video skybox (mono equirectangular) with a hexagon reveal: from the floor up, hexagons appear small
// and grow until they touch. _Reveal 0 = only the passthrough (alpha 0), 1 = only the video.
// Where alpha < 1 the Quest compositor shows the passthrough, so the room shows between the hexagons.
Shader "MRKit/Kit/Video360 Hex"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Video (equirectangular)", 2D) = "black" {}
        _Rotation ("Rotation (degrees)", Range(0, 360)) = 0
        _Reveal ("Reveal", Range(0, 1)) = 1
        _Columns ("Hexagons around", Range(8, 96)) = 36
        _Spread ("Band height (share of the sphere growing at once)", Range(0.02, 1)) = 0.45
        _Jitter ("Random delay per hexagon", Range(0, 0.5)) = 0.15
        [HDR] _EdgeColor ("Edge color", Color) = (0.3, 0.9, 1, 1)
        _EdgeWidth ("Edge width", Range(0, 0.2)) = 0.04
        [NoScaleOffset] _LogoTex ("Logo (alpha = shape)", 2D) = "clear" {}
        [IntRange] _LogoEvery ("Logo on one hexagon in N (0 = none, 2 = one in two...)", Range(0, 10)) = 2
        _LogoScale ("Logo size in its hexagon", Range(0.2, 3)) = 0.7
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Rotation, _Reveal, _Columns, _Spread, _Jitter, _EdgeWidth;
            float4 _EdgeColor;
            sampler2D _LogoTex;
            float _LogoEvery, _LogoScale;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float a = radians(_Rotation);
                float s = sin(a), c = cos(a);
                float3 p = v.vertex.xyz;
                o.dir = float3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            // Distance to a pointy hexagon's centre: 0.5 on the edge of a cell that touches its neighbours.
            float HexDist(float2 p)
            {
                p = abs(p);
                return max(dot(p, float2(0.5, 0.8660254)), p.x);
            }

            // Hexagon grid, period (1, sqrt 3): local position in the nearest cell and that cell's centre.
            void HexCell(float2 uv, out float2 local, out float2 centre)
            {
                const float2 r = float2(1, 1.7320508);
                const float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = uv - h - r * floor((uv - h) / r) - h;
                local = dot(a, a) < dot(b, b) ? a : b;
                centre = uv - local;
            }

            // True for one cell in _LogoEvery over the whole sphere (0 = none), as an even pattern: each row is
            // shifted by one so the logos never line up in columns.
            bool IsLogoCell(float2 centre)
            {
                uint every = (uint)_LogoEvery;
                if (every == 0)
                    return false;
                uint row = (uint)round(centre.y / 0.8660254);     // Rows every sqrt(3)/2 (centres are >= 0).
                uint index = (uint)floor(centre.x + 0.25);        // Odd rows are offset by half a cell.
                return (index + row) % every == 0;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float lon = atan2(d.x, d.z) / (2 * UNITY_PI) + 0.5;   // 0..1 around
                float lat = asin(clamp(d.y, -1, 1)) / UNITY_PI + 0.5; // 0 floor .. 1 sky
                fixed3 video = tex2Dlod(_MainTex, float4(lon, lat, 0, 0)).rgb;

                // Integer columns: the grid wraps without a seam. Rows keep the cells roughly regular at the horizon.
                float2 uv = float2(lon * _Columns, lat * _Columns * 0.5);
                float2 local, centre;
                HexCell(uv, local, centre);
                float cellHeight = saturate(centre.y / (_Columns * 0.5));
                float delay = cellHeight * max(0, 1 - _Spread - _Jitter) + Hash(centre) * _Jitter;
                float grow = saturate((_Reveal - delay) / _Spread);
                float size = grow * 0.58;   // > 0.5: the last bit of growth closes the gaps between cells.

                float dist = HexDist(local);
                float aa = fwidth(dist);
                float inside = 1 - smoothstep(size - aa, size + aa, dist);
                float edge = inside * smoothstep(size - _EdgeWidth - aa, size - aa, dist) * (1 - smoothstep(0.85, 1, grow));

                fixed3 col = lerp(video, _EdgeColor.rgb, saturate(edge * _EdgeColor.a));
                if (IsLogoCell(centre))
                {
                    // Logo square fitted in the hexagon at its current size; fades with the edge as the cells close.
                    float2 logoUv = local / max(size * 2 * _LogoScale, 1e-4) + 0.5;
                    if (all(logoUv >= 0) && all(logoUv <= 1))
                    {
                        fixed4 logo = tex2Dlod(_LogoTex, float4(logoUv, 0, 0));
                        col = lerp(col, logo.rgb, logo.a * (1 - smoothstep(0.85, 1, grow)));
                    }
                }
                // Premultiplied: outside a hexagon nothing is drawn at all (passthrough on the headset, black in the
                // Editor). Without this the video covered the whole sphere and the hexagons looked like a mere overlay.
                return fixed4(col * inside, inside);
            }
            ENDCG
        }
    }
    Fallback Off
}
