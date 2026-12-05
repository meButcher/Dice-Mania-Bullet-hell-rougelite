// Hand-drawn opaque shader: cel shading + pencil hatching + a boiling ink outline (inverted hull).
// Works with GPU instancing (per-instance _Color) and with plain MeshRenderers (static campus meshes).
//   _Color.rgb = tint, _Color.a = flat / unlit amount (hit flash, glowing things).
//   Vertex colour: rgb = painted colour, a = how much the tint replaces it (meshes without colours read white, a = 1,
//   so they are simply tinted). TEXCOORD1: x = 1 on building walls (draws windows), y = wall height.
//   TEXCOORD3 = smoothed normals for the outline (falls back to the normal when empty).
Shader "DiceMania/Instanced"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,0)
        _Flash ("Flash", Float) = 0
        _OutlineWidth ("Outline width (world units)", Float) = 0.045
        _InkColor ("Ink", Color) = (0.17,0.13,0.11,1)
        _Cutout ("See-through near the hero (static scenery)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma target 3.5
            #include "DMInk.cginc"

            float _Cutout;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float2 limb : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float4 color : TEXCOORD1;
                float3 wpos : TEXCOORD2;
                float4 uv : TEXCOORD3;
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Walk)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                v.vertex.xyz = dmWalk(v.vertex.xyz, v.limb, UNITY_ACCESS_INSTANCED_PROP(Props, _Walk));
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                o.color = float4(lerp(v.color.rgb, tint.rgb, v.color.a), tint.a);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = float4(v.uv0, v.uv1);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 px = i.pos.xy;
                if (_Cutout > 0.5) dmCutout(i.wpos, px);
                float3 n = normalize(i.normal);
                float3 baseCol = i.color.rgb;

                // Building facades: rows of windows with a sill line, per floor.
                if (i.uv.z > 0.5 && abs(n.y) < 0.5)
                {
                    float u = i.uv.x, y = i.uv.y, h = i.uv.w;
                    float fu = frac(u / 0.62), fv = frac((y - 0.12) / 0.46);
                    float row = floor((y - 0.12) / 0.46);
                    bool inside = y > 0.18 && y < h - 0.16 && fu > 0.26 && fu < 0.74 && fv > 0.28 && fv < 0.78;
                    float lit = dmHash(float2(floor(u / 0.62), row) + floor(i.wpos.xz * 0.1));
                    if (inside) baseCol = lit > 0.82 ? float3(0.98, 0.86, 0.55) : float3(0.36, 0.42, 0.50);
                    else if (fv < 0.06 && y > 0.3 && y < h - 0.1) baseCol *= 0.86;   // floor line
                    if (y < 0.1) baseCol *= 0.8;                                      // plinth
                }

                float3 c = dmCel(baseCol, n, px);
                // Only strong values go flat (the white hit flash, glowing pickups); the game's usual 0.3-0.75
                // "emission" stays shaded so the ink look holds.
                c = lerp(c, baseCol * 1.08, smoothstep(0.8, 1.0, i.color.a));
                // Paper tooth: a faint grain so flat colours don't look digital.
                c *= 0.97 + 0.06 * dmNoise(px * 0.35);
                return fixed4(c, 1);
            }
            ENDCG
        }

        // Ink outline: the back faces pushed out along smoothed normals, flat ink colour, slightly boiling (8 fps).
        Pass
        {
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma target 3.5
            #include "DMInk.cginc"

            float _OutlineWidth;
            float4 _InkColor;
            float _Cutout;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 limb : TEXCOORD2;
                float3 smoothN : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wpos : TEXCOORD0;
                float flash : TEXCOORD1;
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Walk)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                v.vertex.xyz = dmWalk(v.vertex.xyz, v.limb, UNITY_ACCESS_INSTANCED_PROP(Props, _Walk));
                float3 sn = dot(v.smoothN, v.smoothN) > 0.01 ? v.smoothN : v.normal;
                float3 wn = normalize(UnityObjectToWorldNormal(sn));
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                float sx = length(unity_ObjectToWorld._m00_m10_m20), sz = length(unity_ObjectToWorld._m02_m12_m22);
                float sy = length(unity_ObjectToWorld._m01_m11_m21);
                float size = min(min(sx, sz), max(sy, 0.25));
                float w = min(_OutlineWidth, size * 0.07);
                float t = floor(_Time.y * 8.0);
                w *= 0.8 + 0.4 * dmHash(floor(wp.xz * 2.5) + t);
                wp.xyz += wn * w;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.wpos = wp.xyz;
                o.flash = UNITY_ACCESS_INSTANCED_PROP(Props, _Color).a;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                if (_Cutout > 0.5) dmCutout(i.wpos, i.pos.xy);
                return fixed4(_InkColor.rgb, 1);
            }
            ENDCG
        }
    }
}
