// Blood, lit: what every blood shader here shares. A liquid that swallows light as it gets thicker (a thin film
// bright red, a deep drop nearly black), wet on top: the sky mirrored more at a glance, a hard glint of the sun. As it
// dries it loses the shine and goes brown.
#ifndef DELIRIUM_BLOOD
#define DELIRIUM_BLOOD
#include "UnityCG.cginc"
#include "UnityLightingCommon.cginc"
float _BloodNow; // (Time.time: Fx.cs)

// thick: how deep it is to look through, 0..1 (1: a couple of mm and more)
float3 BloodColour(float thick, float dry)
{
    float3 thin = float3(.36, .008, .005), deep = float3(.027, .0003, .0003);
    float3 c = lerp(deep, thin, exp(-thick * 4.2));
    return lerp(c, float3(.030, .0050, .0025) + c * .25, dry);
}

float3 BloodSky(float3 r) { return max(0, ShadeSH9(float4(r, 1))); }

// n: the surface, v: to the eye, back: how much light comes through it from behind
// mirror: how bright what it mirrors is just there (1: the plain sky)
float3 BloodLit(float3 n, float3 v, float thick, float dry, float back, float mirror)
{
    float3 l = _WorldSpaceLightPos0.xyz, sun = _LightColor0.rgb * (_WorldSpaceLightPos0.w < .5);
    float3 c = BloodColour(thick, dry);
    float nl = saturate(dot(n, l)), nv = saturate(dot(n, v));
    float3 o = c * (sun * nl + BloodSky(n));
    o += float3(.34, .010, .006) * sun * pow(saturate(dot(v, -l) * .5 + .5), 3) * exp(-thick * 5) * back;
    float gloss = 1 - dry * .82;
    float f = .022 + .978 * pow(1 - nv, 5);
    float3 r = reflect(-v, n);
    // (the sky brighter overhead than ShadeSH9's blur has it, the walls round the horizon dark: a mirror needs contrast)
    o += BloodSky(r) * float3(1, .66, .60) * f * gloss * mirror * lerp(.18, .95, smoothstep(.15, .95, r.y));
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h));
    o += sun * (pow(nh, 420) * 5. + pow(nh, 60) * .22) * gloss * gloss * step(0, dot(n, l));
    return o;
}
#endif
