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

            Texture2D _MainTex; SamplerState SS;
            float _Mode;
            struct appdata { float4 v : POSITION; float2 uv : TEXCOORD0; float4 c : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float3 w : TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert(appdata i)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, i.v).xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.uv = i.uv * 2 - 1;
                o.col = i.c;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv), r = sqrt(r2);
                float3 v = normalize(_WorldSpaceCameraPos - i.w);
                float4 c;
                // the billboard's axes in the world
                float3 px = ddx(i.w), py = ddy(i.w);
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float det = ux.x * uy.y - ux.y * uy.x;
                det = abs(det) < 1e-9 ? 1e-9 : det;
                float3 T = normalize((px * uy.y - py * ux.y) / det + 1e-9), B = normalize((py * ux.x - px * uy.x) / det + 1e-9);
                if (_Mode < .5)
                {
                    float z = sqrt(saturate(1 - r2));
                    float3 n = normalize(T * i.uv.x + B * i.uv.y + v * (z + .05));
                    float e = max(fwidth(r), 1e-4);
                    c = float4(BloodLit(n, v, .12 + .5 * z, 0, 1, 1), i.col.a * saturate((1 - r) / e));
                }
                else
                {
                    // (the particle's colour: r and g where in the noise it is, a how much is left)
                    float2 q = i.uv * .17 + i.col.rg;
                    float n = tex2D(_MainTex, q).g * .6 + tex2D(_MainTex, q * 2.6 + .37).g * .4;
                    float body = saturate(1 - r) * saturate((n - .3) * 3.2);
                    float cut = (1 - i.col.a) * .6;
                    float a = smoothstep(cut, cut + .55, body);
                    float3 nn = normalize(T * i.uv.x + B * i.uv.y + v * .8);
                    float3 lit = BloodSky(nn) + _LightColor0.rgb * (.35 + .65 * saturate(dot(nn, _WorldSpaceLightPos0.xyz)));
                    c = float4(float3(.17, .006, .005) * lit, a * .75);
                }
                clip(c.a - .004);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            