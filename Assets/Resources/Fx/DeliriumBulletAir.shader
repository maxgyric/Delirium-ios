// The air a bullet tears, seen only by its own camera (FxKillCam.cs): a twisting sleeve behind it and the cone of its
// shock. Colour: red 1 for the cone, alpha how much; uv: metres behind its nose, once round.
Shader "Hidden/Delirium/BulletAir"
{
    Properties { _Noise ("Noise", 2D) = "gray" {} _Gone ("Gone", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            sampler2D _Noise;
            float _Gone;
            struct appdata { float4 vertex : POSITION; float3 n : NORMAL; float4 c : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 c : COLOR; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; };
            v2f vert(appdata v)
            {
                v2f o;
                o.w = v.vertex.xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.n = v.n;
                o.c = v.c;
                o.uv = v.uv;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n), v = normalize(_WorldSpaceCameraPos - i.w);
                float edge = 1 - abs(dot(n, v));
                // threads wound round it; they stay where they are in the air, the bullet leaves them
                float s = i.uv.x - _Gone;
                float a = tex2D(_Noise, float2(i.uv.y + s * 2.6, s * .16)).r, b = tex2D(_Noise, float2(i.uv.y * 2 + s * 5.2, s * .5 + .37)).r;
                float thread = smoothstep(.50, .74, a * .55 + b * .45);
                float tail = pow(edge, 4) * .16 * (.4 + b) + thread * .62 * (.3 + edge * .7);
                float cone = pow(edge, 3.5) * (.55 + .45 * b);
                float k = i.c.a * lerp(tail, cone, i.c.r);
                float3 lit = max(0, ShadeSH9(float4(0, 1, 0, 1))) * .75 + _LightColor0.rgb * .55;
                return float4(lit * float3(.95, .98, 1.02), saturate(k * .7));
            }
            ENDCG
        }
    }
}
