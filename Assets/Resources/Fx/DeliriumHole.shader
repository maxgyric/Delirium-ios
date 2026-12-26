// A bullet's mark (FxHits.cs) with its depth: Fx/Marks.png holds its slopes, how light it is (the hole dark, what's
// freshly broken pale) and its shape; lit by the sun and sky, so a crater's rim catches the light from any side.
Shader "Hidden/Delirium/Hole"
{
    Properties { _MainTex ("Marks", 2D) = "black" {} _Color ("The wall's own", Color) = (.6,.57,.52,1) _Fresh ("Broken", Color) = (.8,.77,.72,1) _Cell ("Cell", Vector) = (0,0,.25,.25) _Metal ("Metal", Float) = 0 _Ember ("Embers", Color) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="AlphaTest+40" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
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
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex;
            float4 _Color, _Fresh, _Cell, _Ember; // (_Ember: what glows where the mark is lightest, a blast's cracks: FxBlast.cs)
            float _Metal;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD1; float3 x : TEXCOORD2; float3 y : TEXCOORD3; UNITY_FOG_COORDS(4) SHADOW_COORDS(5) };
            v2f vert(appdata v)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityWorldToClipPos(o.w);
                o.uv = _Cell.xy + v.uv * _Cell.zw;
                o.x = normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
                o.y = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 t = tex2D(_MainTex, i.uv);
                clip(t.a - .01);
                float3 x = normalize(i.x), y = normalize(i.y), z = cross(x, y);
                float2 s = (t.rg - .502) * 2;
                float3 n = normalize(z + x * s.x + y * s.y), v = normalize(_WorldSpaceCameraPos - i.w), l = _WorldSpaceLightPos0.xyz;
                UNITY_LIGHT_ATTENUATION(atten, i, i.w);
                float3 c = t.b < .5 ? _Color.rgb * t.b * 2 : lerp(_Color.rgb, _Fresh.rgb, saturate((t.b - .5) * 2.6));
                float3 sky = max(0, ShadeSH9(float4(n, 1)));
                float open = saturate(t.b * 2.4);
                float3 o = c * (_LightColor0.rgb * saturate(dot(n, l)) * atten + sky);
                // bare metal: the sky and the sun in it
                float3 r = reflect(-v, n);
                o = lerp(o, c * (max(0, ShadeSH9(float4(r, 1))) * lerp(.5, 1.7, smoothstep(-.2, .9, r.y)) + _LightColor0.rgb * pow(saturate(dot(r, l)), 24) * 1.6 * atten + sky * .25), _Metal * open * saturate((t.b - .45) * 4));
                o += _Ember.rgb * pow(saturate((t.b - .52) * 2.2), 1.6);
                float4 q = float4(o, t.a);
                UNITY_APPLY_FOG(i.fogCoord, q);
                return q;
            }
            ENDCG
        }
    }
}
