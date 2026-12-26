// Dust and smoke (FxDust.cs): quads facing the eye, each playing one of four runs of a smoke simulation
// (Tools/fx/dustsim.c), 64 frames. The textures hold how bright every pixel is lit from the right, left, above, below,
// the eye and behind, so the puff is lit by whatever sun and sky there is, and turns with neither it nor the eye. Between
// two frames each pixel is carried along by its own motion (DustFlow), so it stays smooth in slow motion.
//   uv0: corner (-1..1), frame, run (0,1 a puff; 2,3 a jet off a surface)   uv1: size, turn, how much sun gets to it, soft
//   uv2: the surface it came off (normal, distance): it fades into it instead of being cut   uv3: a jet's way; colour
Shader "Hidden/Delirium/Dust"
{
    Properties { _A ("Right, left, above, alpha", 2D) = "black" {} _B ("Below, eye, behind", 2D) = "black" {} _Flow ("Motion", 2D) = "grey" {} }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off Cull Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            sampler2D _A, _B, _Flow;
            float4 _GunLight; // where a gun last flashed, and how bright still (FxGun.cs)
            struct appdata { float4 v : POSITION; float4 c : COLOR; float4 a : TEXCOORD0; float4 b : TEXCOORD1; float4 p : TEXCOORD2; float4 d : TEXCOORD3; };
            struct v2f
            {
                float4 pos : SV_POSITION; float4 c : COLOR; float4 a : TEXCOORD0; float4 w : TEXCOORD1; float4 p : TEXCOORD2;
                float3 r : TEXCOORD3; float3 u : TEXCOORD4; float2 b : TEXCOORD5; UNITY_FOG_COORDS(6)
            };
            v2f vert(appdata i)
            {
                v2f o;
                float3 e = normalize(_WorldSpaceCameraPos - i.v.xyz), up = UNITY_MATRIX_V[1].xyz, r;
                float2 k = i.a.xy;
                if (i.a.w > 1.5)
                {
                    // a jet stands on its surface, along its way (looked at down its way: a round of it)
                    float3 s = i.d.xyz - e * dot(i.d.xyz, e);
                    float l = length(s);
                    up = l > .05 ? s / l : up;
                    r = normalize(cross(up, e));
                    k.y = k.y + lerp(.15, .94, smoothstep(.1, .7, l));
                    k.y *= lerp(.75, 1, l);
                    k.x *= i.b.y > 3.14 ? -1 : 1;
                }
                else
                {
                    up = normalize(up - e * dot(up, e));
                    r = cross(up, e);
                    float s, c;
                    sincos(i.b.y, s, c);
                    float3 r2 = r * c + up * s;
                    up = up * c - r * s;
                    r = r2;
                }
                float3 w = i.v.xyz + (r * k.x + up * k.y) * i.b.x * .5;
                o.pos = UnityWorldToClipPos(w);
                o.c = i.c;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.c.rgb = GammaToLinearSpace(o.c.rgb);
                #endif
                o.a = i.a;
                o.w = float4(w, distance(w, _WorldSpaceCameraPos));
                o.p = i.p;
                o.r = i.a.w > 1.5 && i.b.y > 3.14 ? -r : r;
                o.u = up;
                o.b = i.b.zw;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            // a point of a cell (0..1, y up) in the whole texture
            float2 At(float2 q, float f, float run)
            {
                q = clamp(q, .006, .994);
                float2 cell = float2(fmod(f, 8), floor(f / 8)) + 8 * float2(fmod(run, 2), floor(run / 2));
                return float2((cell.x + q.x) / 16, 1 - (cell.y + 1 - q.y) / 16);
            }
            float4 frag(v2f i) : SV_Target
            {
                float run = floor(i.a.w + .5), fr = clamp(i.a.z, 0, 62.99), f = floor(fr), t = fr - f;
                float2 q = i.a.xy * .5 + .5;
                float2 m0 = (tex2D(_Flow, At(q, f, run)).rg - .502) * .09375, m1 = (tex2D(_Flow, At(q, f + 1, run)).rg - .502) * .09375;
                float2 q0 = At(q - m0 * t, f, run), q1 = At(q + m1 * (1 - t), f + 1, run);
                float4 A = lerp(tex2D(_A, q0), tex2D(_A, q1), t);
                float al = A.a * i.c.a;
                // into the ground softly; not in the eye's face
                al *= saturate((dot(i.w.xyz, i.p.xyz) - i.p.w) / max(i.b.y, 1e-3)) * saturate((i.w.w - .25) / .6);
                clip(al - .003);
                float3 B = lerp(tex2D(_B, q0), tex2D(_B, q1), t).rgb;
                float3 e = normalize(_WorldSpaceCameraPos - i.w.xyz), l = _WorldSpaceLightPos0.xyz, r = normalize(i.r), u = normalize(i.u);
                float3 L = float3(dot(l, r), dot(l, u), dot(l, e)), Lp = max(L, 0), Ln = max(-L, 0);
                Lp *= Lp; Ln *= Ln;
                float six = Lp.x * A.r + Ln.x * A.g + Lp.y * A.b + Ln.y * B.r + Lp.z * B.g + Ln.z * B.b;
                float all = (A.r + A.g + A.b + B.r + B.g + B.b) / 6;
                float3 n = normalize(r * (A.r - A.g) + u * (A.b - B.r) + e * (.25 + B.g - B.b));
                float3 sky = max(0, ShadeSH9(float4(n, 1)));
                float3 c = i.c.rgb * (_LightColor0.rgb * six * 1.12 * i.b.x + sky * (.42 + .75 * all));
                float3 g = _GunLight.xyz - i.w.xyz;
                float gd = dot(g, g);
                g *= rsqrt(gd + 1e-4);
                c += i.c.rgb * float3(1, .56, .22) * _GunLight.w * (.35 + .65 * saturate(dot(n, g))) * (.4 + all) / (1 + gd * 5);
                float4 o = float4(c, al);
                UNITY_APPLY_FOG(i.fogCoord, o);
                o.rgb *= o.a;
                return o;
            }
            ENDCG
        }
    }
}
