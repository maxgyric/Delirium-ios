// The style as one general material: flame, water, energy ribbon, portal, slash, ring.
// For LineRenderer, TrailRenderer, Particle System, or any mesh with U along and V across.
// Vertex alpha drives EROSION, not transparency: put a 1 -> 0 alpha gradient on the trail or on
// "Color over Lifetime" and the shape is eaten away with hard edges.
Shader "VFX/Toon Erode"
{
    Properties
    {
        [KeywordEnum(Strip, Portal, Slash, Ring)] _Mode ("Shape", Float) = 0
        _C0 ("Shadow", Color) = (0.38,0.12,0.16,1)
        _C1 ("Dark", Color) = (0.64,0.18,0.14,1)
        _C2 ("Mid", Color) = (0.84,0.31,0.13,1)
        _C3 ("Light", Color) = (0.94,0.51,0.20,1)
        _C4 ("Hot", Color) = (0.98,0.80,0.37,1)
        _C5 ("Core", Color) = (0.99,0.95,0.69,1)
        _Erode ("Erode", Range(0,1)) = 0
        _Speed ("Flow speed", Float) = 1.2
        _Tile ("Tiling along", Float) = 2
        _Rough ("Raggedness", Range(0,2)) = 1
        _Tip ("Tapered ends", Range(0,0.5)) = 0.15
        _Seed ("Seed", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull [_Cull] ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _MODE_STRIP _MODE_PORTAL _MODE_SLASH _MODE_RING
            #include "ToonVfx.cginc"
            float4 _C0, _C1, _C2, _C3, _C4, _C5; float _Erode, _Speed, _Tile, _Rough, _Tip, _Seed;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            float fbm(float2 p) { return (n3(float3(p, _Seed)) * .56 + n3(float3(p * 2.03 + 7., _Seed)) * .29 + n3(float3(p * 4.1 + 3., _Seed)) * .15 - .5) * 1.5 + .5; }
            float3 Bands(float v)
            {
                float3 c = _C0.rgb; c = lerp(c, _C1.rgb, Cut(.17, v)); c = lerp(c, _C2.rgb, Cut(.33, v)); c = lerp(c, _C3.rgb, Cut(.50, v)); c = lerp(c, _C4.rgb, Cut(.67, v)); return lerp(c, _C5.rgb, Cut(.84, v));
            }
            float4 frag(v2f i) : SV_Target
            {
                float er = saturate(max(_Erode, 1. - i.color.a)), body, al; float2 uv = i.uv, p = uv * 2. - 1.; float t = _Time.y * _Speed;
            #if defined(_MODE_PORTAL)
                float r = length(p), an = atan2(p.y, p.x), ph = an + 5.2 * log(r + .09) + t * 1.4; float2 s = float2(cos(ph), sin(ph));
                float q = saturate((n3(float3(s * 1.55 + 4., r * 1.3 + _Seed)) * .62 + n3(float3(s * 3.4 + 9., r * 2.6 + _Seed)) * .38 - .5) * 1.7 + .5);
                body = .04 + .86 * pow(r, 1.2) + (q - .5) * 1.10 * _Rough; float R = (.84 + (q - .5) * .24 * _Rough) * (1. - er);
                al = 1. - Cut(R, r); al *= step(r, .995);
            #elif defined(_MODE_SLASH)
                // U along the arc, V = 0 torn inner edge, V = 1 sharp outer edge
                float k = saturate(1. - pow(abs(p.x), 2.4)), st = fbm(float2(uv.x * _Tile - t * .4, uv.y * 9.)), q = (1. - uv.y) / max(k, .001);
                body = 1.02 - q * .95 + (st - .5) * .35 * _Rough; al = Cut(0., 1. - q - (st - .25) * .9 * _Rough * q - er * 1.25 - (st - .5) * er) * step(abs(p.x), .985);
            #elif defined(_MODE_RING)
                float r = length(p), an = atan2(p.y, p.x), o = -1.; [loop] for (int j = 0; j < 9; j++)
                {
                    float f = j, h = h3(float3(f, _Seed, 2.)), len = (.55 + 1.0 * h) * (1. - er) + .001, d = an - f * 2.399 - t * (.3 + h * .5) + 3.14159; d = d - 6.28318 * floor(d / 6.28318) - 3.14159;
                    float kk = saturate(1. - (d / len) * (d / len)); o = max(o, kk < .02 ? -1. : (.012 + .035 * h * _Rough) * pow(kk, 1.3) * (1. - er) - abs(r - lerp(.76, .93, h3(float3(f, _Seed, 5.)))));
                }
                body = saturate(.55 + max(o, 0.) * 14.); al = smoothstep(0., fwidth(r) * 1.5, o);
            #else
                float v = abs(p.y), u = uv.x * _Tile - t, warp = fbm(float2(u * 1.3, uv.y * 3. + t * .3)); float n = fbm(float2(u * 1.1 + warp * .55, (uv.y + (warp - .5) * .28) * 4.6)), n2 = fbm(float2(u * 2.6 + 9., uv.y * 8.));
                float tip = min(smoothstep(0., max(_Tip, 1e-3), uv.x), smoothstep(0., max(_Tip, 1e-3), 1. - uv.x));
                body = (.90 - pow(v, 1.7) * 1.12 + (n - .5) * 1.15 * _Rough) - (1. - tip) * .8; al = Cut(.13 + er * .84, body * (.62 + .46 * n2) + .10 * (1. - v)) * step(v, .985); body *= 1.08;
            #endif
                clip(al - .01); if (er >= 1.) discard;
                return float4(Bands(body) * i.color.rgb, al);
            }
            ENDCG
        }
    }
}
