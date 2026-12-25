// Flat layers of the blast. _Layer: 0 ground light + shadow, 1 ground arcs, 2 flare, 3 impact star, 4 glow
Shader "VFX/Toon Blast Fx"
{
    Properties
    {
        _Layer ("Layer", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Z Test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest [_ZTest] Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "ToonVfx.cginc"
            float _Layer;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 u : TEXCOORD0; };
            float outC(float x) { x = 1. - saturate(x); return 1. - x * x * x; }
            v2f vert(appdata v)
            {
                v2f o; o.u = v.vertex.xy; float a = _T - _Hit;
                if (_Layer < 1.5)
                {
                    float2 s = _Layer < .5 ? float2(7.5, .02) : float2(6.2, .04);
                    o.pos = UnityObjectToClipPos(float4(o.u.x * s.x, s.y, o.u.y * s.x, 1.)); return o;
                }
                float3 cam = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.)).xyz, d = normalize(cam - float3(0, 1, 0)), c; float size;
                if (_Layer < 2.5) { c = float3(d.x, d.y * .35, d.z) * 2.95 + float3(0, .95, 0); size = .5 + .95 * outC((a - .12) / .18); }
                else if (_Layer < 3.5) { c = d * .3 + float3(0, 1, 0); size = 1.1 + 2.3 * outC(a / .10); }
                else { c = float3(0, 1.4, 0); size = a < .12 ? 9. : 6.5; }
                float3 w = mul(unity_ObjectToWorld, float4(c, 1.)).xyz; float k = length(float3(unity_ObjectToWorld[0].x, unity_ObjectToWorld[1].x, unity_ObjectToWorld[2].x));
                w += (UNITY_MATRIX_V[0].xyz * o.u.x + UNITY_MATRIX_V[1].xyz * o.u.y) * size * k;
                o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.)); return o;
            }
            float Star(float2 p, float n, float sd, float inr)
            {
                float t = atan2(p.y, p.x) / 6.28318 * n, i = floor(t), f = t - i, id = i < 0. ? i + n : i;
                float L = lerp(.58, 1., h3(float3(id, sd, 1.))), c = .5 + (h3(float3(id, sd, 4.)) - .5) * .35, k = f < c ? f / c : (1. - f) / (1. - c);
                return length(p) / lerp(inr, L, pow(max(k, 1e-4), 2.6));
            }
            float4 Ground(float2 u)
            {
                float r = length(u) * 7.5, a = _T - _Hit, ap = max(a, 0.);
                float sh = smoothstep(.05, .45, a) * (1. - smoothstep(.95, 1.9, a)) * .50 * (1. - smoothstep(.8, 3.7, r));
                float x = (r - 3.85) / .55; sh = max(sh, .22 * smoothstep(.1, .5, a) * (1. - smoothstep(.75, 1.3, a)) * exp(-x * x));
                float fl = exp(-pow(ap / .085, 2.)) * step(0., a) * exp(-r * .22), gl = smoothstep(0., .1, a) * exp(-max(a - .15, 0.) * 3.) * exp(-pow(r / 4.2, 2.)) * .55;
                float pre = smoothstep(0., .1, _T) * step(a, 0.) * exp(-r * r * .9) * .45, li = saturate(max(max(fl * .85, gl), pre)) * smoothstep(7.5, 5., r);
                float3 lc = lerp(Tone(2, 2), Tone(4, 1), saturate(fl)); float al = max(li, sh);
                return float4(lerp(Tone(0, 0) * .35, lc, li / max(li + sh, 1e-3)), al);
            }
            float4 Arcs(float2 u)
            {
                float r = length(u) * 6.2, t = atan2(u.y, u.x), a = _T - _Hit, w = fwidth(r) * 1.3;
                if (a < 0.)
                {   // two arcs close in before the hit
                    float x = _T / _Hit, R = lerp(1.46, .51, x * x), q = pow(abs(cos(t + _T * 5.)), 2.), e = abs(r - R) - .095 * q * (1. - .4 * x);
                    return float4(Tone(3, 1), (1. - smoothstep(0., w, e)) * step(.12, q) * smoothstep(0., .25, x));
                }
                float g = 1. - pow(1. - saturate(a / .50), 3.), o = 0.;
                [loop] for (int i = 0; i < 7; i++)
                {
                    float k = i, s = h3(float3(k, 2., 7.)), len = max((.55 + .75 * s) * (1. - smoothstep(.35, .85, a)), .01);
                    float d = t - (k * 2.399 + a * (.5 + s)) + 3.14159; d = d - 6.28318 * floor(d / 6.28318) - 3.14159;
                    float q = max(1. - (d / len) * (d / len), 0.), R = (4. + .85 * h3(float3(k, 5., 1.))) * g + .18 * a, W = (.035 + .11 * s) * pow(q, 1.3) * (1. - smoothstep(.25, .9, a) * .6);
                    o = max(o, (1. - smoothstep(0., w, abs(r - R) - W)) * step(.001, q));
                }
                return float4(lerp(Tone(4, 2), Tone(3, 2), smoothstep(.2, .6, a)), o);
            }
            float4 frag(v2f i) : SV_Target
            {
                float a = _T - _Hit; float4 c = 0; float2 u = i.u;
                if (_Layer < .5) c = Ground(u);
                else if (_Layer < 1.5) c = Arcs(u);
                else if (_Layer < 2.5)
                {
                    float s = Star(u + float2(0., .12), 9., 6., .34) * (1. + .5 * step(u.y, -.05) * abs(u.y)), x = saturate((a - .12) / .5), w = min(fwidth(s), .2), k = 1. - smoothstep(.45, 1., x) * .85;
                    c = float4(lerp(Tone(3, 2), Tone(4, 2), 1. - smoothstep(k * .80 - w, k * .80, s)), (1. - smoothstep(k - w, k, s)) * step(.12, a) * step(a, .62));
                }
                else if (_Layer < 3.5)
                {
                    float s = Star(u, 13., 2., .30), x = a / .17, w = min(fwidth(s), .2), hole = smoothstep(.35, 1., x) * .95;
                    float3 k = lerp(Tone(2, 0), Tone(3, 1), 1. - smoothstep(.84 - w, .84, s)); k = lerp(k, Tone(4, 1), 1. - smoothstep(.70 - w, .70, s)); k = lerp(k, Tone(4, 3), 1. - smoothstep(.42 - w, .42, s));
                    c = float4(k, (1. - smoothstep(1. - w, 1., s)) * (x > .55 ? smoothstep(hole - w, hole, s) : 1.) * step(0., a) * step(a, .17));
                }
                else
                {
                    float ap = max(a, 0.), f = step(0., a) * exp(-pow(ap / .075, 2.)), b = smoothstep(0., .12, a) * exp(-max(a - .2, 0.) * 2.6);
                    c = float4(lerp(Tone(2, 2), Tone(4, 2), f), pow(max(1. - length(u), 0.), 2.2) * (f * .95 + b * .32));
                }
                c.a += (h3(float3(i.pos.xy, 1.)) - .5) * .012 * step(.003, c.a);      // dither, no rings in soft glow
                clip(c.a - .003); return c;
            }
            ENDCG
        }
    }
}
