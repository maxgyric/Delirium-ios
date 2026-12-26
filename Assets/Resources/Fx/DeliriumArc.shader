// The way a grenade will fly (Grenade.cs): a ribbon of soft dashes running along it, and the ring where it comes down.
// uv.x across (-1..1), uv.y metres along; colour alpha how much; its red 1 for the ring (no dashes).
Shader "Hidden/Delirium/Arc"
{
    SubShader
    {
        Tags { "Queue"="Transparent+30" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -2, -2
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Run;
            struct appdata { float4 vertex : POSITION; float4 c : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 c : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.c = v.c; o.uv = v.uv; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float side = 1 - abs(i.uv.x);
                float line_ = smoothstep(0, .45, side);
                float w = abs(frac(i.uv.y * 2.6 - _Run) * 2 - 1);
                float dash = lerp(.12, 1, smoothstep(.38, .62, w));
                float3 col = lerp(float3(1, .97, .90), float3(1, .36, .10), i.c.g);
                return float4(col, i.c.a * line_ * lerp(dash, 1, i.c.r));
            }
            ENDCG
        }
    }
}
