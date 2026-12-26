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

            float _Dt;
            struct appdata { float4 v : POSITION; float3 n : NORMAL; float4 c : COLOR; float3 vel : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float thick : TEXCOORD2; UNITY_FOG_COORDS(3) };
            v2f vert(appdata i)
            {
                v2f o;
                float4 w = mul(unity_ObjectToWorld, float4(i.v.xyz + i.vel * _Dt, 1));
                o.w = w.xyz;
                o.n = UnityObjectToWorldNormal(i.n);
                o.thick = i.c.r;
                o.pos = UnityWorldToClipPos(o.w);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 v = normalize(_WorldSpaceCameraPos - i.w), n = normalize(i.n);
                // through its middle it's deeper than at its edges
                float t = i.thick * (.25 + .95 * saturate(dot(n, v)));
                float4 c = float4(BloodLit(n, v, t, 0, 1, 1), 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            