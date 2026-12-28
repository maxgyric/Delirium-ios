// A Source model of an addon's (GmodModel.cs): a view model, the hands on it, a model its Lua draws. Skinned here (three
// bones a vertex, their matrices straight into the world), lit as Source's VertexLitGeneric by the sandbox's sun, sky
// and nearby lights: $bumpmap, $phong, $rimlight, $selfillum, $detail, $envmap (the sky's colours stand in for the
// cubemap). _GwVP: the view model's own lens, its depth squeezed to the front (it's never inside a wall).
Shader "Hidden/Delirium/GmodModel"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Src ("Src", Float) = 1
        _Dst ("Dst", Float) = 0
        _SrcA ("SrcA", Float) = 1
        _DstA ("DstA", Float) = 10
        _ZWrite ("ZWrite", Float) = 1
        _ZTest ("ZTest", Float) = 4
        _Cull ("Cull", Float) = 2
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
    sampler2D _MainTex, _GwBump, _GwDetail, _GwPhongTex, _GwSelfTex;
    float4x4 _GwVP;
    float4 _GwB[384];
    float4 _GwEye, _GwTint, _GwUse;   // use: x lit, y cut at, z the texture's alpha counts, w half lambert
    float4 _GwUvX, _GwUvY;
    float4 _GwPhong;                  // boost, exponent, on, exponent texture
    float4 _GwFres, _GwPhTint, _GwRim; // rim: boost, exponent, on, albedo tint
    float4 _GwSelf, _GwDet, _GwEnv;   // self: tint, on (2: its own mask); detail: scale, blend, mode, on; env: tint, on (2: masked by the base's alpha)
    float4 _GwHas;                    // x a normal map
    float4 _GwSunDir, _GwSunCol, _GwUp, _GwMid, _GwDown;
    float4 _GwPtPos[4], _GwPtCol[4];
    struct appdata { float4 v : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float3 b : TEXCOORD1; float3 w : TEXCOORD2; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; };
    float3 Bone(float k, float4 p) { int i = (int)(k + 0.5) * 3; return float3(dot(_GwB[i], p), dot(_GwB[i + 1], p), dot(_GwB[i + 2], p)); }
    v2f vert(appdata i)
    {
        v2f o;
        float4 p = float4(i.v.xyz, 1), n = float4(i.n, 0);
        o.wp = Bone(i.b.x, p) * i.w.x + Bone(i.b.y, p) * i.w.y + Bone(i.b.z, p) * i.w.z;
        o.n = Bone(i.b.x, n) * i.w.x + Bone(i.b.y, n) * i.w.y + Bone(i.b.z, n) * i.w.z;
        o.pos = mul(_GwVP, float4(o.wp, 1));
        o.uv = float2(dot(_GwUvX.xy, i.uv) + _GwUvX.w, 1 - (dot(_GwUvY.xy, i.uv) + _GwUvY.w));
        return o;
    }
    ENDCG
    SubShader
    {
        Tags { "Queue"="Geometry" "IgnoreProjector"="True" }
        Pass
        {
            Blend [_Src] [_Dst], [_SrcA] [_DstA]
            ZWrite [_ZWrite] ZTest [_ZTest] Cull [_Cull] ColorMask [_Mask]
            Stencil { Ref [_StRef] ReadMask [_StRead] WriteMask [_StWrite] Comp [_StComp] Pass [_StPass] Fail [_StFail] ZFail [_StZFail] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float3 Turned(float3 n, float3 p, float2 uv, float3 m)
            {
                float3 dx = ddx(p), dy = ddy(p);
                float2 ux = ddx(uv), uy = ddy(uv);
                float3 a = cross(dy, n), b = cross(n, dx);
                float3 t = a * ux.x + b * uy.x, s = a * ux.y + b * uy.y;
                float k = rsqrt(max(max(dot(t, t), dot(s, s)), 1e-20));
                return normalize(t * k * m.x + s * k * m.y + n * m.z);
            }
            float3 Sky(float3 n) { return n.y > 0 ? lerp(_GwMid.rgb, _GwUp.rgb, n.y) : lerp(_GwMid.rgb, _GwDown.rgb, -n.y); }
            float4 frag(v2f i, float side : VFACE) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float baseA = c.a;
                clip((_GwUse.z > 0.5 ? c.a : 1) - _GwUse.y);
                float3 add = 0;
                if (_GwDet.w > 0.5)
                {
                    float2 du = float2(i.uv.x, i.uv.y) * _GwDet.x;
                    float4 d = tex2D(_GwDetail, du);
                    int m = (int)(_GwDet.z + 0.5);
                    if (m == 0) c.rgb *= lerp(1, 2 * d.rgb, _GwDet.y);
                    else if (m == 1) c.rgb += d.rgb * _GwDet.y;
                    else if (m == 2 || m == 3) c.rgb = lerp(c.rgb, d.rgb, d.a * _GwDet.y);
                    else if (m == 5 || m == 6) add = d.rgb * _GwDet.y;
                    else if (m == 8) c.rgb *= lerp(1, d.rgb, _GwDet.y);
                    else c.rgb = lerp(c.rgb, d.rgb, _GwDet.y * 0.5);
                }
                float3 albedo = c.rgb * _GwTint.rgb;
                float a = _GwUse.z > 0.5 ? c.a * _GwTint.a : _GwTint.a;
                if (_GwUse.x < 0.5) return float4(albedo + add, a);

                float3 n = normalize(i.n) * (side < 0 ? -1 : 1);
                float gloss = 1;
                if (_GwHas.x > 0.5)
                {
                    float4 t = tex2D(_GwBump, i.uv);
                    n = Turned(n, i.wp, i.uv, t.xyz * 2 - 1);
                    gloss = t.a;
                }
                float3 v = normalize(_GwEye.xyz - i.wp), l = _GwSunDir.xyz;
                float nl = dot(n, l);
                float w = _GwUse.w > 0.5 ? (nl * 0.5 + 0.5) * (nl * 0.5 + 0.5) : saturate((nl + 0.1) / 1.1);
                float3 light = _GwSunCol.rgb * w + Sky(n);
                float3 r = reflect(-v, n);
                float expo = _GwPhong.y, tint = 0;
                if (_GwPhong.w > 0.5) { float4 q = tex2D(_GwPhongTex, i.uv); expo = 1 + 149 * q.r; tint = q.g; }
                float3 spec = _GwPhong.z > 0.5 ? _GwSunCol.rgb * pow(saturate(dot(r, l)), max(1, expo)) * saturate(nl * 4) : 0;
                for (int k = 0; k < 4; k++)
                {
                    float3 d = _GwPtPos[k].xyz - i.wp;
                    float len = length(d) + 1e-4, f = saturate(1 - len * _GwPtPos[k].w);
                    d /= len;
                    f *= f;
                    light += _GwPtCol[k].rgb * f * saturate(dot(n, d) * 0.7 + 0.3);
                    if (_GwPhong.z > 0.5) spec += _GwPtCol[k].rgb * f * pow(saturate(dot(r, d)), max(1, expo));
                }
                float e = 1 - saturate(dot(n, v));
                float3 col = albedo * light;
                if (_GwPhong.z > 0.5)
                {
                    float f2 = e * e;
                    float fr = f2 > 0.5 ? lerp(_GwFres.y, _GwFres.z, 2 * f2 - 1) : lerp(_GwFres.x, _GwFres.y, 2 * f2);
                    float3 pt = _GwRim.w > 0.5 ? lerp(_GwPhTint.rgb, albedo, tint) : _GwPhTint.rgb;
                    col += spec * gloss * _GwPhong.x * fr * pt;
                }
                if (_GwRim.z > 0.5) col += Sky(v) * pow(e, 4) * _GwRim.x * saturate(n.y * 0.5 + 0.5) * gloss;
                if (_GwEnv.w > 0.5)
                {
                    float mask = _GwEnv.w > 1.5 ? 1 - baseA : gloss;
                    float horizon = smoothstep(-0.15, 0.25, r.y);
                    col += lerp(_GwDown.rgb, _GwUp.rgb * 1.4, horizon) * _GwEnv.rgb * mask * (0.35 + 0.65 * e * e) + _GwSunCol.rgb * _GwEnv.rgb * mask * pow(saturate(dot(r, l)), 60);
                }
                if (_GwSelf.w > 0.5)
                {
                    float3 m = _GwSelf.w > 1.5 ? tex2D(_GwSelfTex, i.uv).rgb : baseA.xxx;
                    col = lerp(col, albedo * _GwSelf.rgb * 1.6, saturate(m));
                }
                return float4(col + add, a);
            }
            ENDCG
        }
        // 1: only its depth (into the depth picture the corners' shade is worked out of)
        Pass
        {
            ZWrite On ZTest LEqual Cull [_Cull] ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { clip((_GwUse.z > 0.5 ? tex2D(_MainTex, i.uv).a : 1) - _GwUse.y); return 0; }
            ENDCG
        }
    }
}
