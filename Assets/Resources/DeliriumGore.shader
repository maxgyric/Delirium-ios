// A wounded man's look (FxGore.cs; the way Dummy Lab draws its bodies, made here from scratch): his materials as
// Delirium/Lit or Delirium/Toon drew them, and on them what the shots did, worked out where each point of him was in
// his bind pose (the mesh's fourth texture coordinates: the same place however he's bent):
//  - the bullets' holes: a tube each, from where it went in to where it came out (or stopped), its width there;
//    cut through his skin and clothes, its edge a dark bruised ring; inside him (the back faces seen through a hole)
//    dark flesh;
//  - blood on him: a volume over his bind pose (red: blood, green: bruises), painted where he bleeds and where it
//    runs down him; uneven at its edges, standing up off him, wet (the sky and the sun in it), thin red to nearly
//    black where it's thick; dry and brown a while after he stops bleeding (_BloodDry);
//  - pale as he loses blood.
Shader "Delirium/Gore"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Sheen ("Shine", Range(0,1)) = 0
        _MainTex ("Albedo", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0
        _Toon ("Toon light", Float) = 0
        _ShadowLevel ("Shadow side brightness (toon)", Range(0,1)) = 0.72
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        _EmissionMap ("Emission map", 2D) = "white" {}
        _EmissionBase ("Emission tinted by the texture", Range(0,1)) = 0
        _GoreVol ("Blood and bruises (bind pose volume)", 3D) = "black" {}
        _OrigCull ("The material's own culling (2: its back faces not drawn)", Float) = 2
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Gore vertex:vert addshadow fullforwardshadows
        #pragma target 3.5
        #include "DeliriumSoft.cginc"

        sampler2D _MainTex, _EmissionMap;
        sampler3D _GoreVol;
        fixed4 _Color, _EmissionColor;
        half _Cutoff, _Toon, _ShadowLevel, _EmissionBase;
        float4 _GoreMin, _GoreInv;          // the volume's corner and 1 / its size (bind pose space, m)
        float4 _HoleA[40], _HoleB[40];      // each hole: its two ends (xyz) and its width there (w, radius)
        float4 _HoleWA[40], _HoleWB[40];    // each hole's tube in the world now: its ends (w: how near its line counts as through it)
        float _BloodDry;                    // how dry the blood on him is (0..1)
        half _Sheen;
        float4 _HoleLo, _HoleHi;            // a box round all the holes and what shows round them (bind pose)
        float _HoleN, _Pale, _OrigCull, _Inside;  // _Inside: his skin (a closed mesh: every back face of it is inside him)

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
            float3 refPos;
            float3 worldPos;
            float3 worldNormal;
            float face : VFACE;
        };

        struct GoreOut
        {
            half3 Albedo, Normal, Emission;
            half3 Bump;     // the blood's surface: how it leans off his (world)
            half Specular, Gloss, Alpha;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.refPos = v.texcoord3.xyz;
        }

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float Noise(float3 x)
        {
            float3 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // how near two segments come
        float SegSeg(float3 p1, float3 q1, float3 p2, float3 q2)
        {
            float3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = max(dot(d1, d1), 1e-8), e = max(dot(d2, d2), 1e-8), f = dot(d2, r), c = dot(d1, r), b = dot(d1, d2);
            float den = a * e - b * b;
            float s = den > 1e-8 ? saturate((b * f - c * e) / den) : 0;
            float t = (b * s + f) / e;
            if (t < 0) { t = 0; s = saturate(-c / a); }
            else if (t > 1) { t = 1; s = saturate((b - c) / a); }
            return length(p1 + d1 * s - (p2 + d2 * t));
        }

        // meat: dark red, its fibres, wet
        half3 Meat(float3 p)
        {
            float fib = Noise(float3(p.x * 40.0, p.y * 260.0, p.z * 40.0) + Noise(p * 25.0) * 3.0);
            float blot = Noise(p * 90.0);
            half3 m = lerp(half3(0.62, 0.1, 0.08), half3(0.3, 0.025, 0.02), saturate(blot * 0.8 + fib * 0.4));
            m = lerp(m, half3(0.78, 0.42, 0.38), smoothstep(0.82, 0.95, Noise(p * 55.0)) * 0.6); // (pale fat, gristle)
            return m;
        }

        half4 LightingGore(GoreOut s, half3 lightDir, half3 viewDir, half atten)
        {
            half3 N = normalize(s.Normal + s.Bump);
            half ndl = dot(N, lightDir);
            half diff = _Toon > 0.5 ? lerp(_ShadowLevel, 1.0, smoothstep(-0.05, 0.2, ndl) * lerp(0.5, 1.0, atten)) : 0;
            half3 sun = _Toon > 0.5 ? _LightColor0.rgb * diff : SoftSun(ndl, atten, _LightColor0.rgb);
            half3 h = normalize(lightDir + viewDir);
            half nh = max(0, dot(N, h));
            half spec = (pow(nh, 260.0) * 3.5 + pow(nh, 50.0) * 0.35) * s.Gloss * atten * step(0, ndl);
            return half4(s.Albedo * sun + _LightColor0.rgb * (spec + SoftShine(N, lightDir, viewDir, atten, s.Specular)), 1);
        }

        void surf (Input IN, inout GoreOut o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color * IN.color;
            clip(c.a - _Cutoff);
        #ifdef UNITY_PASS_SHADOWCASTER
            // (his shadow, and the depth: only his shape. The holes are too small to show in it, and it's drawn several
            // times over: this shader's whole work in each was what made the game slow once somebody had been shot)
            o.Alpha = 1;
        #else
            float3 p = IN.refPos;

            // the holes: cut, and a ring round each; how near the nearest one's tube is (inside him: its channel)
            float ring = 0, near = 1, rim = 0;
            int n = (int)_HoleN;
            if (any(p < _HoleLo.xyz) || any(p > _HoleHi.xyz)) n = 0; // (nowhere near one)
            [loop] for (int i = 0; i < 40; i++)
            {
                if (i >= n) break;
                float3 a = _HoleA[i].xyz, ab = _HoleB[i].xyz - a;
                float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-8));
                float r = lerp(_HoleA[i].w, _HoleB[i].w, t);
                float d = length(p - (a + ab * t));
                if (d > r * 1.3 + max(r * 1.69 + 0.004, 0.03)) continue; // (further than anything of it shows)
                // torn: a big one's edge uneven
                float tear = saturate(r * 60.0 - 0.4), rr = r;
                if (tear > 0) rr = r * (1.0 + tear * 0.6 * (Noise(p * 260.0) - 0.5));
                clip(d - rr);
                ring = max(ring, 1.0 - saturate((d - rr) / (rr * 1.3 + 0.004)));
                rim = max(rim, 1.0 - saturate((d - rr) / 0.0025));
                near = min(near, saturate((d - rr) / 0.03));
            }

            float3 uvw = (p - _GoreMin.xyz) * _GoreInv.xyz;
            float4 g = tex3D(_GoreVol, uvw);
            // blood: how much there is here, how fast that changes on the screen (worked out before any branch)
            float blood = max(g.r, ring * 0.9);
            float aa = fwidth(blood) + 0.02;
            float3 wn = normalize(IN.worldNormal);
            float3 vd = normalize(_WorldSpaceCameraPos - IN.worldPos);
            float3 sx = ddx(IN.worldPos), sy = ddy(IN.worldPos);

            // a back face: inside him, seen through a hole (his skin's: all of them; another mesh's: where the line from
            // the eye to it passes through a hole's tube); else as the material had it (not drawn, or its other side)
            bool inside = false;
            if (IN.face < 0)
            {
                inside = _Inside > 0.5;
                if (!inside)
                {
                    int holes = (int)_HoleN;
                    float3 cam = _WorldSpaceCameraPos;
                    [loop] for (int j = 0; j < 40; j++)
                    {
                        if (j >= holes) break;
                        if (SegSeg(cam, IN.worldPos, _HoleWA[j].xyz, _HoleWB[j].xyz) < _HoleWA[j].w) { inside = true; break; }
                    }
                }
                if (!inside && _OrigCull > 1.5) clip(-1);
            }

            // pale with the blood he's lost (a little blue)
            half lum = dot(c.rgb, half3(0.3, 0.59, 0.11));
            c.rgb = lerp(c.rgb, lerp(lum.xxx, c.rgb, 0.45) * 1.08 + half3(-0.02, 0.0, 0.03), _Pale);
            // bruises
            c.rgb = lerp(c.rgb, c.rgb * half3(0.5, 0.33, 0.45), saturate(g.g * 1.4) * 0.85);
            // the hole's ring: torn skin, dark, and right at its edge the meat under it
            c.rgb = lerp(c.rgb, half3(0.2, 0.025, 0.02), ring * 0.92);
            if (rim > 0) c.rgb = lerp(c.rgb, Meat(p) * 1.1, rim * 0.85);
            // blood: soaked in where it's thin, dark and wet where it's thick; its edge uneven. (Its edge is never below
            // 0.165: under that there's none, and none of this is worked out)
            float m = 0, deep = 0, hgt = 0;
            if (!inside && blood > 0.165 - aa * 0.5)
            {
                float grain = Noise(p * 70.0) * 0.6 + Noise(p * 190.0) * 0.4;
                float edge = 0.165 + (Noise(p * 38.0) * 0.7 + grain * 0.3) * 0.12;
                m = smoothstep(edge - aa * 0.5, edge + aa * 0.5 + 0.03, blood);
                // how thick it stands: a film just in from its edge, then deep
                deep = saturate((blood - edge) * 2.2);
                half3 red = lerp(half3(0.25, 0.005, 0.003), half3(0.030, 0.0004, 0.0004), 1.0 - exp(-deep * 3.4));
                red = lerp(red, half3(0.045, 0.0075, 0.0035) * (0.8 + 0.5 * grain), _BloodDry);
                c.rgb = lerp(c.rgb, red, m * lerp(0.93, 0.985, saturate(deep * 2.0)));
                hgt = (sqrt(saturate((blood - edge) * 3.5) + 0.002) + grain * 0.12) * 0.0042 * m;
            }
            o.Gloss = m * (0.45 + 0.55 * deep) * (1.0 - 0.8 * _BloodDry);
            o.Specular = _Sheen * (1 - m); // (his own skin's shine: a mannequin's)
            // its surface: rounded up from its edge, lumpy (Mikkelsen's: from how its height changes on the screen)
            float hx = ddx(hgt), hy = ddy(hgt);
            half3 sky = 0;
            o.Bump = 0;
            if (m > 0)
            {
                float3 r1 = cross(sy, wn), r2 = cross(wn, sx);
                float det = dot(sx, r1);
                float3 grad = sign(det) * (hx * r1 + hy * r2) / max(abs(det), 1e-9);
                o.Bump = -clamp(grad, -1.2, 1.2) * m * (1.0 - 0.6 * _BloodDry);
                // the sky in it
                float3 bn = normalize(wn + o.Bump);
                float fr = 0.035 + 0.965 * pow(1.0 - saturate(dot(bn, vd)), 5.0);
                sky = max(0, ShadeSH9(half4(reflect(-vd, bn), 1))) * half3(1.0, 0.75, 0.7) * fr * o.Gloss * (_Toon > 0.5 ? 0.6 : 1.0);
            }

            if (inside)
            {
                // meat: deeper (darker) the nearer the bullet's channel, a glint of wet
                half3 meat = Meat(p) * lerp(0.3, 1.0, near);
                o.Albedo = meat * 0.25;
                o.Gloss = 0;
                o.Specular = 0;
                o.Bump = 0;
                o.Emission = meat * 0.55 + smoothstep(0.75, 0.95, Noise(p * 140.0)) * half3(0.25, 0.08, 0.07);
            }
            else
            {
                o.Albedo = c.rgb;
                o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb * lerp(fixed3(1, 1, 1), c.rgb, _EmissionBase) * (1 - m) + sky
                    + (_Toon > 0.5 ? 0 : SoftRim(wn, vd, c.rgb) * 0.8 * (1 - m));
            }
            o.Alpha = 1;
        #endif
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
