// Blood in the air as a solid liquid: the bursts sculpted in Blender (Tools/blender/blood_bursts.py), a mesh a
// frame, each vertex carried on by its own speed between frames (_Dt seconds past the frame: smooth in slow motion
// too), and an artery's stream (FxBlood.cs builds its tube). Vertex colour: its thickness.
Shader "Hidden/Delirium/BloodMesh"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="Opaque" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "DeliriumBlood.cginc"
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
            ENDCG
        }
    }
}
