// What the sandbox itself is made of: the mannequins, its floor and blocks, the land round it (Look.cs). One colour with
// a soft light on it (DeliriumSoft.cginc) and, by _Pattern, something drawn in the world's own metres:
//   0 plain   1 stone tiles (two sizes, each its own shade, worn joints)   2 painted plaster (a wash of _Color2, darker
//   toward the floor)   3 grass and hills (patches of _Color2)
// The mesh's vertex colour tints it (the trees).
Shader "Delirium/Soft"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Color2 ("Second colour", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Pattern ("Pattern", Float) = 0
        _Sheen ("Shine", Range(0,1)) = 0.35
        _Tint ("Vertex colours", Float) = 0
        _Sway ("Moved by the wind (by the colour's alpha)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf SoftLook fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "DeliriumSoft.cginc"
        #include "Fx/DeliriumAir.cginc"

        sampler2D _MainTex;
        fixed4 _Color, _Color2;
        half _Pattern, _Sheen, _Tint, _Sway;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
            fixed4 tint;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            if (_Sway > 0) v.vertex.xyz += AirSway(v.vertex.xyz) * (v.color.a * v.color.a * _Sway);
            half3 t = v.color.rgb;
        #ifndef UNITY_COLORSPACE_GAMMA
            t = GammaToLinearSpace(t);
        #endif
            o.tint = fixed4(lerp(half3(1, 1, 1), t, _Tint), 1);
        }

        half4 LightingSoftLook(SurfaceOutput s, half3 lightDir, half3 viewDir, half atten)
        {
            half3 c = s.Albedo * SoftSun(dot(s.Normal, lightDir), atten, _LightColor0.rgb);
            c += _LightColor0.rgb * SoftShine(s.Normal, lightDir, viewDir, atten, s.Gloss);
            return half4(c, 1);
        }

        float H2(float2 p) { p = frac(p * float2(0.1031, 0.1130)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
        float N2(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(H2(i), H2(i + float2(1, 0)), f.x), lerp(H2(i + float2(0, 1)), H2(i + float2(1, 1)), f.x), f.y);
        }

        // stone tiles: x how far from the nearest joint (m), y the tile's own number
        float2 Tiles(float2 p)
        {
            // rows of 1.5 m, half of them shifted; every so often a tile cut in four
            float2 q = p / 1.5;
            q.x += 0.5 * fmod(abs(floor(q.y)), 2);
            float2 id = floor(q), f = frac(q);
            float size = 1.5;
            if (H2(id + 7.7) < 0.22) { float2 g = f * 2; id = id * 2 + floor(g) + 0.37; f = frac(g); size = 0.75; }
            float2 e = min(f, 1 - f) * size;
            return float2(min(e.x, e.y), H2(id + 1.3));
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            half3 c = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb * IN.tint.rgb;
            half gloss = _Sheen;
            float3 p = IN.worldPos;
            half3 n = IN.worldNormal;
            if (_Pattern > 0.5 && _Pattern < 1.5)
            {
                if (n.y > 0.5)
                {
                    float2 t = Tiles(p.xz);
                    float px = max(fwidth(p.x), fwidth(p.z));
                    float far = saturate(px / 0.06);                    // (the joints melt away far off)
                    float wear = N2(p.xz * 7.0) * 0.6 + N2(p.xz * 23.0) * 0.4;
                    float joint = 1 - smoothstep(0.010 + 0.012 * wear, 0.026 + 0.014 * wear + px, t.x);
                    c = lerp(c, _Color2.rgb, (t.y - 0.35) * 0.55 * (1 - far * 0.6));
                    c *= 0.95 + 0.10 * wear;
                    c *= 0.93 + 0.14 * N2(p.xz * 0.23);                 // (broad stains)
                    c *= 1 + 0.10 * smoothstep(0.07, 0.03, t.x) * (1 - joint) * (1 - far); // (their edges catch the light)
                    c = lerp(c, c * half3(0.60, 0.56, 0.60), joint * (1 - far));
                    gloss *= 0.6 + 0.6 * t.y;
                }
                else c *= 0.72;
            }
            else if (_Pattern > 1.5 && _Pattern < 2.5)
            {
                float2 q = abs(n.y) > 0.5 ? p.xz : abs(n.x) > 0.5 ? p.zy : p.xy;
                float wash = N2(q * 1.3) * 0.55 + N2(q * 5.0 + 3.1) * 0.30 + N2(q * 21.0) * 0.15;
                c = lerp(c, _Color2.rgb, smoothstep(0.35, 0.8, wash) * 0.45);
                c *= n.y > 0.5 ? 1.05 : lerp(0.80, 1.0, smoothstep(0.0, 1.1, p.y));
            }
            else if (_Pattern > 2.5)
            {
                float a = N2(p.xz * 0.045) * 0.6 + N2(p.xz * 0.16) * 0.4, b = N2(p.xz * 1.1) * 0.6 + N2(p.xz * 4.3) * 0.4;
                float near = saturate(1 - fwidth(p.x) / 0.5);
                c = lerp(c, _Color2.rgb * IN.tint.rgb, smoothstep(0.34, 0.66, a + (b - 0.5) * 0.35 * near));
                c *= 0.92 + 0.16 * b * near;
                // the clouds' shadows going over
                c *= lerp(0.76, 1.03, smoothstep(0.36, 0.60, N2((p.xz - _AirWind.xy * _Time.y * 2.6) * 0.011) * 0.7 + N2((p.xz - _AirWind.xy * _Time.y * 3.1) * 0.031) * 0.3));
                gloss = 0;
            }
            o.Albedo = c;
            o.Gloss = gloss;
            o.Emission = SoftRim(normalize(n), normalize(_WorldSpaceCameraPos - p), c) * (_Pattern > 2.5 ? 0.35 : 1);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
