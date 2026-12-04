// Marker-pen VFX for flashes, halos, bullet trails, sparks, mist and floor cracks: flat posterized colour with a pale
// core and a darker rim, edges that wobble at 8 fps like redrawn animation frames. Alpha-blended (premultiplied), so it
// reads on the light paper ground. Colour: rgb = colour, a = opacity.
//   _Streak = 0: blob on a disc of radius 0.5.
//   _Streak = 1: tapered brush stroke on a unit quad, local x = along (+x = head, widest), local z = across.
Shader "DiceMania/Glow"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Streak ("Streak", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options nolightprobe nolightmap
            #pragma target 3.5
            #include "DMInk.cginc"

            float _Streak;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : TEXCOORD0;
                float2 local : TEXCOORD1;
                float seed : TEXCOORD2;
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                o.local = v.vertex.xz;
                float3 origin = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                o.seed = dmHash(origin.xz * 1.7);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = floor(_Time.y * 8.0);
                float3 col = i.color.rgb;
                float alpha = saturate(i.color.a * 1.25);
                float3 c;
                float cover;
                if (_Streak > 0.5)
                {
                    float along = saturate(i.local.x + 0.5);              // 0 tail .. 1 head
                    float halfW = 0.5 * lerp(0.12, 1.0, along * along);
                    float d = abs(i.local.y) / max(halfW, 1e-3);           // 0 centre .. 1 edge
                    float aa = fwidth(d) * 1.2;
                    cover = 1.0 - smoothstep(1.0 - aa, 1.0, d);
                    c = lerp(lerp(col, 1.0, 0.55), col, smoothstep(0.25, 0.4, d));
                    c = lerp(c, col * 0.55, smoothstep(0.72, 0.8, d));
                    alpha *= 0.45 + 0.55 * along;
                }
                else
                {
                    float r = length(i.local) * 2.0;
                    float ang = atan2(i.local.y, i.local.x);
                    float edge = 0.78 * (0.93 + 0.07 * sin(ang * 5.0 + i.seed * 40.0 + t * 1.7) + 0.03 * sin(ang * 11.0 - t * 2.3));
                    float d = r / edge;
                    float aa = fwidth(d) * 1.2;
                    cover = 1.0 - smoothstep(1.0 - aa, 1.0, d);
                    c = lerp(lerp(col, 1.0, 0.6), col, smoothstep(0.38, 0.46, d));
                    c = lerp(c, col * 0.55, smoothstep(0.82, 0.88, d));
                }
                float a = alpha * cover;
                return fixed4(c * a, a);
            }
            ENDCG
        }
    }
}
