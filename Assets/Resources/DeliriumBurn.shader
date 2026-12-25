// A burning man, cartoon style (FxBurn.cs; the stylized-vfx-master look: flat colour bands with a crisp edge, a hot
// cream core cooling to a rosy-red rim, shapes eaten open instead of faded). One dynamic mesh of quads, every quad's
// shape drawn here from its corner (uv0.xy):
//   0 flame  - three soft tongues rooted on a limb, swaying slowly, the edge rippling upward; leans along uv2.xyz
//   1 lick   - a little drop of flame that broke off a tip and rises, cooling and eaten away
//   2 puff   - a smoke puff of a few round balls, three tones (shadows lilac), a warm underside while near the fire
//   3 ember  - a tiny diamond spark
//   4 glow   - the soft warm halo round him (the only soft thing)
//   5 floor  - the same glow lying on the floor under him
// uv0 = (corner x, corner y, kind, seed), uv1 = (half width, height, heat, erode), uv2 = (lean xyz, push to the eye).
// Alpha-blended; the quads come sorted far to near from the CPU.
Shader "Hidden/Delirium/Burn"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; float4 c : TEXCOORD2; };
            struct v2f { float4 pos : SV_POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; UNITY_FOG_COORDS(2) };

            float h3(float3 p) { p = frac(p * .3183 + .1); p *= 17.; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float n3(float3 x)
            {
                float3 i = floor(x), f = frac(x); f = f * f * (3. - 2. * f);
                return lerp(lerp(lerp(h3(i), h3(i + float3(1,0,0)), f.x), lerp(h3(i + float3(0,1,0)), h3(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(h3(i + float3(0,0,1)), h3(i + float3(1,0,1)), f.x), lerp(h3(i + float3(0,1,1)), h3(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float fbm(float2 p, float s) { return n3(float3(p, s)) * .62 + n3(float3(p * 2.07 + 5.3, s + 3.1)) * .38; }
            // a hard step with a one pixel soft edge
            float Cut(float e, float x) { float w = fwidth(x) * .75 + 1e-5; return smoothstep(e - w, e + w, x); }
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
                float kind = i.a.z;
                if (kind > 4.5) W = P + float3(i.a.x * i.b.x, 0., i.a.y * i.b.y); // the floor's glow lies flat
                else
                {
                    float3 v = normalize(_WorldSpaceCameraPos - P);
                    float3 camUp = UNITY_MATRIX_V[1].xyz, cu = normalize(camUp - v * dot(camUp, v));
                    float3 up = cu;
                    if (kind < 1.5 || (kind > 2.5 && kind < 3.5))
                    {
                        // flames, licks, embers stand along their lean, turned to face the eye round it; seen from
                        // straight above (the lean almost toward the eye) they ease into facing it outright
                        float3 u = i.c.xyz - v * dot(i.c.xyz, v); float lu = length(u);
                        up = normalize(lerp(cu, u / max(lu, 1e-4), saturate((lu - .2) / .35)));
                    }
                    float3 right = normalize(cross(v, up));
                    W = P + v * i.c.w + right * (i.a.x * i.b.x) + up * (i.a.y * i.b.y);
                }
                o.pos = mul(UNITY_MATRIX_VP, float4(W, 1.));
                o.a = i.a; o.b = i.b;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            // one tongue of a flame (in the flame's units): a round root, a soft taper to its tip at h, a slow S sway
            float Drop(float x, float y, float cx, float slant, float h, float w, float ph, float t, float ex)
            {
                float yy = y / h, tip = saturate(yy), u = saturate((yy - .12) / .88);
                float sway = sin(yy * 2.4 - t * 2.1 + ph) * .16 * tip * tip + sin(t * 1.2 + ph * 1.7) * .06 * tip;
                float xx = (x - cx - slant * tip * tip) / w - sway;
                float hw = yy < .12 ? sqrt(saturate(1. - (.12 - yy) * (.12 - yy) / (.42 * .42))) : pow(max(1. - u, 1e-5), ex) * (1. + .18 * sin(u * 3.14159));
                return (hw - .06 - abs(xx)) * w;
            }
            // a ball of a smoke puff: the nearest ball's surface gives the normal, the union the outline
            void Ball(float2 q, float2 c, float r, float z0, inout float best, inout float3 N, inout float f)
            {
                float2 d = q - c; float d2 = dot(d, d), z = sqrt(max(r * r - d2, 0.));
                if (d2 < r * r && z + z0 > best) { best = z + z0; N = float3(d / r, z / r); }
                f = max(f, r - sqrt(d2));
            }

            // the fire's five flat tones, hot to cool: cream, butter yellow, tangerine, coral, a rosy red rim
            float3 FireTone(float heat)
            {
                float3 c = C(196, 58, 74);
                c = lerp(c, C(240, 96, 62), Cut(.06, heat));
                c = lerp(c, C(255, 152, 64), Cut(.17, heat));
                c = lerp(c, C(255, 211, 102), Cut(.40, heat));
                return lerp(c, C(255, 246, 206), Cut(.72, heat));
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 q = i.a.xy; float kind = i.a.z, seed = i.a.w, heatK = i.b.z, er = i.b.w;
                float t = fmod(_Time.y, 900.) + seed * 17.; // (wrapped: the noise keeps its precision on a phone)
                float4 col;
                if (kind < .5)
                {
                    // ---- flame: x -1..1 across, y from -.32 (under the root) to 1 (the tip); three tongues, the middle
                    // one tallest, the side ones leaning out, the edge rippling upward
                    float n = fbm(float2(q.x * 1.5, q.y * 2.0 - t * 1.3) + seed * 13., seed);
                    float x = q.x * (1. + (n - .5) * .25), s1 = frac(seed * 3.7) < .5 ? 1. : -1., ph = seed * 6.3;
                    float f = Drop(x, q.y, 0., 0., 1., .64, ph, t, 1.15);
                    f = max(f, Drop(x, q.y, -.32 * s1, -.18 * s1, .72 + .07 * sin(t * 1.7 + seed), .46, ph + 2.1, t * 1.1, 1.));
                    f = max(f, Drop(x, q.y, .32 * s1, .16 * s1, .54 + .06 * sin(t * 2.1 + seed * 2.), .42, ph + 4.2, t * .95, 1.));
                    float heat = saturate(f / .70) * (1.2 - saturate(q.y) * 1.2) + (n - .5) * .12;
                    heat = heat * heatK - (1. - heatK) * .15;
                    float hole = fbm(q * float2(2.6, 2.0) + float2(seed * 7., -t * .9), seed + 9.);
                    float al = Cut(0., f - er * .15) * Cut(er * 1.15, hole + .06);
                    col = float4(FireTone(heat), al);
                }
                else if (kind < 1.5)
                {
                    // ---- lick: a drop, round below, pointed above
                    float y = q.y, x = q.x - sin(y * 2.5 + t * 2.6) * .10 * saturate(y + .2);
                    float hw = y < -.25 ? sqrt(saturate(1. - (y + .25) * (y + .25) / (.7 * .7))) * .7 : .7 * pow(saturate(1. - (y + .25) / 1.25), 1.15);
                    float s = abs(x) / max(hw, 1e-3);
                    float heat = ((1. - s) * (1.05 - saturate(y * .5 + .5) * .6)) * heatK - (1. - heatK) * .2;
                    float hole = fbm(q * 2.4 + seed * 5., seed + 2.);
                    float al = Cut(0., hw - abs(x)) * Cut(er * 1.15, hole + .06);
                    col = float4(FireTone(heat), al);
                }
                else if (kind < 2.5)
                {
                    // ---- puff: a little cluster of round balls, lit from up left in three flat tones (the shadow
                    // lilac), the fire's warm light on its underside while it's near; holes eat it at the end
                    float best = -9., f = -9.; float3 N = float3(0., 0., 1.);
                    Ball(q, float2(0., -.12), .58, .12, best, N, f);
                    for (int k = 0; k < 3; k++)
                    {
                        float an = seed * 6.283 + k * 2.094 + sin(seed * 13. + k) * .5;
                        Ball(q, float2(cos(an) * .36, sin(an) * .36 * .85 + .06), .36 + .08 * frac(seed * 7.3 + k * .37), 0., best, N, f);
                    }
                    float L = dot(N, normalize(float3(-.45, .62, .64))), Wm = dot(N, normalize(float3(.2, -.85, .45)));
                    float3 c = C(156, 132, 182);
                    c = lerp(c, C(208, 192, 214), Cut(.10, L));
                    c = lerp(c, C(250, 243, 240), Cut(.55, L));
                    c = lerp(c, C(255, 180, 142), Cut(1.05 - .6 * heatK, Wm));
                    float hole = fbm(q * 2.3 + seed * 5., seed + 4.);
                    col = float4(c, Cut(0., f) * Cut(er * 1.15, hole + .06));
                }
                else if (kind < 3.5)
                {
                    // ---- ember: a little diamond, cream in the middle
                    float dd = abs(q.x) + abs(q.y) * .75;
                    float3 c = lerp(heatK > .55 ? C(255, 190, 80) : C(240, 110, 70), C(255, 246, 206), Cut(.5, 1. - dd) * step(.4, heatK));
                    col = float4(c, Cut(0., 1. - dd - er));
                }
                else
                {
                    // ---- glow: soft (round him, or on the floor)
                    float r = length(q), k = saturate(1. - r);
                    float3 c = kind > 4.5 ? C(255, 150, 72) : C(255, 186, 104);
                    col = float4(c, k * k * (3. - 2. * k) * heatK);
                }
                clip(col.a - .004);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}
