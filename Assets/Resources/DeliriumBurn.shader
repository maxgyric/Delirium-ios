// The soft warm glow round a burning man and on the floor under him (FxBurn.cs; the fire itself is 3D:
// DeliriumBurn3D.shader). The only soft thing in the style. Quads from one small dynamic mesh:
// uv0 = (corner x, corner y, kind: 0 round him facing the eye, 1 lying flat on the floor, -), uv1 = (radius, -, strength, -).
Shader "Hidden/Delirium/Burn"
{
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
            struct appdata { float4 vertex : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; UNITY_FOG_COORDS(2) };
            float3 C(float r, float g, float b)
            {
                float3 c = float3(r, g, b) / 255.;
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return GammaToLinearSpace(c);
            #endif
            }
            v2f vert(appdata i)
            {
                v2f o;
                float3 P = i.vertex.xyz, W;
                if (i.a.z > .5) W = P + float3(i.a.x, 0., i.a.y) * i.b.x;
                else
                {
                    float3 v = normalize(_WorldSpaceCameraPos - P), up = UNITY_MATRIX_V[1].xyz;
                    up = normalize(up - v * dot(up, v));
                    P -= v * (i.b.x * .35); // behind him, so it doesn't wash over his far limbs
                    W = P + (normalize(cross(v, up)) * i.a.x + up * i.a.y) * i.b.x;
                }
                o.pos = UnityWorldToClipPos(W);
                o.a = i.a; o.b = i.b;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float k = saturate(1. - length(i.a.xy));
                float4 col = float4(i.a.z > .5 ? C(255, 150, 72) : C(255, 186, 104), k * k * (3. - 2. * k) * i.b.z);
                clip(col.a - .004);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}
