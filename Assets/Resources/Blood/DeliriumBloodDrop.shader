// Blood's particles (Fx.cs). _Mode 0: a flying drop, a billboard (stretched along its flight) shaded as the round
// drop it stands for, a clear edge, a glint; 1: the mist of a hit, torn by noise and eaten away as its alpha falls.
Shader "Hidden/Delirium/BloodDrop"
{
    Properties
    {
        _MainTex ("Noise", 2D) = "white" {}
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "DeliriumBlood.cginc"
            sampler2D _MainTex;
            float _Mode;
            struct appdata { float4 v : POSITION; float2 uv : TEXCOORD0; float4 c : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float3 w : TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert(appdata i)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, i.v).xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.uv = i.uv * 2 - 1;
                o.col = i.c;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv), r = sqrt(r2);
                float3 v = normalize(_WorldSpaceCameraPos - i.w);
                float4 c;
                // the billboard's axes in the world
                float3 px = ddx(i.w), py = ddy(i.w);
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float det = ux.x * uy.y - ux.y * uy.x;
                det = abs(det) < 1e-9 ? 1e-9 : det;
                float3 T = normalize((px * uy.y - py * ux.y) / det + 1e-9), B = normalize((py * ux.x - px * uy.x) / det + 1e-9);
                if (_Mode < .5)
                {
                    float z = sqrt(saturate(1 - r2));
                    float3 n = normalize(T * i.uv.x + B * i.uv.y + v * (z + .05));
                    float e = max(fwidth(r), 1e-4);
                    c = float4(BloodLit(n, v, .12 + .5 * z, 0, 1, 1), i.col.a * saturate((1 - r) / e));
                }
                else
                {
                    // (the particle's colour: r and g where in the noise it is, a how much is left)
                    float2 q = i.uv * .17 + i.col.rg;
                    float n = tex2D(_MainTex, q).g * .6 + tex2D(_MainTex, q * 2.6 + .37).g * .4;
                    float body = saturate(1 - r) * saturate((n - .3) * 3.2);
                    float cut = (1 - i.col.a) * .6;
                    float a = smoothstep(cut, cut + .55, body);
                    float3 nn = normalize(T * i.uv.x + B * i.uv.y + v * .8);
                    float3 lit = BloodSky(nn) + _LightColor0.rgb * (.35 + .65 * saturate(dot(nn, _WorldSpaceLightPos0.xyz)));
                    c = float4(float3(.17, .006, .005) * lit, a * .75);
                }
                clip(c.a - .004);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
