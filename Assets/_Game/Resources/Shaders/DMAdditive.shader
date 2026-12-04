// Zones, rings and auras in the hand-drawn style: a pale wash with drifting pencil hatching inside and a solid inked
// rim. Alpha-blended (premultiplied) so it reads on the light ground. Colour: rgb = colour, a = strength.
// (The name is kept so existing materials keep working.)
Shader "DiceMania/Additive"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,0.5)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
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
                float3 wpos : TEXCOORD2;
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
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float r = length(i.local) * 2.0;           // 0 centre .. 1 edge (ring meshes live in 0.88..1)
                float strength = saturate(i.color.a * 2.2);
                float3 col = i.color.rgb;
                float aa = fwidth(r) * 1.5;

                // Inside: a light wash plus diagonal hatching that drifts slowly.
                float h = abs(frac((i.wpos.x + i.wpos.z) * 1.6 + _Time.y * 0.35) - 0.5);
                float hatch = 1.0 - smoothstep(0.1, 0.18, h);
                float fill = 0.16 + 0.42 * hatch;

                // Rim: solid colour band with an ink line on its inner edge.
                float rim = smoothstep(0.86 - aa, 0.86, r);
                float inkLine = smoothstep(0.84 - aa, 0.84, r) * (1.0 - smoothstep(0.88, 0.88 + aa, r));
                float outer = 1.0 - smoothstep(1.0 - aa, 1.0, r);

                float a = lerp(fill, 0.85, rim) * strength * outer;
                float3 c = lerp(col, DM_INK, inkLine * 0.75);
                return fixed4(c * a, a);
            }
            ENDCG
        }
    }
}
