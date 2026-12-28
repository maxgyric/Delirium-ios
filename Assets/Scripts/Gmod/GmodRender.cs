// Garry's Mod's render library for the addons' Lua (Resources/Gmod/gmod_draw.lua.txt): beams, sprites, meshes, quads,
// spheres, the 2D surface and its text, models, the stencil, blending and depth overrides, model matrices, 2D in 3D,
// cameras of its own, render targets, the screen's own picture and the effects done to it. What the Lua draws in a
// hook is kept in order and put into a command buffer the camera runs at the moment Source runs that hook: the sky,
// the solid world, the see-through one, the view model, the screen's effects, the HUD.
//
// Shaders: Resources/DeliriumGmod.shader and DeliriumGmodModel.shader (every state a property, their own view and
// projection). In VR (two eyes) only the world's part is drawn, as plain meshes.
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Rendering;

public partial class Game
{
    enum GwLens : byte { World, Gun, Flat, Sky, Own }
    enum GwDo : byte { Shape, Text, Model, Target, Clear, Copy, Screen }

    // everything a draw depends on: two in a row with the same are drawn as one
    struct GwState : IEquatable<GwState>
    {
        public GwTexture Tex, Bump;
        public int Frame;
        public Font Font;
        public byte Src, Dst, SrcA, DstA, ZTest, Cull, Mask, Pass;
        public bool ZWrite, TexAlpha;
        public byte StRef, StRead, StWrite, StComp, StPass, StFail, StZFail;
        public GwLens Lens;
        public int Own;                  // (an addon's own camera)
        public float Cut;
        public Color Tint;
        public Vector4 UvX, UvY, Fx0, Fx1, Fx2;
        public bool Equals(GwState o) => Tex == o.Tex && Bump == o.Bump && Frame == o.Frame && Font == o.Font && Src == o.Src && Dst == o.Dst && SrcA == o.SrcA && DstA == o.DstA && ZTest == o.ZTest && Cull == o.Cull
            && Mask == o.Mask && Pass == o.Pass && ZWrite == o.ZWrite && TexAlpha == o.TexAlpha && StRef == o.StRef && StRead == o.StRead && StWrite == o.StWrite && StComp == o.StComp && StPass == o.StPass && StFail == o.StFail
            && StZFail == o.StZFail && Lens == o.Lens && Own == o.Own && Cut == o.Cut && Tint == o.Tint && UvX == o.UvX && UvY == o.UvY && Fx0 == o.Fx0 && Fx1 == o.Fx1 && Fx2 == o.Fx2;
        public override bool Equals(object o) => o is GwState s && Equals(s);
        public override int GetHashCode() => Src * 31 + Dst;
    }
    sealed class GwOp
    {
        public GwDo Do;
        public GwState S;
        public int At, Count;            // (its triangles' indices)
        public string Text; public int TextSize; public FontStyle TextStyle; public int TextV; // (a text: its letters' vertices)
        public GwDrawn Model;
        public GwTexture Target;         // (null: the camera's)
        public Rect View;
        public Color Clear; public bool ClearColor, ClearDepth;
        public GwTexture From;
    }
    // one hook's drawing, kept till its next one
    sealed class GwPhase
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector2> U = new List<Vector2>();
        public readonly List<Color32> C = new List<Color32>();
        public readonly List<int> T = new List<int>();
        public readonly List<GwOp> Ops = new List<GwOp>();
        public readonly List<Matrix4x4> Own = new List<Matrix4x4>();
        public Mesh Mesh;
        public CommandBuffer Cb;
        public string Name;
        public void Clear() { V.Clear(); U.Clear(); C.Clear(); T.Clear(); Ops.Clear(); Own.Clear(); }
    }
    readonly GwPhase gwpSky = new GwPhase { Name = "GMod sky" }, gwpSolid = new GwPhase { Name = "GMod solid" }, gwpWorld = new GwPhase { Name = "GMod world" },
        gwpGun = new GwPhase { Name = "GMod view model" }, gwpDepth = new GwPhase { Name = "GMod view model depth" }, gwpScreen = new GwPhase { Name = "GMod screen" }, gwpHud = new GwPhase { Name = "GMod HUD" };
    GwPhase gwp;                         // where what's drawn now goes (null: nowhere)

    // the state the Lua has set
    GwMat gwrMat, gwsMat;                // render.SetMaterial's, surface.SetMaterial's
    GwMat gwrPlain;
    GwLens gwrLens;
    int gwrOwn;
    bool gwrIgnoreZ, gwrDepthOver, gwrDepthWrite, gwrBlendOver, gwrStencil;
    byte gwrOvSrc = 5, gwrOvDst = 10, gwrOvSrcA = 1, gwrOvDstA = 10;
    bool gwrMaskOver, gwrMaskColor = true, gwrMaskAlphaOver, gwrMaskAlpha = true;
    byte gwstRef, gwstRead = 255, gwstWrite = 255, gwstComp = 8, gwstPass, gwstFail, gwstZFail;
    readonly List<double[]> gwrMats = new List<double[]>();
    double[] gwrM;                       // the model matrix (Source's space, rows), or null
    struct GwCam { public GwLens Lens; public int Own; public double[] M; public int Kept; public Vector3 Eye, R, U; }
    readonly List<GwCam> gwrCams = new List<GwCam>();
    Vector3 gwrEye, gwrRight, gwrUp;     // the camera's, for what faces it
    readonly List<(GwTexture t, Rect r)> gwrTargets = new List<(GwTexture, Rect)>();
    Vector3 gwrModul = Vector3.one; float gwrBlend = 1f;
    GwMat gwrOverride;
    bool gwrDark; Vector3 gwrDarkCol = Vector3.one;

    void GwRenderReset()
    {
        gwrMat = gwsMat = null;
        gwrLens = GwLens.World; gwrOwn = 0;
        gwrIgnoreZ = gwrDepthOver = gwrBlendOver = gwrStencil = gwrMaskOver = gwrMaskAlphaOver = false;
        gwrMaskColor = gwrMaskAlpha = true;
        gwstRef = 0; gwstRead = gwstWrite = 255; gwstComp = 8; gwstPass = gwstFail = gwstZFail = 0;
        gwrMats.Clear(); gwrM = null; gwrCams.Clear(); gwrTargets.Clear();
        gwrModul = Vector3.one; gwrBlend = 1f; gwrOverride = null; gwrDark = false;
        if (cam != null) { gwrEye = cam.transform.position; gwrRight = cam.transform.right; gwrUp = cam.transform.up; }
    }

    GwMat GwPlain()
    {
        if (gwrPlain == null)
        {
            gwrPlain = new GwMat { Id = -1, Name = "white" };
            gwrPlain.Base = GwTexOf("white");
            gwrPlain.VertexColor = gwrPlain.VertexAlpha = gwrPlain.NoCull = true;
        }
        return gwrPlain;
    }

    // Source's blending for a material (SetDefaultBlendingShadowState)
    GwState GwStateOf(GwMat m, bool flat)
    {
        if (m == null) m = GwPlain();
        if (m.Proxies.Count > 0) GwProxies(m, 0);
        var s = new GwState { Tex = m.Base, Frame = m.Frame, SrcA = 1, DstA = 10, Mask = 15, StComp = 8, StRead = 255, StWrite = 255, UvX = m.UvX, UvY = m.UvY, Tint = new Color(m.Tint.x, m.Tint.y, m.Tint.z, m.Alpha) };
        bool see = m.Alpha < 0.999f || m.VertexAlpha || (m.Translucent || m.AlphaTest) && m.Base != null && m.Base.Alpha;
        s.TexAlpha = m.Translucent || m.AlphaTest || m.VertexAlpha || m.Additive;
        if (m.Modulate) { s.Src = 2; s.Dst = (byte)(m.Mod2x ? 3 : 0); } // (a scope's glass: what's behind times its picture)
        else if (m.Additive) { s.Src = (byte)(see ? 5 : 1); s.Dst = 1; }
        else if (see && !(m.AlphaTest && !m.VertexAlpha)) { s.Src = 5; s.Dst = 10; }
        else { s.Src = 1; s.Dst = 0; }
        s.Cut = m.AlphaTest ? m.AlphaRef : -1f;
        s.ZWrite = s.Dst == 0;
        s.ZTest = (byte)(m.IgnoreZ || gwrIgnoreZ || flat ? 8 : 4);
        s.Cull = (byte)(m.NoCull || flat ? 0 : 2);
        if (m.Refract) { s.Pass = 1; s.Bump = GwTexOf(m.Kv.TryGetValue("$normalmap", out string nm) ? nm : m.Kv.TryGetValue("$bumpmap", out nm) ? nm : "", true); s.Fx0 = new Vector4(GwF(m.Kv, "$refractamount", 0.1f), 0f, 0f, 0f); s.Src = 5; s.Dst = 10; s.ZWrite = false; }
        GwOverrides(ref s, flat);
        return s;
    }
    void GwOverrides(ref GwState s, bool flat)
    {
        if (gwrBlendOver) { s.Src = gwrOvSrc; s.Dst = gwrOvDst; s.SrcA = gwrOvSrcA; s.DstA = gwrOvDstA; }
        if (gwrDepthOver) s.ZWrite = gwrDepthWrite;
        if (flat && gwrLens == GwLens.Flat) s.ZWrite = false;
        if (gwrMaskOver && !gwrMaskColor) s.Mask = 0;
        if (gwrMaskAlphaOver) s.Mask = (byte)(s.Mask & 14 | (gwrMaskAlpha ? 1 : 0)); // (Unity's: alpha 1, blue 2, green 4, red 8)
        if (gwrStencil) { s.StRef = gwstRef; s.StRead = gwstRead; s.StWrite = gwstWrite; s.StComp = gwstComp; s.StPass = gwstPass; s.StFail = gwstFail; s.StZFail = gwstZFail; }
        s.Lens = gwrLens; s.Own = gwrLens == GwLens.Own ? gwrOwn : 0;
    }

    GwOp gwrOpen; // (the shape being added to)
    void GwShape(in GwState s)
    {
        var ops = gwp.Ops;
        if (ops.Count > 0 && ops[ops.Count - 1] is GwOp o && o.Do == GwDo.Shape && o.S.Equals(s)) { gwrOpen = o; return; }
        gwrOpen = new GwOp { Do = GwDo.Shape, S = s, At = gwp.T.Count };
        ops.Add(gwrOpen);
    }
    bool GwRoom(int more) => gwp != null && gwp.V.Count + more < 200000;
    void GwPut(Vector3 p, float u, float v, Color32 c) { gwp.V.Add(p); gwp.U.Add(new Vector2(u, v)); gwp.C.Add(c); }
    void GwTriI(int a, int b, int c) { gwp.T.Add(a); gwp.T.Add(b); gwp.T.Add(c); gwrOpen.Count += 3; }
    // a point of the Lua's (Source's space, or pixels) where it's drawn
    Vector3 GwPlace(double x, double y, double z)
    {
        var m = gwrM;
        if (m != null) { double a = m[0] * x + m[1] * y + m[2] * z + m[3], b = m[4] * x + m[5] * y + m[6] * z + m[7], c = m[8] * x + m[9] * y + m[10] * z + m[11]; x = a; y = b; z = c; }
        return gwrLens == GwLens.Flat ? new Vector3((float)x, (float)y, 0f) : FromSrc(x, y, z);
    }
    Vector3 GwPlace(GVec v) => GwPlace(v.X, v.Y, v.Z);
    static byte B8(double d) => d <= 0 ? (byte)0 : d >= 255 ? (byte)255 : (byte)d;
    static Color32 GwCol(CallbackArguments a, int i) => a[i].Type == DataType.Number ? new Color32(B8(a[i].Number), B8(a[i + 1].Type == DataType.Number ? a[i + 1].Number : 255), B8(a[i + 2].Type == DataType.Number ? a[i + 2].Number : 255), B8(a[i + 3].Type == DataType.Number ? a[i + 3].Number : 255)) : new Color32(255, 255, 255, 255);
    // (a material without $vertexcolor doesn't look at the vertices' colour, one without $vertexalpha at their alpha)
    static Color32 GwSeen(GwMat m, Color32 c)
    {
        if (m == null) return c;
        if (!m.VertexColor) { c.r = c.g = c.b = 255; }
        if (!m.VertexAlpha && !(m.VertexColor && (m.Additive || m.Translucent))) c.a = 255;
        return c;
    }

    void GwQuadPut(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float v0, float u1, float v1, Color32 k) // a top left, b top right, c bottom right, d bottom left
    {
        int i = gwp.V.Count;
        GwPut(a, u0, v0, k); GwPut(b, u1, v0, k); GwPut(c, u1, v1, k); GwPut(d, u0, v1, k);
        GwTriI(i, i + 1, i + 2); GwTriI(i, i + 2, i + 3);
    }

    // ------------------------------------------------------------------ shapes
    readonly List<(Vector3 p, float w, float t, Color32 c)> gwrBeam = new List<(Vector3, float, float, Color32)>();
    bool gwrBeaming;
    // a strip through points, facing the eye, its width at each (Source's: the texture across it, its v along)
    void GwBeamPut(GwMat m)
    {
        int n = gwrBeam.Count;
        if (n < 2 || !GwRoom(n * 2)) return;
        GwShape(GwStateOf(m, false));
        int at = gwp.V.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = gwrBeam[i].p, d = (i + 1 < n ? gwrBeam[i + 1].p : p) - (i > 0 ? gwrBeam[i - 1].p : p);
            Vector3 side = Vector3.Cross(d, p - gwrEye);
            float l = side.magnitude;
            side = l > 1e-9f ? side / l * (gwrBeam[i].w * 0.5f) : gwrRight * (gwrBeam[i].w * 0.5f);
            GwPut(p + side, 0f, gwrBeam[i].t, gwrBeam[i].c); GwPut(p - side, 1f, gwrBeam[i].t, gwrBeam[i].c);
            if (i == 0) continue;
            int k = at + i * 2;
            GwTriI(k - 2, k - 1, k); GwTriI(k - 1, k + 1, k);
        }
    }
    float GwWide(double w) => (float)w * (gwrLens == GwLens.Flat ? 1f : kSrc);

    // Source's sphere: `lat` by `lon` pieces, its texture once round
    readonly Dictionary<int, (Vector3[] v, Vector2[] u, int[] t)> gwBalls = new Dictionary<int, (Vector3[], Vector2[], int[])>();
    void GwBall(Vector3 at, float r, int lat, int lon, Color32 c, GwState s)
    {
        lat = Mathf.Clamp(lat, 3, 50); lon = Mathf.Clamp(lon, 3, 50);
        int key = lat * 64 + lon;
        if (!gwBalls.TryGetValue(key, out var b))
        {
            b = (new Vector3[(lat + 1) * (lon + 1)], new Vector2[(lat + 1) * (lon + 1)], new int[lat * lon * 6]);
            int k = 0, t = 0;
            for (int i = 0; i <= lat; i++)
                for (int j = 0; j <= lon; j++)
                {
                    float p = Mathf.PI * i / lat, q = 2f * Mathf.PI * j / lon;
                    b.v[k] = new Vector3(Mathf.Sin(p) * Mathf.Cos(q), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(q));
                    b.u[k++] = new Vector2((float)j / lon, (float)i / lat);
                }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = i * (lon + 1) + j, d = a + lon + 1;
                    b.t[t++] = a; b.t[t++] = a + 1; b.t[t++] = d; b.t[t++] = a + 1; b.t[t++] = d + 1; b.t[t++] = d;
                }
            gwBalls[key] = b;
        }
        if (!GwRoom(b.v.Length)) return;
        GwShape(s);
        int o = gwp.V.Count;
        for (int i = 0; i < b.v.Length; i++) GwPut(at + b.v[i] * r, b.u[i].x, b.u[i].y, c);
        for (int i = 0; i < b.t.Length; i += 3) GwTriI(o + b.t[i], o + b.t[i + 1], o + b.t[i + 2]);
    }

    // mesh.*: vertex by vertex
    int gwmPrim, gwmN;
    bool gwmOn;
    float gwmU, gwmV; Color32 gwmC; double gwmX, gwmY, gwmZ;
    int gwmAt;
    void GwMeshEnd()
    {
        if (!gwmOn) return;
        gwmOn = false;
        int n = gwmN, a = gwmAt;
        switch (gwmPrim)
        {
            case 2: for (int i = 0; i + 2 < n; i += 3) GwTriI(a + i, a + i + 1, a + i + 2); break;
            case 7: for (int i = 0; i + 3 < n; i += 4) { GwTriI(a + i, a + i + 1, a + i + 2); GwTriI(a + i, a + i + 2, a + i + 3); } break;
            case 3: for (int i = 0; i + 2 < n; i++) if ((i & 1) == 0) GwTriI(a + i, a + i + 1, a + i + 2); else GwTriI(a + i + 1, a + i, a + i + 2); break;
            case 6: for (int i = 1; i + 1 < n; i++) GwTriI(a, a + i, a + i + 1); break;
            case 1: for (int i = 0; i + 1 < n; i += 2) GwThin(a + i, a + i + 1); break;
            case 4: case 5: for (int i = 0; i + 1 < n; i++) GwThin(a + i, a + i + 1); if (gwmPrim == 5 && n > 2) GwThin(a + n - 1, a); break;
        }
    }
    // a line between two of the vertices, about a pixel wide
    void GwThin(int i, int j)
    {
        Vector3 p = gwp.V[i], q = gwp.V[j];
        bool flat = gwrLens == GwLens.Flat;
        Vector3 s = flat ? new Vector3(-(q - p).y, (q - p).x, 0f) : Vector3.Cross(q - p, p - gwrEye);
        if (s.sqrMagnitude < 1e-12f) return;
        float w = flat ? 0.75f : 0.0011f;
        s.Normalize();
        float wp = flat ? w : w * Vector3.Distance(p, gwrEye), wq = flat ? w : w * Vector3.Distance(q, gwrEye);
        GwQuadPut(p + s * wp, q + s * wq, q - s * wq, p - s * wp, 0f, 0f, 1f, 1f, gwp.C[i]);
    }

    // ------------------------------------------------------------------ text
    sealed class GwFont { public string Face = "Arial"; public float Size = 16f; public FontStyle Style; public Font F; }
    readonly Dictionary<string, GwFont> gwFonts = new Dictionary<string, GwFont>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Font> gwFaces = new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);
    GwFont GwFontOf(string name)
    {
        if (!gwFonts.TryGetValue(name ?? "", out var f)) gwFonts[name ?? ""] = f = new GwFont { Size = (name ?? "").Contains("Large") ? 32f : (name ?? "").StartsWith("HudNumbers") ? 48f : 16f };
        if (f.F == null)
        {
            if (!gwFaces.TryGetValue(f.Face, out var face) || face == null) gwFaces[f.Face] = face = Font.CreateDynamicFontFromOSFont(new[] { f.Face, "Arial", "Helvetica Neue", "Roboto", "Noto Sans" }, 32);
            f.F = face;
        }
        return f;
    }
    // (a font's size in Garry's Mod is its whole height; the letters' em is less)
    static int GwEm(float tall) => Mathf.Clamp(Mathf.RoundToInt(tall / 1.16f), 6, 110);
    Vector2 GwTextSize(GwFont f, string s)
    {
        int em = GwEm(f.Size);
        float k = f.Size / 1.16f / em, w = 0f, best = 0f;
        int lines = 1;
        f.F.RequestCharactersInTexture(s, em, f.Style);
        foreach (char c in s)
        {
            if (c == '\n') { lines++; best = Mathf.Max(best, w); w = 0f; continue; }
            if (f.F.GetCharacterInfo(c, out var ci, em, f.Style)) w += ci.advance * k;
        }
        return new Vector2(Mathf.Max(best, w), f.Size * lines);
    }
    void GwText(GwFont f, string s, float x, float y, Color32 c)
    {
        if (gwp == null || string.IsNullOrEmpty(s) || !GwRoom(s.Length * 4)) return;
        int em = GwEm(f.Size);
        float k = f.Size / 1.16f / em, x0 = x;
        f.F.RequestCharactersInTexture(s, em, f.Style);
        var st = new GwState { Font = f.F, Src = 5, Dst = 10, SrcA = 1, DstA = 10, Mask = 15, StComp = 8, StRead = 255, StWrite = 255, Cut = -1f, ZTest = (byte)(gwrLens == GwLens.Flat || gwrIgnoreZ ? 8 : 4), TexAlpha = true, Tint = Color.white, UvX = new Vector4(1f, 0f, 0f, 0f), UvY = new Vector4(0f, 1f, 0f, 0f) };
        GwOverrides(ref st, true);
        gwrOpen = new GwOp { Do = GwDo.Text, S = st, At = gwp.T.Count, Text = s, TextSize = em, TextStyle = f.Style, TextV = gwp.V.Count };
        gwp.Ops.Add(gwrOpen);
        float baseY = y + f.Size * 0.79f;
        foreach (char ch in s)
        {
            if (ch == '\n') { x = x0; baseY += f.Size; continue; }
            if (!f.F.GetCharacterInfo(ch, out var ci, em, f.Style)) continue;
            float l = x + ci.minX * k, r = x + ci.maxX * k, t = baseY - ci.maxY * k, b = baseY - ci.minY * k;
            int i = gwp.V.Count;
            GwPut(GwPlace(l, t, 0), ci.uvTopLeft.x, 1f - ci.uvTopLeft.y, c); GwPut(GwPlace(r, t, 0), ci.uvTopRight.x, 1f - ci.uvTopRight.y, c);
            GwPut(GwPlace(r, b, 0), ci.uvBottomRight.x, 1f - ci.uvBottomRight.y, c); GwPut(GwPlace(l, b, 0), ci.uvBottomLeft.x, 1f - ci.uvBottomLeft.y, c);
            GwTriI(i, i + 1, i + 2); GwTriI(i, i + 2, i + 3);
            x += ci.advance * k;
        }
    }
    // the letters' places in the font's picture as they are when it's drawn (it's made again when it runs out of room)
    void GwTextsRead(GwPhase p)
    {
        for (int turn = 0; turn < 2; turn++)
            foreach (var o in p.Ops)
            {
                if (o.Do != GwDo.Text) continue;
                o.S.Font.RequestCharactersInTexture(o.Text, o.TextSize, o.TextStyle);
                if (turn == 0) continue;
                int v = o.TextV;
                foreach (char ch in o.Text)
                {
                    if (ch == '\n' || !o.S.Font.GetCharacterInfo(ch, out var ci, o.TextSize, o.TextStyle)) continue;
                    if (v + 3 >= p.U.Count) break;
                    p.U[v++] = new Vector2(ci.uvTopLeft.x, 1f - ci.uvTopLeft.y); p.U[v++] = new Vector2(ci.uvTopRight.x, 1f - ci.uvTopRight.y);
                    p.U[v++] = new Vector2(ci.uvBottomRight.x, 1f - ci.uvBottomRight.y); p.U[v++] = new Vector2(ci.uvBottomLeft.x, 1f - ci.uvBottomLeft.y);
                }
            }
    }

    // ------------------------------------------------------------------ into a command buffer
    Shader gwShape, gwModelSh;
    readonly Dictionary<(ulong, ulong), Material> gwStates = new Dictionary<(ulong, ulong), Material>();
    MaterialPropertyBlock gwBlock;
    static readonly int kGwVP = Shader.PropertyToID("_GwVP"), kGwPx = Shader.PropertyToID("_GwPx"), kGwTint = Shader.PropertyToID("_GwTint"), kGwUse = Shader.PropertyToID("_GwUse"), kGwUvX = Shader.PropertyToID("_GwUvX"),
        kGwUvY = Shader.PropertyToID("_GwUvY"), kGwBumpId = Shader.PropertyToID("_GwBump"), kGwScreenId = Shader.PropertyToID("_GwScreenTex"), kGwFx0 = Shader.PropertyToID("_GwFx0"), kGwFx1 = Shader.PropertyToID("_GwFx1"), kGwFx2 = Shader.PropertyToID("_GwFx2");

    Material GwStateMat(in GwState s, bool model)
    {
        ulong a = s.Src | (ulong)s.Dst << 8 | (ulong)s.SrcA << 16 | (ulong)s.DstA << 24 | (ulong)s.ZTest << 32 | (ulong)s.Cull << 40 | (ulong)s.Mask << 48 | (s.ZWrite ? 1UL << 56 : 0) | (model ? 1UL << 57 : 0);
        ulong b = s.StRef | (ulong)s.StRead << 8 | (ulong)s.StWrite << 16 | (ulong)s.StComp << 24 | (ulong)s.StPass << 32 | (ulong)s.StFail << 40 | (ulong)s.StZFail << 48;
        if (gwStates.TryGetValue((a, b), out var m) && m != null) return m;
        if (gwShape == null) gwShape = Shader.Find("Hidden/Delirium/Gmod");
        if (gwModelSh == null) gwModelSh = Shader.Find("Hidden/Delirium/GmodModel");
        var sh = model ? gwModelSh : gwShape;
        if (sh == null) return null;
        m = new Material(sh) { hideFlags = HideFlags.DontSave, renderQueue = 3010 };
        m.SetFloat("_Src", s.Src); m.SetFloat("_Dst", s.Dst); m.SetFloat("_SrcA", s.SrcA); m.SetFloat("_DstA", s.DstA);
        m.SetFloat("_ZWrite", s.ZWrite ? 1f : 0f); m.SetFloat("_ZTest", s.ZTest); m.SetFloat("_Cull", s.Cull); m.SetFloat("_Mask", s.Mask);
        m.SetFloat("_StRef", s.StRef); m.SetFloat("_StRead", s.StRead); m.SetFloat("_StWrite", s.StWrite); m.SetFloat("_StComp", s.StComp);
        m.SetFloat("_StPass", s.StPass); m.SetFloat("_StFail", s.StFail); m.SetFloat("_StZFail", s.StZFail);
        gwStates[(a, b)] = m;
        return m;
    }

    // a lens as a view and projection for the graphics card, into a picture (every target here is one)
    float gwGunFov = 54f; // (up and down, degrees: the view model's)
    Matrix4x4 GwVP(GwLens l, GwPhase p, int own)
    {
        if (l == GwLens.Own && own < p.Own.Count) return p.Own[own];
        var proj = cam.projectionMatrix;
        if (l == GwLens.Gun) proj = Matrix4x4.Perspective(gwGunFov, cam.aspect, 0.01f, 60f);
        var g = GL.GetGPUProjectionMatrix(proj, true);
        if (l == GwLens.Gun)
        {
            // its depth in the first tenth, as Source draws it: in front of every wall
            Vector4 z = g.GetRow(2), w = g.GetRow(3);
            g.SetRow(2, SystemInfo.usesReversedZBuffer ? z * 0.1f + w * 0.9f : z * 0.1f - w * 0.9f);
        }
        else if (l == GwLens.Sky) g.SetRow(2, SystemInfo.usesReversedZBuffer ? Vector4.zero : g.GetRow(3)); // (behind everything)
        return g * cam.worldToCameraMatrix;
    }

    void GwRecord(GwPhase p, RenderTargetIdentifier home, Vector2 size, bool depthOnly = false)
    {
        if (p.Cb == null) p.Cb = new CommandBuffer { name = p.Name };
        var cb = p.Cb;
        cb.Clear();
        if (p.Ops.Count == 0) return;
        if (gwBlock == null) gwBlock = new MaterialPropertyBlock();
        GwTextsRead(p);
        if (p.V.Count > 0)
        {
            if (p.Mesh == null) { p.Mesh = new Mesh { name = p.Name, indexFormat = IndexFormat.UInt32 }; p.Mesh.MarkDynamic(); }
            var mesh = p.Mesh;
            mesh.Clear();
            mesh.SetVertices(p.V);
            mesh.SetUVs(0, p.U);
            mesh.SetColors(p.C);
            int n = 0;
            foreach (var o in p.Ops) if (o.Count > 0) n++;
            mesh.subMeshCount = Mathf.Max(1, n);
            n = 0;
            foreach (var o in p.Ops) if (o.Count > 0) mesh.SetTriangles(p.T, o.At, o.Count, n++, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        }
        int sub = 0;
        GwLens lens = (GwLens)255;
        int own = -1;
        GwTexture target = null;
        Vector2 px = new Vector2(gwScrW, gwScrH);
        void Lens(GwLens l, int k, int pass)
        {
            float mode = pass >= 2 ? 2f : l == GwLens.Flat ? 1f : 0f;
            cb.SetGlobalVector(kGwPx, new Vector4(1f / px.x, 1f / px.y, mode, 0f));
            if (l == lens && k == own) return;
            lens = l; own = k;
            if (l != GwLens.Flat) cb.SetGlobalMatrix(kGwVP, GwVP(l, p, k));
        }
        void Home() { if (target != null) cb.SetRenderTarget(target.Rt); else cb.SetRenderTarget(home); }
        void Grab(GwTexture to)
        {
            if (to?.Rt == null) return;
            if (target != null) cb.Blit(target.Rt, to.Rt); else cb.Blit(home, to.Rt);
            Home();
        }
        foreach (var o in p.Ops)
        {
            switch (o.Do)
            {
                case GwDo.Target:
                    target = o.Target;
                    if (target != null && target.Rt == null) target = null;
                    Home();
                    px = target != null ? new Vector2(target.W, target.H) : new Vector2(gwScrW, gwScrH);
                    if (o.View.width > 0f)
                    {
                        float kx = target != null ? target.Rt.width / (float)target.W : size.x / px.x, ky = target != null ? target.Rt.height / (float)target.H : size.y / px.y;
                        cb.SetViewport(new Rect(o.View.x * kx, (px.y - o.View.y - o.View.height) * ky, o.View.width * kx, o.View.height * ky));
                        px = new Vector2(o.View.width, o.View.height);
                    }
                    break;
                case GwDo.Clear: cb.ClearRenderTarget(o.ClearDepth, o.ClearColor, o.Clear.linear); break;
                case GwDo.Copy: Grab(o.Target); break;
                case GwDo.Model:
                    Lens(o.S.Lens, o.S.Own, 0);
                    GwModelRecord(cb, o.Model, depthOnly);
                    break;
                case GwDo.Screen:
                {
                    // the whole target's picture, changed
                    var fb = GwFullFrame();
                    Grab(fb);
                    var m = GwStateMat(o.S, false);
                    if (m == null) break;
                    gwBlock.Clear();
                    gwBlock.SetTexture(kGwBase, fb.Rt);
                    if (o.S.Bump != null) { var bp = GwPicture(o.S.Bump, 0); if (bp == null) break; gwBlock.SetTexture(kGwBumpId, bp); }
                    gwBlock.SetVector(kGwTint, Color.white);
                    gwBlock.SetVector(kGwUvX, new Vector4(1f, 0f, 0f, 0f)); gwBlock.SetVector(kGwUvY, new Vector4(0f, 1f, 0f, 0f));
                    gwBlock.SetVector(kGwFx0, o.S.Fx0); gwBlock.SetVector(kGwFx1, o.S.Fx1); gwBlock.SetVector(kGwFx2, o.S.Fx2);
                    Lens(GwLens.Flat, 0, 2);
                    cb.DrawMesh(GwWhole(), Matrix4x4.identity, m, 0, o.S.Pass, gwBlock);
                    break;
                }
                default:
                {
                    if (o.Count == 0) break;
                    int at = sub++;
                    if (depthOnly) break;
                    Texture t = o.S.Font != null ? o.S.Font.material.mainTexture : o.S.Tex == null ? Texture2D.whiteTexture : GwPicture(o.S.Tex, o.S.Frame);
                    if (t == null && o.S.Pass != 1) break; // (its picture's still being read)
                    var m = GwStateMat(o.S, false);
                    if (m == null) break;
                    gwBlock.Clear();
                    if (t != null) gwBlock.SetTexture(kGwBase, t);
                    if (o.S.Pass == 1)
                    {
                        var bp = GwPicture(o.S.Bump, o.S.Frame);
                        if (bp == null) break;
                        var fb = GwFullFrame();
                        Grab(fb);
                        gwBlock.SetTexture(kGwBumpId, bp);
                        gwBlock.SetTexture(kGwScreenId, fb.Rt);
                        gwBlock.SetVector(kGwFx0, o.S.Fx0);
                    }
                    gwBlock.SetVector(kGwTint, o.S.Tint);
                    gwBlock.SetVector(kGwUse, new Vector4(o.S.Font != null ? 1f : 0f, o.S.Cut, 1f, o.S.TexAlpha ? 1f : 0f));
                    gwBlock.SetVector(kGwUvX, o.S.UvX); gwBlock.SetVector(kGwUvY, o.S.UvY);
                    Lens(o.S.Lens, o.S.Own, o.S.Pass);
                    cb.DrawMesh(p.Mesh, Matrix4x4.identity, m, at, o.S.Pass, gwBlock);
                    break;
                }
            }
        }
        if (target != null) cb.SetRenderTarget(home);
    }
    Mesh gwWhole;
    Mesh GwWhole()
    {
        if (gwWhole != null) return gwWhole;
        gwWhole = new Mesh { name = "GMod whole", vertices = new[] { new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f), new Vector3(-1f, -1f) }, uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) },
            colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
        gwWhole.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        return gwWhole;
    }
    // the screen as it is so far (render.UpdateScreenEffectTexture)
    GwTexture GwFullFrame()
    {
        const string n = "_rt_fullframefb";
        if (gwTex.TryGetValue(n, out var t) && t.Rt != null && Mathf.Abs(t.W - gwScrW) < 2) return t;
        if (t != null && t.Rt != null) { t.Rt.Release(); Destroy(t.Rt); t.Rt = null; }
        return GwRtMake(n, gwScrW, gwScrH);
    }

    // ------------------------------------------------------------------ the camera's moments
    bool gwCbOn;
    void GwCbAttach(bool on)
    {
        if (on == gwCbOn || cam == null) return;
        gwCbOn = on;
        foreach (var (p, e) in new[] { (gwpDepth, CameraEvent.AfterDepthTexture), (gwpSky, CameraEvent.AfterSkybox), (gwpSolid, CameraEvent.AfterForwardOpaque), (gwpWorld, CameraEvent.AfterForwardAlpha), (gwpGun, CameraEvent.AfterForwardAlpha) })
        {
            if (p.Cb == null) p.Cb = new CommandBuffer { name = p.Name };
            if (on) cam.AddCommandBuffer(e, p.Cb); else cam.RemoveCommandBuffer(e, p.Cb);
        }
    }
    // (the view's drawn and its look done: Look.cs) the screen's effects and the HUD, over it
    void GwAfterView()
    {
        if (gw == null || !gwListed || vrOn || view == null) return;
        if (gwpScreen.Ops.Count == 0 && gwpHud.Ops.Count == 0) return;
        var to = viewPost && finished != null ? finished : view;
        var was = RenderTexture.active;
        foreach (var p in new[] { gwpScreen, gwpHud })
        {
            if (p.Ops.Count == 0) continue;
            GwRecord(p, to, new Vector2(to.width, to.height));
            Graphics.SetRenderTarget(to);
            Graphics.ExecuteCommandBuffer(p.Cb);
        }
        RenderTexture.active = was;
    }

    // VR, and anything the camera's moments can't carry: the world's shapes as plain meshes for this frame
    void GwPlainDraw(GwPhase p)
    {
        if (p.Ops.Count == 0 || p.V.Count == 0) return;
        GwTextsRead(p);
        if (p.Mesh == null) { p.Mesh = new Mesh { name = p.Name, indexFormat = IndexFormat.UInt32 }; p.Mesh.MarkDynamic(); }
        p.Mesh.Clear();
        var uv = new List<Vector2>(p.U.Count);
        foreach (var u in p.U) uv.Add(new Vector2(u.x, 1f - u.y)); // (the plain shader's: v up)
        p.Mesh.SetVertices(p.V); p.Mesh.SetUVs(0, uv); p.Mesh.SetColors(p.C);
        int n = 0;
        foreach (var o in p.Ops) if (o.Count > 0) n++;
        p.Mesh.subMeshCount = Mathf.Max(1, n);
        n = 0;
        foreach (var o in p.Ops) if (o.Count > 0) p.Mesh.SetTriangles(p.T, o.At, o.Count, n++, false);
        p.Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        n = 0;
        foreach (var o in p.Ops)
        {
            if (o.Count == 0) continue;
            int at = n++;
            if (o.S.Lens != GwLens.World || o.S.Pass != 0 || o.S.StComp != 8 || o.S.Mask == 0) continue;
            var t = o.S.Font != null ? o.S.Font.material.mainTexture : o.S.Tex == null ? Texture2D.whiteTexture : GwPicture(o.S.Tex, o.S.Frame);
            if (t == null) continue;
            var key = (t, o.S.Src, o.S.Dst);
            if (!gwVrMats.TryGetValue(key, out var m) || m == null)
            {
                var sh = Shader.Find("Hidden/Delirium/Fx");
                if (sh == null) return;
                m = new Material(sh) { mainTexture = t, renderQueue = 3010 };
                m.SetFloat("_SrcBlend", o.S.Src); m.SetFloat("_DstBlend", o.S.Dst);
                gwVrMats[key] = m;
            }
            Graphics.DrawMesh(p.Mesh, Matrix4x4.identity, m, 0, null, at);
        }
    }
    readonly Dictionary<(Texture, byte, byte), Material> gwVrMats = new Dictionary<(Texture, byte, byte), Material>();

    // ------------------------------------------------------------------ what the Lua calls
    static readonly byte[] kGwBlend = { 0, 1, 2, 4, 5, 10, 7, 8, 9, 3, 6 }; // (Garry's Mod's BLEND_ to Unity's)
    static double D(DynValue v, double d = 0) => v.Type == DataType.Number ? v.Number : d;
    void GwRenderHost(GmodLua L)
    {
        DynValue Nil = DynValue.Nil;
        bool Off() => gwp == null || !OnMain;
        void Def(string n, Action<CallbackArguments> f) => L.Def(n, a => { if (OnMain) f(a); return Nil; });
        // materials set
        Def("r_mat", a => gwrMat = GwMatId(a[0]) ?? GwPlain());
        Def("s_mat", a => gwsMat = GwMatId(a[0]) ?? GwPlain());
        // ---- the world's shapes
        Def("r_beam", a =>
        {
            if (Off()) return;
            GVec p = GmodMath.Vec(a[0]), q = GmodMath.Vec(a[1]);
            if (p == null || q == null) return;
            var m = gwrMat ?? GwPlain();
            var c = GwSeen(m, GwCol(a, 5));
            float w = GwWide(D(a[2], 1));
            gwrBeam.Clear();
            gwrBeam.Add((GwPlace(p), w, (float)D(a[3]), c)); gwrBeam.Add((GwPlace(q), w, (float)D(a[4], 1), c));
            GwBeamPut(m);
        });
        Def("r_beamstart", a => { gwrBeam.Clear(); gwrBeaming = true; });
        Def("r_beamadd", a =>
        {
            var p = GmodMath.Vec(a[0]);
            if (Off() || !gwrBeaming || p == null || gwrBeam.Count > 4000) return;
            gwrBeam.Add((GwPlace(p), GwWide(D(a[1], 1)), (float)D(a[2]), GwSeen(gwrMat, GwCol(a, 3))));
        });
        Def("r_beamend", a => { if (!Off() && gwrBeaming) GwBeamPut(gwrMat ?? GwPlain()); gwrBeaming = false; });
        Def("r_sprite", a =>
        {
            var p = GmodMath.Vec(a[0]);
            if (Off() || p == null || !GwRoom(4)) return;
            var m = gwrMat ?? GwPlain();
            GwShape(GwStateOf(m, false));
            Vector3 o = GwPlace(p), r = gwrRight * (GwWide(D(a[1], 1)) * 0.5f), u = gwrUp * (GwWide(D(a[2], 1)) * 0.5f);
            GwQuadPut(o - r + u, o + r + u, o + r - u, o - r - u, 0f, 0f, 1f, 1f, GwSeen(m, GwCol(a, 3)));
        });
        Def("r_quad", a =>
        {
            GVec p = GmodMath.Vec(a[0]), q = GmodMath.Vec(a[1]);
            if (Off() || p == null || q == null || !GwRoom(4)) return;
            var m = gwrMat ?? GwPlain();
            GwShape(GwStateOf(m, false));
            Vector3 o = GwPlace(p), n = DirFromSrc(q.X, q.Y, q.Z).normalized;
            if (gwrM != null) n = (GwPlace(p.X + q.X, p.Y + q.Y, p.Z + q.Z) - o).normalized;
            if (n.sqrMagnitude < 1e-6f) n = Vector3.up;
            Vector3 up = Mathf.Abs(n.y) > 0.99f ? Vector3.forward : Vector3.up;
            up = Quaternion.AngleAxis(-(float)D(a[8]), n) * Vector3.ProjectOnPlane(up, n).normalized;
            Vector3 r = Vector3.Cross(n, up) * (GwWide(D(a[2], 1)) * 0.5f), u = up * (GwWide(D(a[3], 1)) * 0.5f);
            GwQuadPut(o - r + u, o + r + u, o + r - u, o - r - u, 0f, 0f, 1f, 1f, GwSeen(m, GwCol(a, 4)));
        });
        Def("r_quad4", a =>
        {
            GVec p = GmodMath.Vec(a[0]), q = GmodMath.Vec(a[1]), r = GmodMath.Vec(a[2]), s = GmodMath.Vec(a[3]);
            if (Off() || p == null || q == null || r == null || s == null || !GwRoom(4)) return;
            var m = gwrMat ?? GwPlain();
            GwShape(GwStateOf(m, false));
            GwQuadPut(GwPlace(p), GwPlace(q), GwPlace(r), GwPlace(s), 0f, 0f, 1f, 1f, GwSeen(m, GwCol(a, 4)));
        });
        Def("r_sphere", a =>
        {
            var p = GmodMath.Vec(a[0]);
            if (Off() || p == null) return;
            var m = gwrMat ?? GwPlain();
            double r = D(a[1], 1);
            var s = GwStateOf(m, false);
            if (r < 0) { r = -r; if (s.Cull == 2) s.Cull = 1; }
            GwBall(GwPlace(p), GwWide(r), (int)D(a[2], 16), (int)D(a[3], 16), GwSeen(m, GwCol(a, 4)), s);
        });
        Def("r_line", a =>
        {
            GVec p = GmodMath.Vec(a[0]), q = GmodMath.Vec(a[1]);
            if (Off() || p == null || q == null || !GwRoom(6)) return;
            var s = GwStateOf(GwPlain(), false);
            if (a[6].Type == DataType.Boolean && !a[6].Boolean) s.ZTest = 8;
            GwShape(s);
            int i = gwp.V.Count;
            var c = GwCol(a, 2);
            GwPut(GwPlace(p), 0f, 0f, c); GwPut(GwPlace(q), 1f, 0f, c);
            GwThin(i, i + 1);
        });
        // a box (pos, angles, mins, maxs), its sides or its edges
        Def("r_box", a =>
        {
            GVec p = GmodMath.Vec(a[0]), lo = GmodMath.Vec(a[2]), hi = GmodMath.Vec(a[3]);
            var an = GmodMath.Ang(a[1]);
            if (Off() || p == null || an == null || lo == null || hi == null || !GwRoom(72)) return;
            GmodMath.Axes(an, out var f, out var r, out var u);
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                double x = (i & 1) != 0 ? hi.X : lo.X, y = (i & 2) != 0 ? hi.Y : lo.Y, z = (i & 4) != 0 ? hi.Z : lo.Z;
                v[i] = GwPlace(p.X + f.X * x - r.X * y + u.X * z, p.Y + f.Y * x - r.Y * y + u.Y * z, p.Z + f.Z * x - r.Z * y + u.Z * z);
            }
            bool wire = a[8].CastToBool();
            var m = wire ? GwPlain() : gwrMat ?? GwPlain();
            var c = GwSeen(m, GwCol(a, 4));
            GwShape(GwStateOf(m, false));
            if (wire)
            {
                int o = gwp.V.Count;
                foreach (var q in v) GwPut(q, 0f, 0f, c);
                foreach (var (i, j) in new[] { (0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7) }) GwThin(o + i, o + j);
                return;
            }
            foreach (var (i, j, k, l) in new[] { (5, 7, 3, 1), (6, 4, 0, 2), (7, 6, 2, 3), (4, 5, 1, 0), (6, 7, 5, 4), (0, 1, 3, 2) }) GwQuadPut(v[i], v[j], v[k], v[l], 0f, 0f, 1f, 1f, c);
        });
        // ---- mesh
        Def("m_begin", a => { gwmOn = !Off() && GwRoom(3); if (!gwmOn) return; gwmPrim = (int)D(a[0], 2); gwmN = 0; gwmC = new Color32(255, 255, 255, 255); gwmU = gwmV = 0f; GwShape(GwStateOf(gwrMat ?? GwPlain(), gwrLens == GwLens.Flat)); gwmAt = gwp.V.Count; });
        Def("m_pos", a => { var p = GmodMath.Vec(a[0]); if (p != null) { gwmX = p.X; gwmY = p.Y; gwmZ = p.Z; } else { gwmX = D(a[0]); gwmY = D(a[1]); gwmZ = D(a[2]); } });
        Def("m_uv", a => { if (D(a[0]) == 0) { gwmU = (float)D(a[1]); gwmV = (float)D(a[2]); } });
        Def("m_col", a => gwmC = GwCol(a, 0));
        Def("m_next", a => { if (!gwmOn || !GwRoom(1)) return; GwPut(GwPlace(gwmX, gwmY, gwmZ), gwmU, gwmV, GwSeen(gwrMat, gwmC)); gwmN++; });
        L.Def("m_count", a => DynValue.NewNumber(gwmN));
        Def("m_end", a => { if (gwmOn) GwMeshEnd(); });
        // a mesh built once (Mesh():BuildFromTriangles) and drawn as it is
        L.Def("im_make", a =>
        {
            var t = a[0].Type == DataType.Table ? a[0].Table : null;
            if (t == null) return Nil;
            int n = Mathf.Min(t.Length, 60000);
            var k = new GwKept { P = new double[n * 3], U = new Vector2[n], C = new Color32[n] };
            for (int i = 0; i < n; i++)
            {
                var v = t.Get(i + 1).Table;
                if (v == null) continue;
                var p = GmodMath.Vec(v.Get("pos"));
                if (p != null) { k.P[i * 3] = p.X; k.P[i * 3 + 1] = p.Y; k.P[i * 3 + 2] = p.Z; }
                k.U[i] = new Vector2((float)D(v.Get("u")), (float)D(v.Get("v")));
                var c = v.Get("color").Table;
                k.C[i] = c == null ? new Color32(255, 255, 255, 255) : new Color32(B8(D(c.Get("r"), 255)), B8(D(c.Get("g"), 255)), B8(D(c.Get("b"), 255)), B8(D(c.Get("a"), 255)));
            }
            gwKept.Add(k);
            return DynValue.NewNumber(gwKept.Count - 1);
        });
        Def("im_draw", a =>
        {
            int i = (int)D(a[0], -1);
            if (Off() || i < 0 || i >= gwKept.Count || gwKept[i] == null) return;
            var k = gwKept[i];
            if (!GwRoom(k.U.Length)) return;
            var m = gwrMat ?? GwPlain();
            GwShape(GwStateOf(m, gwrLens == GwLens.Flat));
            int o = gwp.V.Count;
            for (int v = 0; v < k.U.Length; v++) GwPut(GwPlace(k.P[v * 3], k.P[v * 3 + 1], k.P[v * 3 + 2]), k.U[v].x, k.U[v].y, GwSeen(m, k.C[v]));
            for (int v = 0; v + 2 < k.U.Length; v += 3) GwTriI(o + v, o + v + 1, o + v + 2);
        });
        Def("im_free", a => { int i = (int)D(a[0], -1); if (i >= 0 && i < gwKept.Count) gwKept[i] = null; });
        // ---- the 2D surface (x, y, w, h, r, g, b, a)
        Def("s_rect", a =>
        {
            if (Off() || !GwRoom(4)) return;
            GwShape(GwStateOf(GwPlain(), true));
            double x = D(a[0]), y = D(a[1]), w = D(a[2]), h = D(a[3]);
            GwQuadPut(GwPlace(x, y, 0), GwPlace(x + w, y, 0), GwPlace(x + w, y + h, 0), GwPlace(x, y + h, 0), 0f, 0f, 1f, 1f, GwCol(a, 4));
        });
        Def("s_tex", a => // (..., u0, v0, u1, v1, turned by degrees about its middle)
        {
            if (Off() || !GwRoom(4)) return;
            var m = gwsMat ?? GwPlain();
            GwShape(GwStateOf(m, true));
            double x = D(a[0]), y = D(a[1]), w = D(a[2]), h = D(a[3]), t = D(a[12]);
            var c = GwSeen(m, GwCol(a, 4));
            float u0 = (float)D(a[8]), v0 = (float)D(a[9]), u1 = (float)D(a[10], 1), v1 = (float)D(a[11], 1);
            if (t == 0) { GwQuadPut(GwPlace(x, y, 0), GwPlace(x + w, y, 0), GwPlace(x + w, y + h, 0), GwPlace(x, y + h, 0), u0, v0, u1, v1, c); return; }
            double cx = x + w / 2, cy = y + h / 2, cs = Math.Cos(-t * Math.PI / 180), sn = Math.Sin(-t * Math.PI / 180);
            Vector3 P(double px, double py) => GwPlace(cx + px * cs - py * sn, cy + px * sn + py * cs, 0);
            GwQuadPut(P(-w / 2, -h / 2), P(w / 2, -h / 2), P(w / 2, h / 2), P(-w / 2, h / 2), u0, v0, u1, v1, c);
        });
        Def("s_line", a =>
        {
            if (Off() || !GwRoom(6)) return;
            GwShape(GwStateOf(GwPlain(), true));
            int i = gwp.V.Count;
            var c = GwCol(a, 4);
            GwPut(GwPlace(D(a[0]), D(a[1]), 0), 0f, 0f, c); GwPut(GwPlace(D(a[2]), D(a[3]), 0), 1f, 0f, c);
            GwThin(i, i + 1);
        });
        Def("s_poly", a =>
        {
            var t = a[0].Type == DataType.Table ? a[0].Table : null;
            if (Off() || t == null || t.Length < 3 || !GwRoom(t.Length)) return;
            var m = gwsMat ?? GwPlain();
            GwShape(GwStateOf(m, true));
            int o = gwp.V.Count, n = t.Length;
            var c = GwSeen(m, GwCol(a, 1));
            for (int i = 1; i <= n; i++) { var v = t.Get(i).Table; GwPut(v == null ? Vector3.zero : GwPlace(D(v.Get("x")), D(v.Get("y")), 0), v == null ? 0f : (float)D(v.Get("u")), v == null ? 0f : (float)D(v.Get("v")), c); }
            for (int i = 1; i + 1 < n; i++) GwTriI(o, o + i, o + i + 1);
        });
        // a box with round corners (radius, x, y, w, h, colour, which corners: 1 top left, 2 top right, 4 bottom left, 8 bottom right)
        Def("s_round", a =>
        {
            if (Off() || !GwRoom(40)) return;
            GwShape(GwStateOf(GwPlain(), true));
            double r = D(a[0]), x = D(a[1]), y = D(a[2]), w = D(a[3]), h = D(a[4]);
            r = Math.Max(0, Math.Min(r, Math.Min(w, h) / 2));
            var c = GwCol(a, 5);
            int which = (int)D(a[9], 15), o = gwp.V.Count, n = 0;
            GwPut(GwPlace(x + w / 2, y + h / 2, 0), 0.5f, 0.5f, c);
            void Corner(double cx, double cy, double qx, double qy, double from, bool on)
            {
                if (!on || r < 0.5) { GwPut(GwPlace(qx, qy, 0), 0f, 0f, c); n++; return; }
                for (int i = 0; i <= 6; i++) { double t = from + Math.PI / 2 * i / 6; GwPut(GwPlace(cx + Math.Cos(t) * r, cy + Math.Sin(t) * r, 0), 0f, 0f, c); n++; }
            }
            Corner(x + r, y + r, x, y, Math.PI, (which & 1) != 0);
            Corner(x + w - r, y + r, x + w, y, Math.PI * 1.5, (which & 2) != 0);
            Corner(x + w - r, y + h - r, x + w, y + h, 0, (which & 8) != 0);
            Corner(x + r, y + h - r, x, y + h, Math.PI * 0.5, (which & 4) != 0);
            for (int i = 1; i <= n; i++) GwTriI(o, o + i, o + (i == n ? 1 : i + 1));
        });
        L.Def("font_make", a => // (asked for as the addons' files run, too)
        {
            string n = a[0].CastToString() ?? "";
            var f = new GwFont { Face = a[1].CastToString() ?? "Arial", Size = Mathf.Clamp((float)D(a[2], 13), 4f, 255f), Style = D(a[3], 500) >= 650 ? (a[4].CastToBool() ? FontStyle.BoldAndItalic : FontStyle.Bold) : a[4].CastToBool() ? FontStyle.Italic : FontStyle.Normal };
            lock (gwFonts) gwFonts[n] = f;
            return Nil;
        });
        L.Def("font_size", a => { if (!OnMain) return DynValue.NewTuple(DynValue.NewNumber(8 * (a[1].CastToString() ?? "").Length), DynValue.NewNumber(16)); var z = GwTextSize(GwFontOf(a[0].CastToString()), a[1].CastToString() ?? ""); return DynValue.NewTuple(DynValue.NewNumber(Mathf.Round(z.x)), DynValue.NewNumber(Mathf.Round(z.y))); });
        Def("s_text", a => { if (!Off()) GwText(GwFontOf(a[0].CastToString()), a[1].CastToString(), (float)D(a[2]), (float)D(a[3]), GwCol(a, 4)); });
        // ---- state
        Def("r_ignorez", a => gwrIgnoreZ = a[0].CastToBool());
        Def("r_depth", a => { gwrDepthOver = a[0].CastToBool(); gwrDepthWrite = a[1].CastToBool(); });
        Def("r_blendfn", a =>
        {
            gwrBlendOver = a[0].CastToBool();
            byte K(int i, int d) { int v = (int)D(a[i], d); return kGwBlend[v >= 0 && v < kGwBlend.Length ? v : d]; }
            gwrOvSrc = K(1, 4); gwrOvDst = K(2, 5); gwrOvSrcA = K(3, 1); gwrOvDstA = K(4, 5);
        });
        Def("r_mask", a => { gwrMaskOver = a[0].CastToBool(); gwrMaskColor = a[1].CastToBool(); });
        Def("r_maska", a => { gwrMaskAlphaOver = a[0].CastToBool(); gwrMaskAlpha = a[1].CastToBool(); });
        Def("r_stencil", a =>
        {
            int v = (int)D(a[1]);
            switch (a[0].CastToString())
            {
                case "on": gwrStencil = a[1].CastToBool(); break;
                case "ref": gwstRef = (byte)v; break;
                case "read": gwstRead = (byte)v; break;
                case "write": gwstWrite = (byte)v; break;
                case "comp": gwstComp = (byte)Mathf.Clamp(v, 1, 8); break;   // (STENCIL_ALWAYS and the rest: Unity's numbers too)
                case "pass": gwstPass = (byte)Mathf.Clamp(v - 1, 0, 7); break;
                case "fail": gwstFail = (byte)Mathf.Clamp(v - 1, 0, 7); break;
                case "zfail": gwstZFail = (byte)Mathf.Clamp(v - 1, 0, 7); break;
            }
        });
        Def("r_modul", a => { gwrModul = new Vector3((float)D(a[0], 1), (float)D(a[1], 1), (float)D(a[2], 1)); });
        Def("r_alpha", a => gwrBlend = Mathf.Clamp01((float)D(a[0], 1)));
        Def("r_override", a => gwrOverride = GwMatId(a[0]));
        Def("r_dark", a => { gwrDark = a[0].CastToBool(); if (a[1].Type == DataType.Number) gwrDarkCol = new Vector3((float)D(a[1]), (float)D(a[2]), (float)D(a[3])); });
        Def("r_push", a => { gwrMats.Add(gwrM); var m = GmodMath.Mat(a[0]); if (m == null) return; var n = (double[])m.M.Clone(); if (a[1].CastToBool() && gwrM != null) n = GwMul(gwrM, n); gwrM = n; });
        Def("r_pop", a => { if (gwrMats.Count == 0) return; gwrM = gwrMats[gwrMats.Count - 1]; gwrMats.RemoveAt(gwrMats.Count - 1); });
        // ---- cameras: "2d", "3d" (pos, ang, fov...), "3d2d" (pos, ang, scale), "end"
        Def("r_cam", a =>
        {
            string k = a[0].CastToString();
            if (k == "end")
            {
                if (gwrCams.Count == 0) return;
                var w = gwrCams[gwrCams.Count - 1];
                gwrCams.RemoveAt(gwrCams.Count - 1);
                gwrLens = w.Lens; gwrOwn = w.Own; gwrM = w.M; gwrEye = w.Eye; gwrRight = w.R; gwrUp = w.U;
                return;
            }
            gwrCams.Add(new GwCam { Lens = gwrLens, Own = gwrOwn, M = gwrM, Eye = gwrEye, R = gwrRight, U = gwrUp });
            if (k == "2d") { gwrLens = GwLens.Flat; gwrM = null; return; }
            var p = GmodMath.Vec(a[1]); var an = GmodMath.Ang(a[2]);
            if (k == "3d2d")
            {
                if (p == null || an == null) return;
                GmodMath.Axes(an, out var f, out var r, out var u);
                double s = D(a[3], 1);
                gwrM = new[] { f.X * s, r.X * s, u.X * s, p.X, f.Y * s, r.Y * s, u.Y * s, p.Y, f.Z * s, r.Z * s, u.Z * s, p.Z, 0, 0, 0, 1 };
                if (gwrLens == GwLens.Flat) gwrLens = GwLens.World;
                return;
            }
            gwrM = null;
            if (p == null && an == null && a[3].Type != DataType.Number || gwp == null) { gwrLens = GwLens.World; gwrEye = cam.transform.position; gwrRight = cam.transform.right; gwrUp = cam.transform.up; return; }
            Vector3 at = p != null ? FromSrc(p.X, p.Y, p.Z) : cam.transform.position, fw = cam.transform.forward, up = cam.transform.up;
            if (an != null) { GmodMath.Axes(an, out var f, out _, out var u); fw = DirFromSrc(f.X, f.Y, f.Z); up = DirFromSrc(u.X, u.Y, u.Z); }
            float vw = (float)D(a[6]), vh = (float)D(a[7]);
            float asp = vw > 0f && vh > 0f ? vw / vh : gwrTargets.Count > 0 ? gwrTargets[gwrTargets.Count - 1].t.W / (float)gwrTargets[gwrTargets.Count - 1].t.H : gwScrW / (float)gwScrH;
            float fov = a[3].Type == DataType.Number ? 2f * Mathf.Atan(Mathf.Tan((float)a[3].Number * 0.5f * Mathf.Deg2Rad) / asp) * Mathf.Rad2Deg : cam.fieldOfView;
            float near = Mathf.Max(0.005f, (float)D(a[8], 3) * kSrc), far = Mathf.Max(near + 1f, (float)D(a[9], 30000) * kSrc);
            var rot = Quaternion.LookRotation(fw, up);
            var viewM = Matrix4x4.TRS(at, rot, new Vector3(1f, 1f, -1f)).inverse;
            gwp.Own.Add(GL.GetGPUProjectionMatrix(Matrix4x4.Perspective(Mathf.Clamp(fov, 1f, 170f), asp, near, far), true) * viewM);
            gwrLens = GwLens.Own; gwrOwn = gwp.Own.Count - 1;
            gwrEye = at; gwrRight = rot * Vector3.right; gwrUp = rot * Vector3.up;
        });
        // ---- render targets: "push" (name, x, y, w, h), "pop", "clear", "copy"
        Def("r_target", a =>
        {
            string k = a[0].CastToString();
            if (k == "push")
            {
                string n = GwTexName(a[1].CastToString());
                if (!gwTex.TryGetValue(n, out var t)) return;
                if (t.Rt == null) t = GwRtMake(n, t.W, t.H);
                var r = a[4].Type == DataType.Number && D(a[4]) > 0 ? new Rect((float)D(a[2]), (float)D(a[3]), (float)D(a[4]), (float)D(a[5])) : new Rect(0f, 0f, 0f, 0f);
                gwrTargets.Add((t, r));
                if (gwp != null) gwp.Ops.Add(new GwOp { Do = GwDo.Target, Target = t, View = r });
            }
            else if (k == "pop")
            {
                if (gwrTargets.Count == 0) return;
                gwrTargets.RemoveAt(gwrTargets.Count - 1);
                var was = gwrTargets.Count > 0 ? gwrTargets[gwrTargets.Count - 1] : (null, default);
                if (gwp != null) gwp.Ops.Add(new GwOp { Do = GwDo.Target, Target = was.Item1, View = was.Item2 });
            }
        });
        Def("r_clear", a => // (r, g, b, a, depth) or (nil, , , , depth)
        {
            if (Off()) return;
            bool col = a[0].Type == DataType.Number;
            // (the camera's own picture: only a part drawn over is safe to clear; its colour is let be)
            if (gwrTargets.Count == 0 && col && gwp != gwpScreen && gwp != gwpHud) col = false;
            if (gwrTargets.Count == 0 && gwp != gwpScreen && gwp != gwpHud) { GwStencilClear(); return; }
            gwp.Ops.Add(new GwOp { Do = GwDo.Clear, ClearColor = col, ClearDepth = a[4].CastToBool() || !col, Clear = new Color((float)D(a[0]) / 255f, (float)D(a[1]) / 255f, (float)D(a[2]) / 255f, (float)D(a[3], 255) / 255f) });
        });
        Def("r_stencilclear", a => { if (!Off()) GwStencilClear(); });
        Def("r_grab", a => { if (Off()) return; GwTexture t = a[0].Type == DataType.String ? (gwTex.TryGetValue(GwTexName(a[0].String), out var q) ? q : null) : GwFullFrame(); if (t != null && t.Rt == null) t = GwRtMake(t.Name, t.W, t.H); gwp.Ops.Add(new GwOp { Do = GwDo.Copy, Target = t }); });
        L.Def("r_grabname", a => DynValue.NewString("_rt_fullframefb"));
        L.Def("r_viewport", a => // (how big what's drawn into is)
        {
            if (gwrTargets.Count == 0) return DynValue.NewTuple(DynValue.NewNumber(gwScrW), DynValue.NewNumber(gwScrH));
            var t = gwrTargets[gwrTargets.Count - 1];
            return t.r.width > 0f ? DynValue.NewTuple(DynValue.NewNumber(t.r.width), DynValue.NewNumber(t.r.height)) : DynValue.NewTuple(DynValue.NewNumber(t.t.W), DynValue.NewNumber(t.t.H));
        });
        L.Def("r_target_name", a => gwrTargets.Count == 0 ? Nil : DynValue.NewString(gwrTargets[gwrTargets.Count - 1].t.Name));
        Def("r_whole", a => // render.DrawScreenQuad
        {
            if (Off() || !GwRoom(4)) return;
            var s = GwStateOf(gwrMat ?? GwPlain(), true);
            s.Lens = GwLens.Flat;
            GwShape(s);
            var z = L.Call("ScrW"); var y = L.Call("ScrH");
            float w = z != null ? (float)z.Number : gwScrW, h = y != null ? (float)y.Number : gwScrH;
            GwQuadPut(Vector3.zero, new Vector3(w, 0f), new Vector3(w, h), new Vector3(0f, h), 0f, 0f, 1f, 1f, new Color32(255, 255, 255, 255));
        });
        // ---- what's done to the whole picture: "colour", "sharpen", "sobel", "texturize"
        Def("r_screen", a =>
        {
            if (Off()) return;
            var s = new GwState { Mask = 15, StComp = 8, StRead = 255, StWrite = 255, ZTest = 8, Src = 1, SrcA = 1, Lens = GwLens.Flat, Tint = Color.white };
            float F(int i, double d = 0) => (float)D(a[i], d);
            switch (a[0].CastToString())
            {
                case "colour": s.Pass = 2; s.Fx0 = new Vector4(F(1), F(2), F(3), 0f); s.Fx1 = new Vector4(F(4), F(5, 1), F(6, 1), 0f); s.Fx2 = new Vector4(F(7), F(8), F(9), 0f); break;
                case "sharpen": s.Pass = 3; s.Fx0 = new Vector4(F(1), F(2, 1), 0f, 0f); break;
                case "sobel": s.Pass = 3; s.Fx0 = new Vector4(0f, 1f, Mathf.Max(0.02f, F(1, 0.5)), 0f); break;
                case "texturize":
                {
                    var m = GwMatId(a[2]);
                    if (m?.Base == null || m.Base.Error) return;
                    s.Pass = 3; s.Bump = m.Base; s.Fx0 = new Vector4(0f, 1f, 0f, 1f);
                    float tile = m.Base.H, n = Mathf.Max(1f, Mathf.Round(m.Base.W / tile)), k = Mathf.Max(0.05f, F(1, 1));
                    s.Fx1 = new Vector4(n, gwScrW / tile * k, gwScrH / tile * k, 0f);
                    break;
                }
                default: return;
            }
            gwp.Ops.Add(new GwOp { Do = GwDo.Screen, S = s });
        });
        // lights
        Def("dlight", a => GwDlight((int)D(a[0]), GmodMath.Vec(a[1]), (float)D(a[2], 255), (float)D(a[3], 255), (float)D(a[4], 255), (float)D(a[5], 1), (float)D(a[6], 128), (float)D(a[7]), (float)D(a[8])));
        L.Def("r_light", a => // render.ComputeLighting(pos, normal)
        {
            var n = GmodMath.Vec(a[1]);
            var c = GwLightAt(n != null ? DirFromSrc(n.X, n.Y, n.Z).normalized : Vector3.up);
            return DynValue.NewTuple(DynValue.NewNumber(c.x), DynValue.NewNumber(c.y), DynValue.NewNumber(c.z));
        });
        L.Def("r_view", a => // where the camera is and what it sees: origin, angles, fov across (this screen's shape, 4:3), the view model's
        {
            if (!OnMain || cam == null) return Nil;
            float t = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), g = Mathf.Tan(gwGunFov * 0.5f * Mathf.Deg2Rad), asp = cam.aspect;
            double H(float v) => 2.0 * Math.Atan(v) * 180.0 / Math.PI;
            var s = ToSrc(cam.transform.position);
            var an = SrcAngles(DirToSrc(cam.transform.forward), DirToSrc(cam.transform.up));
            return DynValue.NewTuple(GmodMath.V(s.x, s.y, s.z), GmodMath.A(an.x, an.y, an.z), DynValue.NewNumber(H(t * asp)), DynValue.NewNumber(H(t * 4f / 3f)), DynValue.NewNumber(H(g * asp)), DynValue.NewNumber(H(g * 4f / 3f)), DynValue.NewNumber(asp));
        });
        L.Def("toscreen", a =>
        {
            var p = GmodMath.Vec(a[0]);
            if (!OnMain || cam == null || p == null) return DynValue.NewTuple(DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.False);
            var v = cam.worldToCameraMatrix.MultiplyPoint3x4(FromSrc(p.X, p.Y, p.Z));
            float t = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), z = Mathf.Abs(v.z) < 1e-4f ? 1e-4f : -v.z;
            float x = v.x / (z * t * cam.aspect), y = v.y / (z * t);
            return DynValue.NewTuple(DynValue.NewNumber((x * 0.5f + 0.5f) * gwScrW), DynValue.NewNumber((0.5f - y * 0.5f) * gwScrH), DynValue.NewBoolean(z > 0f && Mathf.Abs(x) <= 1f && Mathf.Abs(y) <= 1f));
        });
    }
    // the stencil put back to nothing where the camera draws: a shape over all of it that writes only zeros there
    void GwStencilClear()
    {
        var s = new GwState { Tex = null, Src = 0, Dst = 1, SrcA = 0, DstA = 1, ZTest = 8, Mask = 0, StRead = 255, StWrite = 255, StComp = 8, StPass = 1, StFail = 1, StZFail = 1, Lens = GwLens.Flat, Cut = -1f, Tint = Color.white, UvX = new Vector4(1f, 0f, 0f, 0f), UvY = new Vector4(0f, 1f, 0f, 0f) };
        if (!GwRoom(4)) return;
        GwShape(s);
        float w = gwScrW, h = gwScrH;
        if (gwrTargets.Count > 0) { var t = gwrTargets[gwrTargets.Count - 1]; w = t.r.width > 0f ? t.r.width : t.t.W; h = t.r.width > 0f ? t.r.height : t.t.H; }
        GwQuadPut(Vector3.zero, new Vector3(w, 0f), new Vector3(w, h), new Vector3(0f, h), 0f, 0f, 1f, 1f, new Color32(255, 255, 255, 255));
    }
    sealed class GwKept { public double[] P; public Vector2[] U; public Color32[] C; }
    readonly List<GwKept> gwKept = new List<GwKept>();
    static double[] GwMul(double[] a, double[] b)
    {
        var r = new double[16];
        for (int i = 0; i < 16; i += 4) for (int j = 0; j < 4; j++) r[i + j] = a[i] * b[j] + a[i + 1] * b[4 + j] + a[i + 2] * b[8 + j] + a[i + 3] * b[12 + j];
        return r;
    }

    // ------------------------------------------------------------------ light
    // DynamicLight's: a light of the sandbox's own for each (a few), and for the models drawn here
    sealed class GwLamp { public int Id; public Light L; public Vector3 At; public Vector3 Col; public float Range, Dies, Decay; }
    readonly List<GwLamp> gwLamps = new List<GwLamp>();
    void GwDlight(int id, GVec at, float r, float g, float b, float bright, float size, float decay, float dies)
    {
        if (at == null || size <= 1f) return;
        GwLamp k = null;
        foreach (var q in gwLamps) if (q.Id == id) k = q;
        if (k == null) { if (gwLamps.Count >= 12) return; k = new GwLamp { Id = id }; gwLamps.Add(k); }
        k.At = FromSrc(at.X, at.Y, at.Z);
        float m = Mathf.Clamp(Mathf.Pow(2f, Mathf.Clamp(bright, -2f, 8f)) * 0.5f, 0f, 8f);
        k.Col = new Vector3(Mathf.GammaToLinearSpace(r / 255f), Mathf.GammaToLinearSpace(g / 255f), Mathf.GammaToLinearSpace(b / 255f)) * m;
        k.Range = Mathf.Clamp(size * kSrc, 0.05f, 40f);
        k.Dies = dies > 0f ? dies : Time.time + 0.05f;
        k.Decay = decay * kSrc;
    }
    void GwLampsUpdate(float dt)
    {
        int real = 0, most = OnQuest ? 1 : 3;
        for (int i = gwLamps.Count - 1; i >= 0; i--)
        {
            var k = gwLamps[i];
            k.Range -= k.Decay * dt;
            if (Time.time > k.Dies + 0.001f || k.Range <= 0.02f) { if (k.L != null) Destroy(k.L.gameObject); gwLamps.RemoveAt(i); }
        }
        foreach (var k in gwLamps)
        {
            if (real >= most) { if (k.L != null) k.L.enabled = false; continue; }
            real++;
            if (k.L == null) { k.L = new GameObject("GMod light").AddComponent<Light>(); k.L.type = LightType.Point; k.L.shadows = LightShadows.None; }
            k.L.enabled = true;
            k.L.transform.position = k.At;
            k.L.range = k.Range * 1.4f;
            float top = Mathf.Max(0.001f, Mathf.Max(k.Col.x, Mathf.Max(k.Col.y, k.Col.z)));
            k.L.color = new Color(k.Col.x / top, k.Col.y / top, k.Col.z / top).gamma;
            k.L.intensity = Mathf.LinearToGammaSpace(Mathf.Min(1f, top * 0.5f)) * Mathf.Max(1f, top * 0.5f) * 2f;
        }
    }

    // the sandbox's light where you stand, for the models drawn here: the sun (less in a shadow), the sky by direction
    Light gwSun;
    float gwSunSeen = 1f, gwSunAt;
    Vector3 gwLightDir = Vector3.up, gwLightCol = Vector3.one, gwAmbUp = Vector3.one * 0.5f, gwAmbMid = Vector3.one * 0.4f, gwAmbDown = Vector3.one * 0.3f;
    readonly Vector3[] gwAmbDirs = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
    readonly Color[] gwAmbCols = new Color[6];
    void GwLightLook()
    {
        if (gwSun == null || !gwSun.isActiveAndEnabled)
        {
            gwSun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.enabled && (gwSun == null || l.intensity > gwSun.intensity)) gwSun = l;
        }
        if (gwSun != null)
        {
            gwLightDir = -gwSun.transform.forward;
            var c = gwSun.color.linear * gwSun.intensity;
            if (Time.time - gwSunAt > 0.12f || Time.time < gwSunAt)
            {
                gwSunAt = Time.time;
                gwSunBlocked = Physics.Raycast(cam.transform.position, gwLightDir, 120f, VrWorldMask(), QueryTriggerInteraction.Ignore);
            }
            gwSunSeen = Mathf.MoveTowards(gwSunSeen, gwSunBlocked ? 0.12f : 1f, Time.deltaTime * 5f);
            gwLightCol = new Vector3(c.r, c.g, c.b) * gwSunSeen;
        }
        else gwLightCol = Vector3.zero;
        var sh = RenderSettings.ambientProbe;
        sh.Evaluate(gwAmbDirs, gwAmbCols);
        Vector3 C(int i) => Vector3.Max(new Vector3(gwAmbCols[i].r, gwAmbCols[i].g, gwAmbCols[i].b), Vector3.one * 0.02f);
        gwAmbUp = C(0); gwAmbDown = C(1); gwAmbMid = (C(2) + C(3) + C(4) + C(5)) * 0.25f;
    }
    bool gwSunBlocked;
    Vector3 GwLightAt(Vector3 n) => gwLightCol * Mathf.Clamp01(Vector3.Dot(n, gwLightDir)) + (n.y > 0f ? Vector3.Lerp(gwAmbMid, gwAmbUp, n.y) : Vector3.Lerp(gwAmbMid, gwAmbDown, -n.y));
}
