// Spent cases, chips of stone, splinters, clods (FxBits.cs: one mesh of all of them). Colour: their own; its alpha: how
// much of a metal it is.
Shader "Hidden/Delirium/Bits"
{
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"
            struct appdata { float4 vertex : POSITION; float3 n : NORMAL; float4 c : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float4 c : COLOR; float3 w : TEXCOORD0; float3 n : TEXCOORD1; UNITY_FOG_COORDS(2) SHADOW_COORDS(3) };
            v2f vert(appdata v)
            {
                v2f o;
                o.w = v.vertex.xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.n = v.n;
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
                float3 n = normalize(i.n), v = normalize(_WorldSpaceCameraPos - i.w), l = _WorldSpaceLightPos0.xyz, r = reflect(-v, n);
                UNITY_LIGHT_ATTENUATION(atten, i, i.w);
                float3 sky = max(0, ShadeSH9(float4(n, 1)));
                float3 matt = i.c.rgb * (_LightColor0.rgb * saturate(dot(n, l)) * atten + sky);
                // a metal has only what it mirrors: bright above, a dark band at the horizon, the floor below
                float band = lerp(.42, 1.75, smoothstep(-.05, .55, r.y)) + .35 * smoothstep(-.25, -.9, r.y);
                float3 metal = i.c.rgb * (max(0, ShadeSH9(float4(r, 1))) * band + _LightColor0.rgb * atten * (pow(saturate(dot(r, l)), 40) * 3.2 + saturate(dot(n, l)) * .22));
                metal += pow(1 - saturate(dot(n, v)), 4) * sky * .5;
                float4 o = float4(lerp(matt, metal, i.c.a), 1);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
