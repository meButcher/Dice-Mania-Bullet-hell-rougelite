// Flat, unlit "painted paper" shader for the campus ground and the ink lines drawn on it.
// Vertex colour = paint colour. TEXCOORD0.x = pattern: 0 plain (roads, paths), 1 grass ticks, 2 mown pitch,
// 3 water ripples, 4 brick paving, 5 ink (no grain), 6 base grass (ticks + soft blotches).
Shader "DiceMania/Paper"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-10" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "DMInk.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float pattern : TEXCOORD2;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pattern = v.uv0.x;
                return o;
            }

            // A short pencil tick in each cell of a jittered grid (grass).
            float ticks(float2 p, float density)
            {
                float2 cell = floor(p), f = frac(p);
                float hsh = dmHash(cell);
                if (hsh > density) return 0;
                float2 c = float2(0.25 + 0.5 * dmHash(cell + 7.1), 0.25 + 0.5 * dmHash(cell + 3.7));
                float2 d = f - c;
                float ang = (dmHash(cell + 1.3) - 0.5) * 0.9;
                float2 dir = float2(sin(ang), cos(ang));
                float along = dot(d, dir), across = dot(d, float2(dir.y, -dir.x));
                return (abs(along) < 0.13 && abs(across) < 0.022) ? 1 : 0;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 c = i.color.rgb;
                int pat = (int)round(i.pattern);
                float2 p = i.wpos.xz;
                if (pat == 5) return fixed4(c, 1);

                float grain = dmNoise(p * 7.0) * 0.5 + dmNoise(p * 23.0) * 0.5;
                float blotch = dmNoise(p * 0.35) * 0.6 + dmNoise(p * 1.1) * 0.4;
                c *= 0.95 + 0.07 * grain;

                if (pat == 1 || pat == 6)
                {
                    c *= 0.94 + 0.12 * blotch;
                    c = lerp(c, c * 0.72, ticks(p * 1.6, pat == 6 ? 0.22 : 0.35));
                }
                else if (pat == 2)
                {
                    c *= frac(p.x * 0.2) < 0.5 ? 0.95 : 1.03;
                    c = lerp(c, c * 0.8, ticks(p * 2.0, 0.12));
                }
                else if (pat == 3)
                {
                    float wave = abs(frac(p.y * 0.9 + sin(p.x * 1.3 + _Time.y * 0.6) * 0.18) - 0.5);
                    float dash = step(0.45, dmNoise(float2(p.x * 0.8, floor(p.y * 0.9) * 3.1)));
                    c = lerp(c, c * 1.22 + 0.04, (1.0 - smoothstep(0.02, 0.05, wave)) * dash);
                    c *= 0.96 + 0.08 * blotch;
                }
                else if (pat == 4)
                {
                    float2 b = p * float2(2.0, 4.0);
                    b.x += floor(b.y) * 0.5;
                    float2 f = frac(b);
                    float mortar = (f.x < 0.06 || f.y < 0.1) ? 1 : 0;
                    c *= 0.93 + 0.12 * dmHash(floor(b));
                    c = lerp(c, c * 0.78, mortar);
                }
                else
                {
                    c *= 0.97 + 0.05 * blotch;
                }
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
