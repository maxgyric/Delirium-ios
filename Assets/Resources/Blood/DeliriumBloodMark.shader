// Blood that lies (Fx.cs, FxPools.cs): on a quad on a wall or a floor. _Kind:
//   0 a mark of the atlas (BloodMarks.png, cell _Cell): a drop, a slanted one, a spatter, a splat...
//   1 a pool, _Radius m: its edge creeps out over the floor unevenly (held here, let go there), rounded up at the rim,
//     flat and mirroring inside; a drop falling in rings it (_Ring: where, m; when)
//   2 a run down a wall, _Radius its width, _Len how far it's come (m): it wanders, a fat drop at its head, thin
//     behind it where it's drained
// _Age0: when it was made (_BloodNow's time), _Dry: seconds till it's dry. It dries from its thin edges in.
Shader "Hidden/Delirium/BloodMark"
{
    Properties
    {
        _MainTex ("Marks", 2D) = "black" {}
        _Noise ("Noise", 2D) = "grey" {}
        _Kind ("Kind", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            Offset -2, -2
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "DeliriumBlood.cginc"
            sampler2D _MainTex, _Noise;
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
            ENDCG
        }
    }
}
