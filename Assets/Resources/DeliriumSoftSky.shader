// The sandbox's sky (Look.cs): a gradient from a pale horizon up, a soft sun with its glow, painted clouds in three
// tones lit from the sun's side, drifting. _Noise: Blood/BloodNoise (tiling: R smooth, G ragged).
Shader "Delirium/SoftSky"
{
    Properties
    {
        _Noise ("Noise", 2D) = "grey" {}
        _Top ("Top", Color) = (0.2,0.45,0.85,1)
        _Mid ("Middle", Color) = (0.5,0.75,0.95,1)
        _Low ("Horizon", Color) = (0.95,0.92,0.85,1)
        _Ground ("Below", Color) = (0.6,0.65,0.6,1)
        _SunCol ("Sun", Color) = (1,0.9,0.7,1)
        _CloudLit ("Clouds lit", Color) = (1,0.98,0.95,1)
        _CloudShade ("Clouds shaded", Color) = (0.68,0.74,0.88,1)
        _SunDir ("To the sun", Vector) = (0.4,0.6,0.4,0)
        _Cover ("Clouds, how many", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Noise;
            float4 _Top, _Mid, _Low, _Ground, _SunCol, _CloudLit, _CloudShade, _SunDir;
            float _Cover;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            float Cloud(float2 q)
            {
                float t = _Time.y * 0.0016;
                float big = tex2Dlod(_Noise, float4(q * 0.085 + float2(t, 0), 0, 1)).r;
                float puff = tex2Dlod(_Noise, float4(q * 0.19 + float2(t * 1.6, t), 0, 2)).b;   // (rounded heads: the noise's cells)
                float fine = tex2Dlod(_Noise, float4(q * 0.33 + float2(t * 2.4, -t), 0, 1)).g;
                return big * 0.74 + puff * 0.20 + fine * 0.10;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir), s = normalize(_SunDir.xyz);
                float h = d.y, sd = saturate(dot(d, s));
                float3 c = lerp(_Low.rgb, _Mid.rgb, smoothstep(0.0, 0.24, h));
                c = lerp(c, _Top.rgb, smoothstep(0.12, 0.75, h));
                // warmer round the sun, most low down
                c = lerp(c, _SunCol.rgb, pow(sd, 6) * 0.30 * (1 - 0.6 * saturate(h)) + pow(sd, 48) * 0.35);
                if (h > 0.015)
                {
                    float2 q = d.xz / (h + 0.16) * 1.5;
                    float2 to = normalize(s.xz + 1e-4) * 0.13;
                    float n = Cloud(q), n2 = Cloud(q + to);
                    float cut = lerp(0.72, 0.40, _Cover);
                    float a = smoothstep(cut, cut + 0.10, n);
                    // thicker toward the sun: this side's in shade; three painted tones
                    float lit = saturate(0.62 + (n - n2) * 3.6 - (n - cut) * 0.9);
                    lit = lerp(lit, floor(lit * 3 + 0.5) / 3, 0.25);
                    float3 cc = lerp(_CloudShade.rgb, _CloudLit.rgb, lit);
                    cc += _SunCol.rgb * pow(sd, 10) * 0.35 * (1 - a * 0.6);
                    c = lerp(c, cc, a * smoothstep(0.015, 0.17, h) * 0.94);
                }
                // the sun (a cloud over it dims it: a's in c already)
                float disc = smoothstep(0.99925, 0.99955, dot(d, s));
                c += _SunCol.rgb * disc * 2.2;
                c = lerp(c, _Ground.rgb, smoothstep(0.0, -0.12, h));
                return float4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
