// Solid flat bits, all moved in the vertex shader. type: 0 ray, 1 ember, 2 dart (anticipation), 3 orb
Shader "VFX/Toon Blast Bits"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Transparent-100" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "ToonVfx.cginc"
            struct appdata { float4 vertex : POSITION; float4 v : TEXCOORD0; float4 a : TEXCOORD1; float4 r : TEXCOORD2; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; nointerpolation float4 c : TEXCOORD1; };
            float outC(float x) { x = 1. - saturate(x); return 1. - x * x * x; }
            float3 Along(float3 p, float3 d) { float3 x = normalize(cross(d, abs(d.y) > .9 ? float3(1, 0, 0) : float3(0, 1, 0))); return x * p.x + d * p.y + cross(x, d) * p.z; }
            v2f vert(appdata i)
            {
                v2f o; float3 p = i.vertex.xyz, w = 0; float a = _T - _Hit, type = i.v.w, x = saturate(_T / _Hit); o.n = p; o.c = 0;
                if (type < .5)
                {   // a = (delay, length, width, reach)
                    float k = (a - .03 - i.a.x) / .42, on = step(0., k) * step(k, 1.), W = i.a.z * (1. - k * k) * on, L = i.a.y * pow(max(sin(min(1., k * 1.35 + .12) * 3.1416), 0.), .7) * (1. - k * .35) * on;
                    w = i.v.xyz * (1. + (i.a.w - 1.) * outC(k)) + float3(0, .7, 0) + Along(p * float3(W, L, W), i.v.xyz); o.c.rgb = i.r.w > .5 ? Tone(4, 2) : Tone(3, 2);
                }
                else if (type < 1.5)
                {   // a = (delay, life, radius, chip), r = (axis * 1, spin); i.v = velocity
                    float k = a - i.a.x, kp = max(k, 0.), dr = (1. - exp(-1.9 * kp)) / 1.9, on = step(0., k) * step(k, i.a.y), q = saturate(kp / i.a.y);
                    float s = i.a.z * min(1., kp * 14.) * (1. - q * q * q) * on; float3 c = float3(i.v.x * dr, max(.8 + i.v.y * dr - 2.3 * kp * kp, i.a.z), i.v.z * dr);
                    float3 l = p * s * (i.a.w > .5 ? float3(1.7, 1., .7) : 1.), ax = normalize(i.r.xyz); float an = kp * i.r.w, co = cos(an), si = sin(an);
                    w = c + l * co + cross(ax, l) * si + ax * dot(ax, l) * (1. - co);
                    float3 col = lerp(Tone(4, 2), Tone(3, 2), saturate(kp * 4.)); col = lerp(col, Tone(2, 1), saturate(kp * 2.2 - .5)); o.c.rgb = lerp(col, Tone(1, 0), saturate(kp * 1.8 - 1.1) * (frac(i.r.w * 7.7) > .35 ? 1. : .2));
                }
                else if (type < 2.5)
                {
                    float k = outC(x / .4) * step(a, 0.); w = i.v.xyz * (.95 - .45 * x * x) + float3(0, .55, 0) + Along(p * float3(.035, .17 * (1. - x * .7), .035) * k, i.v.xyz); o.c.rgb = Tone(3, 2);
                }
                else
                {   // swells, then squeezes right before the hit
                    float z = max(x - .55, 0.) / .45, s = .30 * outC(x / .45) * (1. - .55 * z * z) * step(a, 0.); w = p * s + float3(0, .55, 0); o.c.a = 1.;
                }
                o.pos = UnityObjectToClipPos(float4(w, 1.)); return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float l = dot(normalize(i.n + 1e-5), KeyLightOS()); float3 orb = lerp(Tone(2, 1), Tone(3, 1), Cut(-.05, l)); orb = lerp(orb, Tone(4, 1), Cut(.62, l));
                return float4(i.c.a > .5 ? orb : i.c.rgb, 1.);
            }
            ENDCG
        }
    }
}
