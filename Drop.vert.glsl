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
    float _Mode;
} _31;

layout(location = 0) in vec4 i_v;
layout(location = 1) in vec2 i_uv;
layout(location = 2) in vec4 i_c;
out vec2 _entryPointOutput_uv;
out vec4 _entryPointOutput_col;
out vec3 _entryPointOutput_w;

highp mat4 spvWorkaroundRowMajor(highp mat4 wrap) { return wrap; }
mediump mat4 spvWorkaroundRowMajorMP(mediump mat4 wrap) { return wrap; }

void main()
{
    vec4 _117 = i_v * spvWorkaroundRowMajor(_31.unity_ObjectToWorld);
    gl_Position = vec4(_117.xyz, 1.0) * spvWorkaroundRowMajor(_31.unity_MatrixVP_);
    _entryPointOutput_uv = (i_uv * 2.0) - vec2(1.0);
    _entryPointOutput_col = i_c;
    _entryPointOutput_w = _117.xyz;
}

