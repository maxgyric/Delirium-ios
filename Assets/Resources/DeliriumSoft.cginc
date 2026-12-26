// The soft look's light, for everything solid (Delirium/Soft, Delirium/Lit, Delirium/Gore): the sun comes round a form
// further than Lambert's and falls off smoothly, warm where it turns into shade; a thin light along the edges, the
// sky's colour, brings a form off what's behind it. _SoftLook (Look.cs) 0: plain Lambert, as it was.
#ifndef DELIRIUM_SOFT
#define DELIRIUM_SOFT
half _SoftLook;

half3 SoftSun(half ndl, half atten, half3 light)
{
    half w = saturate((ndl + 0.12) / 1.12);
    w = lerp(w, w * w * (3 - 2 * w), 0.45);
    half lit = w * atten;
    half3 turn = lerp(half3(1.0, 0.74, 0.64), half3(1, 1, 1), smoothstep(0.0, 0.5, lit));
    return light * lerp(max(0, ndl) * atten, lit * turn, _SoftLook);
}

// a broad soft shine (painted wood, plastic)
half SoftShine(half3 n, half3 l, half3 v, half atten, half much)
{
    half nh = max(0, dot(n, normalize(l + v)));
    return (pow(nh, 28.0) * 0.32 + pow(nh, 140.0) * 0.35) * much * atten * step(0, dot(n, l));
}

half3 SoftRim(half3 n, half3 v, half3 albedo)
{
    half f = pow(1 - saturate(dot(n, v)), 3.0) * (0.3 + 0.7 * saturate(n.y * 0.5 + 0.5));
    return max(0, ShadeSH9(half4(n, 1))) * lerp(albedo, half3(1, 1, 1), 0.3) * f * 0.6 * _SoftLook;
}
#endif
