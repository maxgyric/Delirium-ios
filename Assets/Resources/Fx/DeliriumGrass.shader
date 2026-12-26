// Blades of grass (FxAir.cs): one mesh; a blade's colour in the vertex, how high up it in the alpha (0 its root, 1 its
// tip): it bends by that with the wind, a blast, those walking through. Lit through: a blade against the sun shines.
Shader "Hidden/Delirium/Grass"
{
    SubShader
    {
        Tags { "Queue"="Geometry+5" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"
            #include "DeliriumAir.cginc"
            struct appdata { float4 vertex : POSITION; float3 n : NORMAL; float4 c : COLOR; float2 h : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 c : COLOR; float3 w : TEXCOORD0; float3 n : TEXCOORD1; UNITY_FOG_COORDS(2) SHADOW_COORDS(3) };
            v2f vert(appdata v)
            {
                v2f o;
                // (h.x: how tall this blade is)
                float b = v.c.a * v.c.a * v.h.x;
                float3 p = v.vertex.xyz;
                float3 go = AirSway(p) * 1.5 * b + AirFeet(p) * v.c.a * min(v.h.x * 2, 1);
                o.w = p + go;
                o.pos = UnityWorldToClipPos(o.w);
                o.n = normalize(v.n + go * 1.2);
                o.c = v.c;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.c.rgb = GammaToLinearSpace(o.c.rgb);
                #endif
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n), v = normalize(_WorldSpaceCameraPos - i.w), l = _WorldSpaceLightPos0.xyz;
                UNITY_LIGHT_ATTENUATION(atten, i, i.w);
                float through = pow(saturate(dot(v, -l)), 3) * i.c.a;
                float3 c = i.c.rgb * lerp(.42, 1.12, i.c.a);   // (dark down among the roots)
                float3 o = c * (_LightColor0.rgb * (saturate(dot(n, l)) * .85 + .15) * atten + max(0, ShadeSH9(float4(n, 1))));
                o += c * float3(1.1, 1.15, .5) * _LightColor0.rgb * through * atten;
                float4 q = float4(o, 1);
                UNITY_APPLY_FOG(i.fogCoord, q);
                return q;
            }
            ENDCG
        }
    }
}
