// A GMod map's water (GlbScene: a material with "extras":{"water":true}): see-through, tinted by the water's own colour
// (_Color, its alpha how much it hides), its picture (the map's, or its ripples made from its normal map) sliding two
// ways at once so the surface moves, more opaque and lighter at a grazing look (like a reflection), both faces drawn
// (seen from under it too), no depth write, fogged like the rest.
Shader "Hidden/Delirium/Water"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Colour", Color) = (0.4,0.55,0.6,0.55)
        _Scale ("Tiles per metre", Float) = 0.5
        _Speed ("Flow", Float) = 0.04
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _Scale, _Speed;
            struct appdata { float4 v : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float3 wn : TEXCOORD2;
                UNITY_FOG_COORDS(3)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.v);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, i.v).xyz;
                o.wn = UnityObjectToWorldNormal(i.n);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y * _Speed;
                // the map's own UVs, and the world's for a second layer (water faces split by the compiler line up)
                float2 a = i.uv + float2(t, t * 0.6);
                float2 b = i.wpos.xz * _Scale * 1.37 + float2(-t * 0.8, t);
                fixed3 ripple = (tex2D(_MainTex, a).rgb + tex2D(_MainTex, b).rgb) * 0.5;
                float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                float grazing = pow(1.0 - saturate(abs(dot(normalize(i.wn), v))), 3.0);
                fixed4 c;
                // far off (a grazing look) it hides more of what's under it but keeps its own colour: lighter in its
                // own tint, not white (it went pale grey from afar), and its ripples' average, not their mip's grey
                fixed3 tint = _Color.rgb * 1.25;
                c.rgb = lerp(ripple * tint, tint * 0.9, grazing * 0.6) + grazing * _Color.rgb * 0.25;
                c.a = saturate(lerp(_Color.a, 0.8, grazing));
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
