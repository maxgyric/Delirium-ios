// The wind (FxAir.cs sets it): what the grass and the trees move by, one wind for all of it.
#ifndef DELIRIUM_AIR
#define DELIRIUM_AIR
float4 _AirWind;     // its way (x, z), how strong now, -
float4 _AirBlast;    // where one last went off, how long ago (s)
float4 _AirFeet[4];  // those walking by: where, how wide

// what the wind does at `p` to something a metre tall that gives easily (m)
float3 AirSway(float3 p)
{
    float2 d = _AirWind.xy;
    float along = dot(p.xz, d), t = _Time.y;
    // gusts go over the land in waves; under them a quick small shiver
    float gust = sin(along * .22 - t * 1.7 + sin(p.x * .09 + p.z * .13) * 1.7) * .5 + .5;
    float shake = sin(t * 5.3 + p.x * 2.1 + p.z * 1.3) * .5 + sin(t * 7.9 + p.z * 3.7 - p.x * 1.9) * .3;
    float much = _AirWind.z * (.10 + .34 * gust * gust);
    float2 o = d * much + float2(-d.y, d.x) * shake * _AirWind.z * .05 + d * shake * .035 * _AirWind.z;
    // a blast's wave runs out through it
    float2 b = p.xz - _AirBlast.xz;
    float r = length(b) + 1e-3, a = _AirBlast.w;
    float wave = exp(-pow((r - 2 - a * 26) / 4, 2)) * exp(-a * 1.1) * 1.3 - exp(-pow((r - a * 26 + 6) / 5, 2)) * exp(-a * 1.3) * .5;
    o += b / r * wave * step(a, 5) * saturate(24 / r);
    return float3(o.x, -dot(o, o) * .45, o.y);
}

// pushed aside by whoever walks through it
float3 AirFeet(float3 p)
{
    float3 o = 0;
    for (int i = 0; i < 4; i++)
    {
        float3 d = p - _AirFeet[i].xyz;
        float r = length(d.xz) + 1e-3, k = saturate(1 - r / max(_AirFeet[i].w, 1e-3)) * step(abs(d.y), 1.1);
        o.xz += d.xz / r * k * .5;
        o.y -= k * .3;
    }
    return o;
}
#endif
