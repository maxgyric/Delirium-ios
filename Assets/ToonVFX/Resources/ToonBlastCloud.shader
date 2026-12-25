// Hollow cel-shaded lobes that are eaten open instead of fading.
// Works in the Built-in pipeline and in URP (plain unlit pass). Not for HDRP.
Shader "VFX/Toon Blast Cloud"
{
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="Transparent-100" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite On ZTest LEqual AlphaToMask On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "ToonVfx.cginc"
            struct appdata { float4 vertex : POSITION; float4 p : TEXCOORD0; float4 a : TEXCOORD1; float4 e : TEXCOORD2; float4 b : TEXCOORD3; };
            struct v2f
            {
                float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 w : TEXCOORD1;
                nointerpolation float4 bite : TEXCOORD2; nointerpolation float4 inst : TEXCOORD3;
            };
            v2f vert(appdata v)
            {
                v2f o; float age = _T - v.a.x, x = saturate(age / v.a.y), g = 1. - (1. - x) * (1. - x) * (1. - x);
                float s = v.p.w * (.22 + .78 * g) * (1. + .07 * max(age - v.a.y, 0.)) * step(0., age);
                float3 c = lerp(float3(0, .55, 0), v.p.xyz, g); c.y += v.a.z * max(age - .1, 0.);
                c.xz *= 1. + (v.e.w > 1.5 ? .17 : .07) * max(age - .2, 0.);
                float3 n = normalize(v.vertex.xyz); float b = n3(n * 1.7 + v.a.w * 3.1);
                float3 w = c + n * s * (.94 + .13 * b) * Bunch(n, v.a.w, v.b.w).w; w.y = max(w.y, .02);
                o.n = n; o.w = w; o.bite = v.b; o.inst = float4(v.e.z, v.e.w, v.a.w, saturate((_T - v.e.x) / v.e.y));
                o.pos = UnityObjectToClipPos(float4(w, 1.)); return o;
            }
            float4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.n); float sd = i.inst.z, e = i.inst.w;
                float big = n3(n * 2.1 + sd * 5.), fine = n3(n * 5.5 + sd * 2.);
                // erosion: a ragged ball grows and bites the lobe open
                float br = pow(max(e, 1e-5), .72) * 2.35, d = distance(n, i.bite.xyz * 1.12) + (big - .5) * .55 * smoothstep(0., .25, e) + (fine - .5) * .12;
                float w = fwidth(d) + 1e-4, al = e <= 0. ? 1. : smoothstep(br - w * .5, br + w * .5, d);
                if (e >= 1.) al = 0.;
                clip(al - .02);
                bool inside = facing < 0;
                float3 m = normalize(lerp(n, Bunch(n, sd, i.bite.w).xyz, .80));
                float l = dot(inside ? -n : m, KeyLightOS()) + (big - .5) * .34 + (fine - .5) * .08;
                float3 cam = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.)).xyz;
                float V = abs(dot(m, normalize(cam - i.w)));
                // temperature: hot heart, cools with time from the outside in
                float a = _T - _Hit, ap = max(a, 0.), r = length((i.w - float3(0, .8, 0)) * float3(1., .80, 1.));
                float heat = 4.9 * exp(-pow(ap / .80, 2.2)) + i.inst.x - r * .92 * smoothstep(.0, .24, a) + (big - .5) * .55 + (l < .42 ? .35 : 0.) * smoothstep(.2, .4, a);
                if (inside) heat += .9 * exp(-ap * ap);
                if (i.inst.y > .5 && i.inst.y < 1.5) heat = min(heat, 1.3 - a * 1.5);
                int row = (int)clamp(floor(heat + .5), 0., 4.);
                // rolled hook on small lobes
                float3 t1 = normalize(cross(i.bite.xyz, float3(.3, 1., .2))), t2 = cross(i.bite.xyz, t1); float2 q = float2(dot(n, t1), dot(n, t2));
                float hook = Cut(length(q - float2(.10, .16)), .66) * (1. - Cut(length(q - float2(.30, .30)), .60)) * step(dot(n, i.bite.xyz), .95) * (1. - step(.5, i.bite.w));
                float3 col = Tone(row, 0);
                col = lerp(col, Tone(row, 1), Cut(-.12, l));
                col = lerp(col, Tone(row, 2), Cut(.42, l));
                col = lerp(col, Tone(row, 3), Cut(.80, l + (1. - V) * .32) * Cut(.30, 1. - V) * (1. - Cut(.86, 1. - V)));
                col = lerp(col, l > .42 ? Tone(row, 1) : Tone(row, 0), hook * .95);
                float innerLight = Cut(.45, l);
                if (inside) col = lerp(Tone(row, 0), Tone(row, 1), innerLight);
                float lip = 1. - Cut(br + .085 * (1. - e * .6), d);
                if (e > 0.) col = lerp(col, inside ? Tone(row, 1) : Tone(row, 2), lip);
                return float4(col, al);
            }
            ENDCG
        }
    }
}
