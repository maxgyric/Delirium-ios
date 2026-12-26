#version 300 es

layout(std140) uniform _Global
{
    layout(row_major) mat4 unity_MatrixVP_;
    layout(row_major) mat4 unity_ObjectToWorld;
    layout(row_major) mat4 unity_MatrixV_;
    vec3 _WorldSpaceCameraPos;
    vec4 _WorldSpaceLightPos0;
    vec4 _LightColor0;
    float _BloodNow;
    float _Dt;
} _34;

layout(location = 0) in vec4 i_v;
layout(location = 1) in vec3 i_n;
layout(location = 2) in vec4 i_c;
layout(location = 3) in vec3 i_vel;
out vec3 _entryPointOutput_w;
out vec3 _entryPointOutput_n;
out float _entryPointOutput_thick;

highp mat4 spvWorkaroundRowMajor(highp mat4 wrap) { return wrap; }
mediump mat4 spvWorkaroundRowMajorMP(mediump mat4 wrap) { return wrap; }

void main()
{
    vec4 _160 = vec4(i_v.xyz + (i_vel * _34._Dt), 1.0) * spvWorkaroundRowMajor(_34.unity_ObjectToWorld);
    gl_Position = vec4(_160.xyz, 1.0) * spvWorkaroundRowMajor(_34.unity_MatrixVP_);
    _entryPointOutput_w = _160.xyz;
    _entryPointOutput_n = normalize(i_n * mat3(spvWorkaroundRowMajor(_34.unity_ObjectToWorld)[0].xyz, spvWorkaroundRowMajor(_34.unity_ObjectToWorld)[1].xyz, spvWorkaroundRowMajor(_34.unity_ObjectToWorld)[2].xyz));
    _entryPointOutput_thick = i_c.x;
}

