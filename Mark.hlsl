#define tex2D(t,u) t.Sample(SS,u)
#define tex2Dlod(t,u) t.SampleLevel(SS,(u).xy,(u).w)




            // Blood, lit: what every blood shader here shares. A liquid that swallows light as it gets thicker (a thin film
// bright red, a deep drop nearly black), wet on top: the sky mirrored more at a glance, a hard glint of the sun. As it
// dries it loses the shine and goes brown.
#ifndef DELIRIUM_BLOOD
#define DELIRIUM_BLOOD

float4x4 unity_MatrixVP_; float4x4 unity_ObjectToWorld; float4x4 unity_MatrixV_; float3 _WorldSpaceCameraPos; float4 _WorldSpaceLightPos0; float4 _LightColor0;
#define UNITY_FOG_COORDS(n)
#define UNITY_TRANSFER_FOG(o,p)
#define UNITY_APPLY_FOG(a,b)
#define UNITY_INITIALIZE_OUTPUT(t,n) n = (t)0
float4 UnityWorldToClipPos(float3 p) { return mul(unity_MatrixVP_, float4(p,1.)); }
float3 UnityObjectToWorldNormal(float3 n) { return normalize(mul((float3x3)unity_ObjectToWorld, n)); }
float3 ShadeSH9(float4 n) { float3 s=float3(.571,.674,.888), e=float3(.393,.42,.393), g=float3(.147,.133,.107); float y=n.y; return y>0? lerp(e,s,y*(.55+.45*y)) : lerp(e,g,-y*(.55-.45*y)); }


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

            Texture2D _MainTex, _Noise; SamplerState SS;
            float _Kind, _Cell, _Radius, _Len, _Age0, _Dry, _Seed;
            float4 _Quad;  // the quad's size, m
            float4 _Ring;  // x, y (m, from its middle), when, how hard
            struct appdata { float4 v : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD1; float3 T : TEXCOORD2; float3 B : TEXCOORD3; float3 N : TEXCOORD4; UNITY_FOG_COORDS(5) };
            v2f vert(appdata i)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, i.v).xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.uv = i.uv;
                o.T = normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
                o.B = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                o.N = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 0, 1)));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float2 Seed2() { return frac(_Seed * float2(1.37, 2.91)); }

            // how far inside a pool's edge (m)
            float Pool(float2 p)
            {
                float r = length(p);
                float a = tex2Dlod(_Noise, float4(p * .5 + Seed2(), 0, 0)).r, b = tex2Dlod(_Noise, float4(p * 1.5 + Seed2().yx, 0, 0)).r;
                float2 way = p / max(r, 1e-4) * .11;            // (a small one isn't round either)
                float c = tex2Dlod(_Noise, float4(way + Seed2().yx * 1.7, 0, 0)).r;
                float e = _Radius * (1 + (a - .5) * .8 + (c - .5) * .55) + (b - .5) * min(.075, _Radius * .4);
                return e - r;
            }

            float4 frag(v2f i) : SV_Target
            {
                float age = max(0, _BloodNow - _Age0);
                float2 slope = 0;            // its surface's tilt, along T and B
                float h, d, w;               // thickness; inside its edge (m); a pixel, m
                float2 p = (i.uv - .5) * _Quad.xy;
                w = max(fwidth(p.x), fwidth(p.y)) + 1e-6;
                if (_Kind < .5)
                {
                    float2 cell = float2(fmod(_Cell, 4), 3 - floor(_Cell / 4 + .01));
                    float2 g = 1. / 1024, uv = clamp(i.uv, g, 1 - g);
                    float4 t = tex2D(_MainTex, (cell + uv) * .25);
                    // it spreads as it hits
                    h = sqrt(t.b);
                    d = (t.a - .5) * .08 * _Quad.x;
                    slope = -(t.rg * 2 - 1) * .9;
                    slope.y *= _Quad.x / max(_Quad.y, 1e-4);
                }
                else if (_Kind < 1.5)
                {
                    d = Pool(p);
                    clip(d + w);
                    const float e = .004;
                    float2 gr = float2(Pool(p + float2(e, 0)) - Pool(p - float2(e, 0)), Pool(p + float2(0, e)) - Pool(p - float2(0, e))) / (2 * e);
                    float rim = min(.011, _Radius * .5), k = saturate(1 - d / rim);
                    slope = -gr * k * k * 1.1;
                    h = sqrt(saturate(1 - k * k)) * saturate(.6 + _Radius * 5);
                    // a drop in it: rings
                    float2 q = p - _Ring.xy;
                    float ql = length(q) + 1e-5, ta = _BloodNow - _Ring.z, front = ta * .42;
                    float ring = _Ring.w * exp(-ta * 3.2) * exp(-abs(ql - front) * 48) * step(0, ta);
                    slope += q / ql * sin((ql - front) * 130) * ring * .4 * saturate(d / .01);
                }
                else
                {
                    // down from the quad's top
                    float y = (1 - i.uv.y) * _Quad.y, x = p.x;
                    float on = tex2Dlod(_Noise, float4(Seed2() + float2(y * .32, 0), 0, 0)).r - .5, fine = tex2Dlod(_Noise, float4(Seed2().yx + float2(y * 1.3, .5), 0, 0)).r - .5;
                    float mid = (on * 5. + fine * .9) * _Radius * saturate(y / (_Radius * 5));
                    float back = _Len - y;                          // how far behind its head
                    float drained = saturate(back / .25) * saturate(age / 14);
                    float hw = _Radius * .5 * (.62 + fine * .5 + .75 * exp(-pow(back / (_Radius * 1.5), 2)) + .5 * exp(-y / (_Radius * 1.6))) * (1 - .25 * drained);
                    float R = _Radius * .72;                        // (its head round)
                    float hx = x - mid;
                    d = hw - abs(hx);
                    if (back < R) d = min(d, R - length(float2(hx, max(0, R - back) * 1.0)));
                    float R0 = _Radius * .5;                        // (its top too)
                    if (y < R0) d = min(d, R0 - length(float2(hx, R0 - y)));
                    float s = clamp(hx / max(hw, 1e-4), -1, 1);
                    slope = float2(s * .95 * (1 - .5 * drained), -saturate(1 - back / R) * .9);
                    h = sqrt(saturate(1 - s * s)) * lerp(.9, .3, drained);
                }
                float cover = saturate(d / w + .5);
                clip(cover - .004);
                // dry: the thin parts first, a darker line left at the edge
                float dry = _Dry > 0 ? smoothstep(.35, 1, age / _Dry * (1.5 - .8 * h)) : 0;
                float3 v = normalize(_WorldSpaceCameraPos - i.w);
                float3 N = dot(i.N, v) < 0 ? -i.N : i.N;
                // (the floor's own grain shows once it's dry)
                float grain = tex2D(_Noise, p * 9 + Seed2()).g - .5;
                float3 n = normalize(N + i.T * slope.x * (1 - .7 * dry) + i.B * slope.y * (1 - .7 * dry) + (i.T + i.B) * grain * .25 * dry);
                float edge = exp(-max(d, 0) / .0022);
                float thick = saturate(h * .95 + dry * edge * .5 + .05);
                // something to mirror: clouds and dark between, sliding over it as you move
                float3 r = reflect(-v, n);
                float sky = tex2D(_Noise, r.xz / (max(r.y, 0) + .35) * .22 + .3).r;
                float mirror = lerp(.3, 2.3, smoothstep(.38, .68, sky));
                float4 c = float4(BloodLit(n, v, thick, dry, 0, mirror), cover * saturate(.80 + thick * .6 - dry * .1 * (1 - thick)));
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            