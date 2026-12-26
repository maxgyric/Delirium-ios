// The picture after the 3D view is drawn (Look.cs, on the phone and the PC, not in a headset):
//   0 what glows, taken out and halved   1 halved again (13 taps: no flicker)   2 back up, wider, added
//   3 how shut in each point is (corners, under feet), from the depth   4 that smoothed, not over edges   5 all together:
//   shade, glow, colours (a little contrast, cool darks, warm lights, bright things kept their colour), a vignette;
//   in slow motion (FxSlow.cs) the edges fall away, colours part, and the air is bent where bullets have gone
Shader "Hidden/Delirium/Post"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    #pragma target 3.0
    sampler2D _MainTex, _Glow, _Shade;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    float4 _MainTex_TexelSize;
    float4 _Lens;    // tan of half the view across, and up; half a pixel of the depth across, and up
    float4 _Step;    // the smoothing's way
    float _GlowMuch, _ShadeMuch, _Grade;
    float _Slow, _Pulse;                         // how much slow motion; the ring going out as it starts, 0..1 (0: none)
    float4 _WakeA[6], _WakeB[6], _WakeC[6];      // a bullet's way: its ends (where on the screen, how wide, 1 / how far), C: how strong, how old, metres long
    float2 Bent(float2 uv, out float shine)
    {
        float2 asp = float2(_MainTex_TexelSize.z * _MainTex_TexelSize.y, 1), off = 0;
        shine = 0;
        for (int i = 0; i < 6; i++)
        {
            float4 a = _WakeA[i], b = _WakeB[i], c = _WakeC[i];
            if (c.x <= 0) continue;
            float2 p = (uv - a.xy) * asp, d = (b.xy - a.xy) * asp;
            float t = saturate(dot(p, d) / max(dot(d, d), 1e-6)), w = lerp(a.z, b.z, t);
            float2 n = p - d * t;
            float l = length(n), x = l / max(w, 1e-5);
            if (x >= 1) continue;
            // (where along it, in metres: even in the world, not on the screen)
            float s = t * b.w / max(lerp(a.w, b.w, t), 1e-5) * c.z;
            float ring = sin(s * 10 - c.y * 22), walls = sin(x * 9.42) * (1 - x) * (1 - x);
            float k = c.x * walls * (.55 + .45 * ring);
            off += n / max(l, 1e-5) * k * w * .9;
            shine += k * .34;
        }
        float2 q = (uv - .5) * asp;
        float r = length(q), ring = exp(-pow((r - _Pulse * 1.25) / .085, 2)) * step(.001, _Pulse) * (1 - _Pulse);
        off -= q / max(r, 1e-4) * ring * .035;
        return uv + off / asp;
    }
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

    float3 Tap(float2 uv) { return min(tex2D(_MainTex, uv).rgb, 12); }
    float Luma(float3 c) { return dot(c, float3(0.25, 0.6, 0.15)); }
    float3 Down(float2 uv)
    {
        float2 t = _MainTex_TexelSize.xy;
        float3 a = Tap(uv + t * float2(-1, -1)) + Tap(uv + t * float2(1, -1)) + Tap(uv + t * float2(-1, 1)) + Tap(uv + t * float2(1, 1));
        float3 b = Tap(uv + t * float2(-2, 0)) + Tap(uv + t * float2(2, 0)) + Tap(uv + t * float2(0, -2)) + Tap(uv + t * float2(0, 2));
        return a * 0.15 + b * 0.075 + Tap(uv) * 0.1;
    }
    // (at half its size a pixel's middle is on the edge between two of the depth's: to the middle of one, or rounding picks now one, now the other)
    float Eye(float2 uv) { uv += _Lens.zw; return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0))); }
    float3 At(float2 uv) { float z = Eye(uv); return float3(((uv + _Lens.zw) * 2 - 1) * _Lens.xy * z, z); }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float3 c = Down(i.uv);
                float m = max(c.r, max(c.g, c.b));
                // a soft knee: from 0.75 up it begins to, over 1.05 all of it does
                float k = clamp(m - 0.75, 0, 0.6);
                k = max(k * k / 1.2, m - 1.05);
                return float4(c * max(k, 0) / max(m, 1e-4), 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(Down(i.uv), 1); }
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 c = Tap(i.uv) * 4;
                c += (Tap(i.uv + t * float2(1, 0)) + Tap(i.uv - t * float2(1, 0)) + Tap(i.uv + t * float2(0, 1)) + Tap(i.uv - t * float2(0, 1))) * 2;
                c += Tap(i.uv + t) + Tap(i.uv - t) + Tap(i.uv + t * float2(1, -1)) + Tap(i.uv + t * float2(-1, 1));
                return float4(c / 16, 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #define N 10
            float4 frag(v2f i) : SV_Target
            {
                float3 p = At(i.uv);
                if (p.z > 70) return 1;
                // which way it faces: from whichever neighbours are on the same surface
                float2 t = _Step.xy;
                float3 l = p - At(i.uv - float2(t.x, 0)), r = At(i.uv + float2(t.x, 0)) - p, d = p - At(i.uv - float2(0, t.y)), u = At(i.uv + float2(0, t.y)) - p;
                float3 n = normalize(cross(abs(u.z) < abs(d.z) ? u : d, abs(r.z) < abs(l.z) ? r : l));
                if (dot(n, p) > 0) n = -n;
                // 0.55 m round it on the screen
                float2 rad = min(0.55 / (p.z * _Lens.xy * 2), 0.16);
                float turn = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) * 6.28318;
                float sum = 0;
                for (int k = 0; k < N; k++)
                {
                    float a = (k + 0.5) / N, th = a * 6.28318 * 3 + turn;
                    float2 at = i.uv + float2(cos(th), sin(th)) * a * rad;
                    if (any(at != saturate(at))) continue;      // (off the screen: nothing's known there)
                    float3 v = At(at) - p;
                    float vv = dot(v, v), f = max(0.42 - vv, 0) / 0.42;
                    sum += f * f * max(0, dot(v, n) - 0.006 - 0.0016 * p.z) / sqrt(vv + 1e-4);
                }
                float ao = saturate(1 - sum * 5.2 / N);
                return lerp(ao, 1, smoothstep(35, 70, p.z));
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float z = Eye(i.uv), sum = tex2D(_MainTex, i.uv).r, w = 1;
                for (int k = -3; k <= 3; k++)
                {
                    if (k == 0) continue;
                    float2 uv = i.uv + _Step.xy * k;
                    float a = saturate(1 - abs(Eye(uv) - z) / (0.06 + 0.03 * z)) * (1 - abs(k) * 0.14);
                    sum += tex2Dlod(_MainTex, float4(uv, 0, 0)).r * a;
                    w += a;
                }
                return sum / w;
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float shine = 0;
                float3 c;
                float2 q = i.uv - 0.5;
                if (_Slow > .001)
                {
                    uv = Bent(uv, shine);
                    float2 part = q * dot(q, q) * .034 * _Slow;
                    c = float3(tex2Dlod(_MainTex, float4(uv + part, 0, 0)).r, tex2Dlod(_MainTex, float4(uv, 0, 0)).g, tex2Dlod(_MainTex, float4(uv - part, 0, 0)).b);
                }
                else c = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
                // shut in: darker and cooler, not black; what shines by itself stays
                float ao = lerp(1, tex2Dlod(_Shade, float4(uv, 0, 0)).r, _ShadeMuch * (1 - smoothstep(0.7, 1.3, Luma(c))));
                c *= lerp(float3(0.30, 0.25, 0.36), 1, ao);
                c += tex2Dlod(_Glow, float4(uv, 0, 0)).rgb * _GlowMuch * (1 + _Slow * .7) + shine * .5 * saturate(Luma(c) + .25);
                // colours
                float3 g = max(c, 0);
                float m = max(g.r, max(g.g, g.b));
                float up = m > 0.78 ? 0.78 + 0.22 * (1 - exp(-(m - 0.78) / 0.30)) : m;     // (nothing burnt out)
                g *= up / max(m, 1e-4);
                g = lerp(g, up.xxx, 0.35 * saturate((m - 1.2) / 3));
                float y = Luma(g);
                float y2 = y < 0.18 ? 0.18 * pow(max(y, 1e-5) / 0.18, 1.13) : lerp(y, 1 - (1 - y) * pow((1 - y) / 0.82, 0.10), 0.8);
                g *= y2 / max(y, 1e-5);
                g = lerp(y2.xxx, g, 1.13);
                g += float3(-0.0015, 0.0003, 0.0055) * (1 - smoothstep(0, 0.22, y2));
                g *= lerp(float3(1, 1, 1), float3(1.025, 1.0, 0.955), smoothstep(0.2, 0.9, y2));
                if (_Slow > .001)
                {
                    // cooler and quieter toward the edges, warm where the light is, darker round
                    float out_ = smoothstep(.04, .42, dot(q, q));
                    float3 still = lerp(Luma(g).xxx, g, lerp(.94, .38, out_));
                    still *= lerp(float3(.86, .97, 1.13), float3(1.05, 1.0, .93), smoothstep(.10, .75, Luma(g)));
                    g = lerp(g, still * (1 - out_ * .50), _Slow);
                }
                g *= 1 - dot(q, q) * 0.42;
                c = lerp(saturate(c), saturate(g), _Grade);
                // (no bands in the sky)
                c += (frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) - 0.5) / 255 * (0.2 + sqrt(saturate(y2)));
                return float4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
