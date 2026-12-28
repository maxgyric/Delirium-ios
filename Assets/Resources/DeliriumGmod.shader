// What Garry's Mod addons draw themselves (GmodRender.cs): beams, sprites, meshes, HUD, text, screen effects. Every
// state Source gives them is a property: blending, depth, sides, the stencil, the channels written. Its own
// view-projection (_GwVP: the world's lens, the view model's, an addon's own camera), so it draws the same into the
// view and into a render target. Colours come as Source's (gamma), texture coordinates too (v down).
Shader "Hidden/Delirium/Gmod"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Src ("Src", Float) = 5
        _Dst ("Dst", Float) = 10
        _SrcA ("SrcA", Float) = 1
        _DstA ("DstA", Float) = 10
        _ZWrite ("ZWrite", Float) = 0
        _ZTest ("ZTest", Float) = 4
        _Cull ("Cull", Float) = 0
        _Mask ("Colour mask", Float) = 15
        _StRef ("", Float) = 0
        _StRead ("", Float) = 255
        _StWrite ("", Float) = 255
        _StComp ("", Float) = 8
        _StPass ("", Float) = 0
        _StFail ("", Float) = 0
        _StZFail ("", Float) = 0
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _GwBump, _GwScreenTex;
    float4x4 _GwVP;
    float4 _GwPx;      // 1 / the 2D space's width and height; z: 0 the world, 1 pixels, 2 the whole target
    float4 _GwTint;    // the material's colour and alpha
    float4 _GwUse;     // x: a font's (only its alpha), y: what alpha is cut at, z: the vertices' alpha counts, w: the texture's alpha counts
    float4 _GwUvX, _GwUvY;
    float4 _GwFx0, _GwFx1, _GwFx2;
    struct appdata { float4 v : POSITION; float2 uv : TEXCOORD0; fixed4 c : COLOR; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float4 scr : TEXCOORD1; };
    v2f vert(appdata i)
    {
        v2f o;
        if (_GwPx.z < 0.5) o.pos = mul(_GwVP, float4(i.v.xyz, 1));
        else
        {
            float2 p = _GwPx.z < 1.5 ? float2(i.v.x * _GwPx.x * 2 - 1, 1 - i.v.y * _GwPx.y * 2) : i.v.xy;
            #if UNITY_UV_STARTS_AT_TOP
            p.y = -p.y;
            #endif
            #if defined(UNITY_REVERSED_Z)
            o.pos = float4(p, 1, 1);
            #else
            o.pos = float4(p, -1, 1);
            #endif
        }
        o.uv = float2(dot(_GwUvX.xy, i.uv) + _GwUvX.w, 1 - (dot(_GwUvY.xy, i.uv) + _GwUvY.w));
        o.col = float4(GammaToLinearSpace(i.c.rgb), i.c.a) * _GwTint;
        o.scr = o.pos;
        return o;
    }
    ENDCG
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" }
        // 0: a texture times the colour
        Pass
        {
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            ZWrite [_ZWrite] ZTest [_ZTest] Cull [_Cull] ColorMask [_Mask]
            Stencil { Ref [_StRef] ReadMask [_StRead] WriteMask [_StWrite] Comp [_StComp] Pass [_StPass] Fail [_StFail] ZFail [_StZFail] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                if (_GwUse.x > 0.5) c = float4(1, 1, 1, c.a);
                c.a = _GwUse.w > 0.5 ? c.a : 1;
                clip(c.a - _GwUse.y);
                return c * i.col;
            }
            ENDCG
        }
        // 1: a refraction: what's behind, shifted by its normal map
        Pass
        {
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            ZWrite [_ZWrite] ZTest [_ZTest] Cull [_Cull] ColorMask [_Mask]
            Stencil { Ref [_StRef] ReadMask [_StRead] WriteMask [_StWrite] Comp [_StComp] Pass [_StPass] Fail [_StFail] ZFail [_StZFail] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float4 frag(v2f i) : SV_Target
            {
                float4 n = tex2D(_GwBump, i.uv);
                float2 p = i.scr.xy / i.scr.w * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                p.y = 1 - p.y;
                #endif
                float a = n.a * i.col.a;
                float2 d = (n.xy * 2 - 1) * _GwFx0.x * 0.35 * a;
                return float4(tex2D(_GwScreenTex, saturate(p + float2(d.x, -d.y))).rgb * i.col.rgb, saturate(a * 4));
            }
            ENDCG
        }
        // 2: DrawColorModify: added, brightness, contrast, colour, channels multiplied
        Pass
        {
            Blend Off ZWrite Off ZTest Always Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float3 c = LinearToGammaSpace(tex2D(_MainTex, i.uv).rgb);
                c += _GwFx0.rgb + _GwFx1.x;                    // $pp_colour_add*, brightness
                c *= _GwFx1.y;                                 // contrast
                float g = dot(c, float3(0.299, 0.587, 0.114));
                c = lerp(g.xxx, c, _GwFx1.z);                  // colour
                c += c * _GwFx2.rgb;                           // $pp_colour_mul*
                return float4(GammaToLinearSpace(max(0, c)), 1);
            }
            ENDCG
        }
        // 3: sharpened (x: how much, y: how far), or edges drawn (z: DrawSobel's threshold), or a pattern (DrawTexturize: w)
        Pass
        {
            Blend Off ZWrite Off ZTest Always Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float4 _MainTex_TexelSize;
            float3 At(float2 uv) { return tex2D(_MainTex, uv).rgb; }
            float Grey(float2 uv) { return dot(LinearToGammaSpace(At(uv)), float3(0.299, 0.587, 0.114)); }
            float4 frag(v2f i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy * max(_GwFx0.y, 1);
                float3 c = At(i.uv);
                if (_GwFx0.x > 0)
                {
                    float3 a = (At(i.uv + float2(t.x, 0)) + At(i.uv - float2(t.x, 0)) + At(i.uv + float2(0, t.y)) + At(i.uv - float2(0, t.y))) * 0.25;
                    c = max(0, c + (c - a) * _GwFx0.x * 2);
                }
                if (_GwFx0.z > 0)
                {
                    float gx = Grey(i.uv + t) + 2 * Grey(i.uv + float2(t.x, 0)) + Grey(i.uv + float2(t.x, -t.y)) - Grey(i.uv + float2(-t.x, t.y)) - 2 * Grey(i.uv - float2(t.x, 0)) - Grey(i.uv - t);
                    float gy = Grey(i.uv + t) + 2 * Grey(i.uv + float2(0, t.y)) + Grey(i.uv + float2(-t.x, t.y)) - Grey(i.uv + float2(t.x, -t.y)) - 2 * Grey(i.uv - float2(0, t.y)) - Grey(i.uv - t);
                    c *= 1 - smoothstep(_GwFx0.z, _GwFx0.z * 2.5, sqrt(gx * gx + gy * gy));
                }
                if (_GwFx0.w > 0)
                {
                    // a strip of tiles, dark to light: the one for how bright it is here
                    float g = Grey(i.uv);
                    float n = max(1, _GwFx1.x), k = floor(saturate(g) * (n - 0.01));
                    float2 q = frac(i.uv * _GwFx1.yz);
                    q.x = (k + q.x * 0.98 + 0.01) / n;
                    c = tex2D(_GwBump, q).rgb * lerp(1, c / max(0.05, dot(c, 0.333)), 0.6);
                }
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
