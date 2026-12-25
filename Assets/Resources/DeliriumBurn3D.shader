// A burning man's fire in 3D, cartoon style (FxBurn.cs; the stylized-vfx-master look: flat colour bands with a crisp
// edge, a hot cream core cooling to a rosy-red rim, eaten open instead of faded). Instanced; _Mode says what:
//   0 a flame (or a drop of one): tongues made round (lathes) and bent along a curve from its root (the instance's
//     place) through _B.xyz to its tip _A.xyz (offsets, metres): FxBurn springs the tip so it trails behind his motion,
//     stretches when fast, wobbles when he stops. Each tongue: a round root, a soft taper, ripples running up it, a
//     slow sway. Coloured by how much it faces the eye (its middle hot, its rim red: the same from every side) and by
//     height; its inside (seen through a hole) coral.
//   1 a smoke puff: a few balls (the mesh), lit from up left of the eye in three flat tones (the shadow lilac), the
//     fire's warm light on its underside while it's near
//   2 an ember: a little diamond
// _A = (tip offset, radius), _B = (bend point offset, seed), _C = (heat, erode, stretch, -) in mode 0;
// _C = (heat, erode, seed, -) in modes 1 and 2 (placed by their matrices).
Shader "Hidden/Delirium/Burn3D"
{
    Properties
    {
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite On AlphaToMask On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            float _Mode;
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _A)
                UNITY_DEFINE_INSTANCED_PROP(float4, _B)
                UNITY_DEFINE_INSTANCED_PROP(float4, _C)
            UNITY_INSTANCING_BUFFER_END(Props)

            // u0 = (height along the tongue -.3..1, angle round it, the tongue's offset from the middle xz)
            // u1 = (the tongue's height as a part of the flame's, its lean out xz, its radius as a part of the flame's)
            // u2 = (its normal's part out, its part along, the tongue's phase, the tongue's number)
            struct appdata
            {
                float4 vertex : POSITION; float3 normal : NORMAL;
                float4 u0 : TEXCOORD0; float4 u1 : TEXCOORD1; float4 u2 : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1;
                float4 l : TEXCOORD2;   // where on the shape (for its noise), and how high (0 root .. 1 tip)
                float4 c : TEXCOORD3;   // heat, erode, seed, stretch
                UNITY_FOG_COORDS(4)
            };

            float h3(float3 p) { p = frac(p * .3183 + .1); p *= 17.; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float n3(float3 x)
            {
                float3 i = floor(x), f = frac(x); f = f * f * (3. - 2. * f);
                return lerp(lerp(lerp(h3(i), h3(i + float3(1,0,0)), f.x), lerp(h3(i + float3(0,1,0)), h3(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(h3(i + float3(0,0,1)), h3(i + float3(1,0,1)), f.x), lerp(h3(i + float3(0,1,1)), h3(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float fbm(float3 p) { return n3(p) * .62 + n3(p * 2.07 + 5.3) * .38; }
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
            // the fire's five flat tones, hot to cool: cream, butter yellow, tangerine, coral, a rosy red rim
            float3 FireTone(float heat)
            {
                float3 c = C(196, 58, 74);
                c = lerp(c, C(240, 96, 62), Cut(.06, heat));
                c = lerp(c, C(255, 152, 64), Cut(.17, heat));
                c = lerp(c, C(255, 211, 102), Cut(.40, heat));
                return lerp(c, C(255, 246, 206), Cut(.72, heat));
            }
            float Time() { return fmod(_Time.y, 900.); } // (wrapped: the noise keeps its precision on a phone)

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float4 A = UNITY_ACCESS_INSTANCED_PROP(Props, _A), B = UNITY_ACCESS_INSTANCED_PROP(Props, _B), K = UNITY_ACCESS_INSTANCED_PROP(Props, _C);
                float3 wp, N;
                if (_Mode < .5)
                {
                    float seed = B.w, t = Time() + seed * 17.;
                    float yy = v.u0.x, an = v.u0.y, s = yy * v.u1.x, tip = saturate(yy), u = saturate((yy - .12) / .88);
                    // the curve: root (0) .. bend (B) .. tip (A); below the root straight on back
                    float3 P = s < 0. ? 2. * B.xyz * s : 2. * (1. - s) * s * B.xyz + s * s * A.xyz;
                    float3 tg = normalize((s < 0. ? 2. * B.xyz : 2. * (1. - 2. * s) * B.xyz + 2. * s * A.xyz) + float3(0., 1e-4, 0.));
                    float3 ref = abs(tg.x) < .9 ? float3(1., 0., 0.) : float3(0., 0., 1.);
                    float3 bz = normalize(cross(ref, tg)), bx = cross(tg, bz); // (bx, tg, bz) turn like (x, y, z): the lathe's faces stay out
                    // the tongue's round: its profile, ripples running up it (more when he's fast), a slow sway
                    float hw = yy < .12 ? sqrt(saturate(1. - (.12 - yy) * (.12 - yy) / (.42 * .42)))
                                        : pow(max(1. - u, 1e-5), 1.15) * (1. + .18 * sin(u * 3.14159));
                    float2 cs = float2(cos(an), sin(an));
                    float rip = n3(float3(cs * 1.3, yy * 2.2 - t * (1.4 + K.z * 2.)) + seed * 13. + v.u2.w * 5.);
                    hw *= .86 + (rip - .5) * .45 * (1. + K.z);
                    float ph = v.u2.z + seed * 6.3;
                    float2 sway = float2(sin(yy * 2.4 - t * 2.1 + ph), cos(yy * 2.0 - t * 1.7 + ph * 1.3)) * .16 * tip * tip;
                    float2 off = v.u0.zw + v.u1.yz * tip * tip + sway;
                    float3 rad = cs.x * bx + cs.y * bz;
                    float3 root = float3(unity_ObjectToWorld[0].w, unity_ObjectToWorld[1].w, unity_ObjectToWorld[2].w);
                    wp = root + P + (off.x * bx + off.y * bz + rad * hw * v.u1.w) * A.w;
                    N = normalize(rad * v.u2.x + tg * v.u2.y);
                    o.l = float4(cs * hw * v.u1.w * 1.8, yy * 1.6 + v.u2.w * 3.7, tip);
                    o.c = float4(K.x, K.y, seed, K.z);
                }
                else
                {
                    wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.)).xyz;
                    N = UnityObjectToWorldNormal(v.normal);
                    o.l = float4(v.vertex.xyz, 0.);
                    o.c = float4(K.x, K.y, K.z, 0.);
                }
                o.w = wp; o.n = N;
                o.pos = UnityWorldToClipPos(wp);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 N = normalize(i.n) * (facing > 0 ? 1. : -1.), V = normalize(_WorldSpaceCameraPos - i.w);
                float heatK = i.c.x, er = i.c.y, seed = i.c.z, t = Time() + seed * 17.;
                float3 col; float al;
                if (_Mode < .5)
                {
                    float ndv = saturate(dot(N, V));
                    float n = n3(i.l.xyz * float3(1.6, 1.6, 1.4) - float3(0., 0., t * 1.3) + seed * 11.);
                    float heat = pow(ndv, 1.4) * (1.05 - i.l.w) + (n - .5) * .18; // the cream core small, low in its middle
                    heat = heat * heatK - (1. - heatK) * .15;
                    if (facing < 0) heat = min(heat, .12); // its inside, through a hole
                    col = FireTone(heat);
                    al = Cut(er * 1.15, fbm(i.l.xyz * 2.2 - float3(0., 0., t * .9) + seed * 7.) + .06);
                }
                else if (_Mode < 1.5)
                {
                    float3 key = normalize(float3(0., .78, 0.) - .48 * UNITY_MATRIX_V[0].xyz + .34 * UNITY_MATRIX_V[2].xyz);
                    float L = dot(N, key), Wm = dot(N, normalize(float3(0., -.9, 0.) + V * .45));
                    col = C(156, 132, 182);                             // shadow: lilac
                    col = lerp(col, C(208, 192, 214), Cut(.10, L));     // mid
                    col = lerp(col, C(250, 243, 240), Cut(.55, L));     // light
                    col = lerp(col, C(255, 180, 142), Cut(1.05 - .6 * heatK, Wm)); // the fire's glow underneath, shrinking as it cools
                    al = Cut(er * 1.15, fbm(i.l.xyz * 2.3 + seed * 5.) + .06);
                }
                else
                {
                    float ndv = saturate(dot(N, V));
                    col = lerp(heatK > .55 ? C(255, 190, 80) : C(240, 110, 70), C(255, 246, 206), Cut(.6, ndv) * step(.4, heatK));
                    al = 1.;
                }
                float4 o = float4(col, al);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }
    }
}
