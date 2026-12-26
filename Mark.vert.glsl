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
    float _Kind;
    float _Cell;
    float _Radius;
    float _Len;
    float _Age0;
    float _Dry;
    float _Seed;
    vec4 _Quad;
    vec4 _Ring;
} _31;

layout(location = 0) in vec4 i_v;
layout(location = 1) in vec2 i_uv;
out vec2 _entryPointOutput_uv;
out vec3 _entryPointOutput_w;
out vec3 _entryPointOutput_T;
out vec3 _entryPointOutput_B;
out vec3 _entryPointOutput_N;

highp mat4 spvWorkaroundRowMajor(highp mat4 wrap) { return wrap; }
mediump mat4 spvWorkaroundRowMajorMP(mediump mat4 wrap) { return wrap; }

void main()
{
    vec4 _157 = i_v * spvWorkaroundRowMajor(_31.unity_ObjectToWorld);
    gl_Position = vec4(_157.xyz, 1.0) * spvWorkaroundRowMajor(_31.unity_MatrixVP_);
    _entryPointOutput_uv = i_uv;
    _entryPointOutput_w = _157.xyz;
    _entryPointOutput_T = normalize(vec3(1.0, 0.0, 0.0) * mat3(spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[0].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[1].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[2].xyz));
    _entryPointOutput_B = normalize(vec3(0.0, 1.0, 0.0) * mat3(spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[0].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[1].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[2].xyz));
    _entryPointOutput_N = normalize(vec3(0.0, 0.0, 1.0) * mat3(spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[0].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[1].xyz, spvWorkaroundRowMajor(_31.unity_ObjectToWorld)[2].xyz));
}

