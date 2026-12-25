#ifndef TOON_VFX_INCLUDED
#define TOON_VFX_INCLUDED
#include "UnityCG.cginc"

// 5 rows (cold smoke .. white heat) x 4 tones (shadow, mid, light, highlight). Set from C#.
float4 _Ramp[20];
float _T, _Hit;

float3 Tone(int row, int c) { return _Ramp[clamp(row, 0, 4) * 4 + c].rgb; }

float h3(float3 p) { p = frac(p * .3183 + .1); p *= 17.; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float n3(float3 x)
{
    float3 i = floor(x), f = frac(x); f = f * f * (3. - 2. * f);
    return lerp(lerp(lerp(h3(i), h3(i + float3(1,0,0)), f.x), lerp(h3(i + float3(0,1,0)), h3(i + float3(1,1,0)), f.x), f.y),
                lerp(lerp(h3(i + float3(0,0,1)), h3(i + float3(1,0,1)), f.x), lerp(h3(i + float3(0,1,1)), h3(i + float3(1,1,1)), f.x), f.y), f.z);
}
// hard step with a one pixel soft edge. Fragment shader only.
float Cut(float e, float x) { float w = fwidth(x) * .75 + 1e-5; return smoothstep(e - w, e + w, x); }

// key light that turns with the camera: every side is the good side, like in painted effects
float3 KeyLightWS() { return normalize(float3(0, .78, 0) - .48 * UNITY_MATRIX_V[0].xyz + .34 * UNITY_MATRIX_V[2].xyz); }
float3 KeyLightOS() { return normalize(mul((float3x3)unity_WorldToObject, KeyLightWS())); }

// one big ball that is a bunch of smaller ones. xyz = normal, w = radius
float4 Bunch(float3 n, float seed, float k)
{
    if (k < .5) return float4(n, 1.);
    float4 o = float4(n, .90); float tw = seed * 2.1;
    [loop] for (int i = 0; i < 9; i++)
    {
        float f = i, z = 1. - 2. * (f + .5) / 9., q = sqrt(1. - z * z), a = f * 2.39996 + tw;
        float h = frac(sin(f * 12.98 + seed * 7.3) * 43758.5);
        float3 c = float3(q * cos(a), z, q * sin(a)) * (.50 + .12 * h); float r = .44 + .13 * h;
        float b = dot(n, c), D = r * r - (dot(c, c) - b * b);
        if (D > 0.) { float t = b + sqrt(D); if (t > o.w) o = float4(normalize(n * t - c), t); }
    }
    return o;
}
#endif
