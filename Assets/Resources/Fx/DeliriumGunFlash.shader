// A gun's flash as a little cloud of burning gas (FxGun.cs draws the box it's in: z along the barrel 0..1, x and y -1..1).
// Marched through, so it's the same fire from any side; its shape by the gun, torn by noise, no two alike. In its few
// hundredths of a second it leaves the muzzle, hollows out and goes from white to orange to nothing.
Shader "Hidden/Delirium/GunFlash"
{
    Properties { _Noise ("Noise", 2D) = "grey" {} [HideInInspector] _Cull ("Cull", Float) = 2 }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off Cull [_Cull] Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Noise;
            float _Seed, _T, _Kind, _Steps; // _Kind: 0 a pistol's, 1 a rifle's star, 2 a shotgun's cloud, 3 a big rifle's with a brake
            struct v2f { float4 pos : SV_POSITION; float3 o : TEXCOORD0; float3 e : TEXCOORD1; };
            v2f vert(float4 v : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v);
                o.o = v.xyz;
                o.e = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz;
                return o;
            }
            float N(float3 p)
            {
                float a = tex2Dlod(_Noise, float4(p.xy * .21 + p.z * float2(.13, -.09) + _Seed * float2(.37, .71), 0, 1)).r;
                float b = tex2Dlod(_Noise, float4(p.zx * .33 + p.y * float2(-.11, .17) + _Seed * float2(.53, .19), 0, 0)).r;
                return a * .6 + b * .4;
            }
            // how much burning gas there, and how hot
            float2 Gas(float3 p)
            {
                float r = length(p.xy), th = atan2(p.y, p.x), z = p.z;
                float3 q = float3(p.xy * 1.5, z * 2.2 - _T * .9);
                float n = N(q * 1.4) - .5, n2 = N(q * 4.2 + 7) - .5;
                float go = _T * .16, d = 0;
                // the main tongue: narrow at the muzzle, a belly, a torn point
                float wide = _Kind > 2.5 ? .30 : _Kind > 1.5 ? .52 : _Kind > .5 ? .26 : .36, len = _Kind > 1.5 && _Kind < 2.5 ? .92 : _Kind > .5 ? .84 : .74;
                float k = saturate((z - go) / len), prof = wide * pow(k + .02, .42) * pow(saturate(1.02 - k), .8) * 1.75;
                d = saturate((prof * (1 + n * 1.7 + n2 * 1.5) - r) / (.06 + .10 * k));
                // side tongues out of a flash hider or a brake
                if (_Kind > .5 && _Kind < 1.5 || _Kind > 2.5)
                {
                    float petals = _Kind > 2.5 ? 2 : 5, a = cos(th * petals + (_Kind > 2.5 ? 0 : _Seed * 9)) * .5 + .5;
                    float reach = (_Kind > 2.5 ? .72 : .66) * (.65 + .7 * frac(_Seed * 3.7 + floor((th + 3.1416) / 6.2832 * petals) * .37));
                    float mid = (_Kind > 2.5 ? .03 : .06) + r * (_Kind > 2.5 ? .05 : .28);
                    float fan = saturate((pow(a, _Kind > 2.5 ? 3 : 5) * (1 + n * 1.6 + n2 * 1.6) - r / reach) * 3) * saturate(1 - abs(z - mid) / (.035 + .11 * r)) * 1.3;
                    d = max(d, fan);
                }
                // hollow as it goes: the gas behind is burnt already
                d *= saturate(1.25 - _T * 1.1 - saturate(_T * 1.8 - .35) * saturate(1 - r / (prof + .05)) * 1.2);
                float core = saturate(1 - r / (prof * .62 + .02)) * saturate(1.15 - k * 1.05);
                core = max(core, saturate(1 - length(float3(p.xy * .8, z)) * 2.6));
                return float2(d, saturate(.34 + core * 1.0 + n * .5 + n2 * .35 - _T * .45));
            }
            float3 Hot(float h)
            {
                float3 c = lerp(float3(.85, .20, .025), float3(3.6, 1.35, .17), smoothstep(.05, .42, h));
                c = lerp(c, float3(8.0, 4.7, 1.45), smoothstep(.40, .72, h));
                return lerp(c, float3(12, 10.2, 7.2), smoothstep(.72, 1, h));
            }
            float4 frag(v2f i) : SV_Target
            {
                // the eye's ray through the box
                float3 d = i.o - i.e, lo = (float3(-1, -1, 0) - i.e) / d, hi = (float3(1, 1, 1) - i.e) / d;
                float3 a = min(lo, hi), b = max(lo, hi);
                float t0 = max(max(a.x, a.y), max(a.z, 0)), t1 = min(b.x, min(b.y, b.z));
                float s = (t1 - t0) / _Steps;
                clip(s);
                float3 p = i.e + d * (t0 + s * frac(52.98 * frac(dot(i.pos.xy, float2(.0671, .00584))))), st = d * s;
                float len = length(st * float3(1, 1, 1.6)), through = 1;
                float3 c = 0;
                [loop] for (float k = 0; k < _Steps; k++, p += st)
                {
                    float2 g = Gas(p);
                    float o = 1 - exp(-g.x * len * 5.5);
                    c += through * o * Hot(g.y);
                    through *= 1 - o * .8;
                }
                float fade = saturate((1 - _T) * 3);
                return float4(c * fade, saturate((1 - through) * 1.15) * fade);
            }
            ENDCG
        }
    }
}
