// The addons' models as they move (native/bsp/src/vmodel.rs reads them): view models, world models and whatever the
// Lua draws (ClientsideModel, an entity's DrawModel): their sequences, body groups, skins, materials set over them,
// bones the Lua moves, attachments. Skinned on the graphics card (DeliriumGmodModel.shader): no GameObject each.
//
// A model is read on a thread the first time it's asked for; its textures as they're first drawn (GmodMaterials.cs).
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Rendering;

public partial class Game
{
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvm_open(byte[] spec, byte[] roots);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvm_blob(int model, byte[] outBytes, int cap);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvm_eval(int model, int seq, float cycle, int from, float fromCycle, float fade, float[] pars, int npars, float[] outBones, int cap);

    const int kGwBones = 128;

    sealed class GwSeqInfo { public string Name, Act; public int Flags, Frames; public float Dur, Fps, FadeIn, FadeOut; public readonly List<(float cycle, int ev, string opt, string name)> Events = new List<(float, int, string, string)>(); }
    sealed class GwMdl
    {
        public string Path, Why;
        public int Handle = -1;
        public volatile int State;             // 0 being read, 1 read, 2 not to be had
        public string[] Bones = new string[0];
        public int[] Parent;
        public Matrix4x4[] ToBone;             // the model's space to each bone's, as it was made
        public string[] Mats = new string[0];
        public int[][] Skins;
        public (string name, string[] models)[] Parts = new (string, string[])[0];
        public Vector3[] V, N, B, W; public Vector2[] U;
        public (int part, int model, int mat, int[] tris)[] Meshes;
        public (string name, int bone, Matrix4x4 at)[] Attach = new (string, int, Matrix4x4)[0];
        public GwSeqInfo[] Seqs = new GwSeqInfo[0];
        public (string name, float lo, float hi)[] Params = new (string, float, float)[0];
        public Vector3 Lo, Hi;
        public Mesh Mesh;
        public GwMat[] Made;
        public readonly Dictionary<string, int> BoneOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int Seq(string name) { for (int i = 0; i < Seqs.Length; i++) if (string.Equals(Seqs[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i; return -1; }
    }
    readonly Dictionary<string, GwMdl> gwMdls = new Dictionary<string, GwMdl>(StringComparer.OrdinalIgnoreCase);

    static string GwMdlKey(string model)
    {
        string k = (model ?? "").Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
        if (k != "" && !k.EndsWith(".mdl")) k += ".mdl";
        return k;
    }
    GwMdl GwMdlOf(string model, bool wait = false)
    {
        string key = GwMdlKey(model);
        if (key == "" || key == "models/error.mdl") return null;
        GwMdl m;
        lock (gwMdls)
        {
            if (gwMdls.TryGetValue(key, out m)) { if (!wait) return m; }
            else
            {
                gwMdls[key] = m = new GwMdl { Path = key };
                string spec = GwSpec(key), roots = GwModelRoots();
                var made = m;
                if (wait) GwMdlRead(made, spec, roots);
                else new Thread(() => GwMdlRead(made, spec, roots)) { IsBackground = true, Name = "GMod model" }.Start();
                return m;
            }
        }
        for (int i = 0; wait && m.State == 0 && i < 400; i++) Thread.Sleep(10);
        return m;
    }
    static void GwMdlRead(GwMdl m, string spec, string roots)
    {
        try
        {
            int h = dvm_open(Z(spec), Z(roots));
            if (h < 0) { m.Why = NativeError(); m.State = 2; return; }
            int n = dvm_blob(h, null, 0);
            var b = new byte[Math.Max(0, n)];
            dvm_blob(h, b, n);
            GwMdlParse(m, b);
            m.Handle = h;
            m.State = 1;
        }
        catch (Exception e) { m.Why = e.Message; m.State = 2; }
    }
    static void GwMdlParse(GwMdl m, byte[] b)
    {
        int at = 4;
        int I() { int v = BitConverter.ToInt32(b, at); at += 4; return v; }
        float F() { float v = BitConverter.ToSingle(b, at); at += 4; return v; }
        string S() { int n = I(); string s = Encoding.UTF8.GetString(b, at, n); at += n; return s; }
        Vector3 V3() { float x = F(), y = F(); return new Vector3(x, y, F()); }
        Matrix4x4 M() { var r = Matrix4x4.identity; for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) r[i, j] = F(); return r; }
        if (b.Length < 8 || b[0] != 'D' || b[1] != 'V' || b[2] != 'M' || b[3] != '2') throw new Exception("not a model's block");
        int nb = I();
        m.Bones = new string[nb]; m.Parent = new int[nb]; m.ToBone = new Matrix4x4[nb];
        for (int i = 0; i < nb; i++) { m.Bones[i] = S(); m.Parent[i] = I(); m.ToBone[i] = M(); if (!m.BoneOf.ContainsKey(m.Bones[i])) m.BoneOf[m.Bones[i]] = i; }
        m.Mats = new string[I()];
        for (int i = 0; i < m.Mats.Length; i++) m.Mats[i] = S();
        int nf = I(), nr = I();
        m.Skins = new int[nf][];
        for (int i = 0; i < nf; i++) { m.Skins[i] = new int[nr]; for (int j = 0; j < nr; j++) m.Skins[i][j] = I(); }
        m.Parts = new (string, string[])[I()];
        for (int i = 0; i < m.Parts.Length; i++) { string n = S(); var ms = new string[I()]; for (int j = 0; j < ms.Length; j++) ms[j] = S(); m.Parts[i] = (n, ms); }
        int nv = I();
        m.V = new Vector3[nv]; m.N = new Vector3[nv]; m.U = new Vector2[nv]; m.B = new Vector3[nv]; m.W = new Vector3[nv];
        for (int i = 0; i < nv; i++) m.V[i] = V3();
        for (int i = 0; i < nv; i++) m.N[i] = V3();
        for (int i = 0; i < nv; i++) { float u = F(); m.U[i] = new Vector2(u, F()); }
        for (int i = 0; i < nv; i++) { m.B[i] = V3(); m.W[i] = V3(); }
        m.Meshes = new (int, int, int, int[])[I()];
        for (int i = 0; i < m.Meshes.Length; i++)
        {
            int p = I(), k = I(), mat = I(), n = I();
            var t = new int[n];
            // (Source's space is right-handed: its front faces are Unity's back ones till turned round)
            for (int j = 0; j < n; j += 3) { t[j] = I(); t[j + 2] = I(); t[j + 1] = I(); }
            m.Meshes[i] = (p, k, mat, t);
        }
        m.Attach = new (string, int, Matrix4x4)[I()];
        for (int i = 0; i < m.Attach.Length; i++) { string n = S(); int bone = I(); m.Attach[i] = (n, bone, M()); }
        m.Seqs = new GwSeqInfo[I()];
        for (int i = 0; i < m.Seqs.Length; i++)
        {
            var q = new GwSeqInfo { Name = S(), Act = S(), Flags = I(), Dur = F(), Fps = F(), Frames = I(), FadeIn = F(), FadeOut = F() };
            int n = I();
            for (int j = 0; j < n; j++) { float c = F(); int ev = I(); I(); string opt = S(); q.Events.Add((c, ev, opt, S())); }
            m.Seqs[i] = q;
        }
        m.Params = new (string, float, float)[I()];
        for (int i = 0; i < m.Params.Length; i++) { string n = S(); float lo = F(), hi = F(); F(); m.Params[i] = (n, lo, hi); }
        m.Lo = V3(); m.Hi = V3();
    }
    // (the main thread) its mesh and its materials made
    bool GwMdlReady(GwMdl m)
    {
        if (m == null || m.State != 1) return false;
        if (m.Mesh != null) return true;
        var mesh = new Mesh { name = m.Path, indexFormat = m.V.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = m.V;
        mesh.normals = m.N;
        mesh.uv = m.U;
        mesh.SetUVs(1, m.B);
        mesh.SetUVs(2, m.W);
        mesh.subMeshCount = Mathf.Max(1, m.Meshes.Length);
        for (int i = 0; i < m.Meshes.Length; i++) mesh.SetTriangles(m.Meshes[i].tris, i, false);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        mesh.UploadMeshData(true);
        m.Mesh = mesh;
        m.V = m.N = m.B = m.W = null; m.U = null;
        for (int i = 0; i < m.Meshes.Length; i++) m.Meshes[i].tris = null;
        m.Made = new GwMat[m.Mats.Length];
        for (int i = 0; i < m.Mats.Length; i++)
        {
            m.Made[i] = GwMaterialOf(m.Mats[i]);
            m.Made[i].Model = m.Made[i].Model || m.Made[i].Shader.Contains("vertexlit");
            GwMatAsk(m.Made[i]);
        }
        return true;
    }
    // a material's pictures asked for before they're drawn
    void GwMatAsk(GwMat m)
    {
        foreach (var t in new[] { m.Base, m.Bump, m.Detail, m.PhongExp, m.SelfMask }) if (t != null && !t.Error && t.Asked != null) GwAsk(t, Mathf.Clamp(t == m.Base ? m.Frame : 0, 0, t.Count - 1));
    }

    // ------------------------------------------------------------------ one standing somewhere
    // what plays on it and what's been done to it (an entity's, the view model's)
    sealed class GwRig
    {
        public GwMdl M;
        public int Seq = 0, From = -1;
        public float Cycle0, Rate = 1f, Hold = -1f;  // (Hold: a cycle set by hand, its rate 0)
        public float Start, FromCycle, FromFade, FromAt;
        public int Skin;
        public int[] Group;
        public readonly Dictionary<int, GwMat> Sub = new Dictionary<int, GwMat>(); // SetSubMaterial's
        public GwMat Over;                           // SetMaterial's
        public Vector3 Color = Vector3.one; public float Alpha = 1f;
        public float[] Pars;
        public Dictionary<int, GwBoneSet> Moved;     // ManipulateBone*'s
        public Dictionary<int, Matrix4x4> Put;       // SetBoneMatrix's (in the world, Source's space), this frame's
        public int PutFrame = -1;
        public Matrix4x4[] Pose;                     // its bones in the model's space, as last worked out
        public int PoseFrame = -1;
        public Matrix4x4 Root = Matrix4x4.identity;  // the model in the world (Source's space)
        public float[] Raw;
        public GwRig Merge; public int[] MergeTo; public GwMdl MergeM; // (EF_BONEMERGE: its bones where the other's of the same name are)
        public float EvLast = -1f, EvStart = -9f; public int EvFor = -1; public bool Began;    // (its sequence's events: how far they've been said)
        public float Now(float t)
        {
            var q = M != null && Seq >= 0 && Seq < M.Seqs.Length ? M.Seqs[Seq] : null;
            if (Hold >= 0f) return Hold;
            if (q == null || q.Dur <= 0f) return Cycle0;
            float c = Cycle0 + (t - Start) * Rate / q.Dur;
            return (q.Flags & 1) != 0 ? Mathf.Repeat(c, 1f) : Mathf.Clamp01(c);
        }
    }
    struct GwBoneSet { public Vector3 Pos, Scale; public Quaternion Turn; }

    void GwRigPlay(GwRig r, int seq, float t, bool fade = true)
    {
        if (r.M == null || seq < 0 || seq >= r.M.Seqs.Length) return;
        var q = r.M.Seqs[seq];
        // the last one fades out under it, unless this one snaps (Source's MaintainSequenceTransitions)
        if (fade && r.Seq >= 0 && r.Seq < r.M.Seqs.Length && (q.Flags & 2) == 0 && q.FadeIn > 0.01f && r.PoseFrame >= 0)
        { r.From = r.Seq; r.FromCycle = r.Now(t); r.FromFade = Mathf.Min(q.FadeIn, r.M.Seqs[r.Seq].FadeOut > 0f ? r.M.Seqs[r.Seq].FadeOut : q.FadeIn); r.FromAt = t; }
        else r.From = -1;
        r.Seq = seq; r.Cycle0 = 0f; r.Hold = -1f; r.Start = t; r.Rate = 1f; r.Began = true;
        r.PoseFrame = -1;
    }

    // its bones now: the sequence, then what the Lua did to them
    Matrix4x4[] GwRigPose(GwRig r)
    {
        var m = r.M;
        if (m == null || m.State != 1) return null;
        if (r.PoseFrame == Time.frameCount && r.Pose != null) return r.Pose;
        int nb = m.Bones.Length;
        if (r.Raw == null || r.Pose == null || r.Raw.Length != nb * 12 || r.Pose.Length != nb) { r.Raw = new float[nb * 12]; r.Pose = new Matrix4x4[nb]; }
        float t = Time.time, fade = 0f;
        if (r.From >= 0) { fade = 1f - (t - r.FromAt) / Mathf.Max(0.01f, r.FromFade); if (fade <= 0f) r.From = -1; }
        if (m.Seqs.Length == 0 || dvm_eval(m.Handle, Mathf.Clamp(r.Seq, 0, m.Seqs.Length - 1), r.Now(t), r.From, r.FromCycle, fade, r.Pars, r.Pars?.Length ?? 0, r.Raw, r.Raw.Length) != 0)
            for (int i = 0; i < nb; i++) { var k = m.ToBone[i].inverse; for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) r.Raw[i * 12 + y * 4 + x] = k[y, x]; }
        for (int i = 0; i < nb; i++)
        {
            int o = i * 12;
            var k = new Matrix4x4();
            k.m00 = r.Raw[o]; k.m01 = r.Raw[o + 1]; k.m02 = r.Raw[o + 2]; k.m03 = r.Raw[o + 3];
            k.m10 = r.Raw[o + 4]; k.m11 = r.Raw[o + 5]; k.m12 = r.Raw[o + 6]; k.m13 = r.Raw[o + 7];
            k.m20 = r.Raw[o + 8]; k.m21 = r.Raw[o + 9]; k.m22 = r.Raw[o + 10]; k.m23 = r.Raw[o + 11];
            k.m33 = 1f;
            r.Pose[i] = k;
        }
        if (r.Moved != null && r.Moved.Count > 0)
        {
            // (each moved in its own frame, what hangs from it with it; a scale is its own only)
            var was = (Matrix4x4[])r.Pose.Clone();
            for (int i = 0; i < nb; i++)
            {
                int p = m.Parent[i];
                if (p >= 0 && p < i) r.Pose[i] = GwNoScale(r.Pose[p]) * GwInv(was[p]) * was[i];
                if (r.Moved.TryGetValue(i, out var s)) r.Pose[i] = r.Pose[i] * Matrix4x4.TRS(s.Pos, s.Turn, Vector3.one);
            }
            foreach (var kv in r.Moved) if (kv.Key < nb && kv.Value.Scale != Vector3.one) r.Pose[kv.Key] = r.Pose[kv.Key] * Matrix4x4.Scale(kv.Value.Scale);
        }
        if (r.Merge?.M != null && r.Merge.M.State == 1 && r.Merge != r)
        {
            var on = GwRigPose(r.Merge);
            if (r.MergeTo == null || r.MergeM != r.Merge.M || r.MergeTo.Length != nb)
            {
                r.MergeM = r.Merge.M;
                r.MergeTo = new int[nb];
                for (int i = 0; i < nb; i++) r.MergeTo[i] = r.MergeM.BoneOf.TryGetValue(m.Bones[i], out int j) ? j : -1;
            }
            var was = (Matrix4x4[])r.Pose.Clone();
            for (int i = 0; i < nb; i++)
            {
                int p = m.Parent[i];
                if (r.MergeTo[i] >= 0) r.Pose[i] = on[r.MergeTo[i]];
                else if (p >= 0 && p < i) r.Pose[i] = r.Pose[p] * GwInv(was[p]) * was[i];
            }
        }
        if (r.Put != null && r.PutFrame == Time.frameCount)
        {
            var inv = r.Root.inverse;
            foreach (var kv in r.Put) if (kv.Key < nb) r.Pose[kv.Key] = inv * kv.Value;
        }
        r.PoseFrame = Time.frameCount;
        return r.Pose;
    }
    static Matrix4x4 GwInv(Matrix4x4 m) => m.inverse;
    static Matrix4x4 GwNoScale(Matrix4x4 m)
    {
        for (int c = 0; c < 3; c++) { Vector4 v = m.GetColumn(c); float l = ((Vector3)v).magnitude; if (l > 1e-6f && Mathf.Abs(l - 1f) > 1e-4f) m.SetColumn(c, v / l); }
        return m;
    }

    // Source's space to Unity's: (x, y, z) inches -> (-x, z, -y) metres
    static readonly Matrix4x4 kToUnity = new Matrix4x4(new Vector4(-kSrc, 0f, 0f, 0f), new Vector4(0f, 0f, -kSrc, 0f), new Vector4(0f, kSrc, 0f, 0f), new Vector4(0f, 0f, 0f, 1f));
    static Matrix4x4 GwRoot(Vector3 pos, Vector3 ang, float scale = 1f)
    {
        SrcAxes(ang, out Vector3 f, out Vector3 r, out Vector3 u);
        return new Matrix4x4(f * scale, -r * scale, u * scale, new Vector4(pos.x, pos.y, pos.z, 1f));
    }

    // a model to be drawn, as it is at this moment
    sealed class GwDrawn
    {
        public GwMdl M;
        public Mesh Mesh; public Material Look;     // (or a mesh with a look of its own: the hands)
        public Vector4[] Bones = new Vector4[kGwBones * 3];
        public int[] Group; public int Skin;
        public GwMat[] Subs; public GwMat Over;
        public Color Tint = Color.white;
        public GwState S;
        public bool Flip, Dark; public Vector3 DarkCol;
        public int Ent;
        public bool[] Hide;
        public GwHandSkin[] Hands;
    }
    readonly GwDrawn[] gwDrawnRing = new GwDrawn[160]; // (used again in turn: a frame or two of them are alive at once)
    int gwDrawnAt;
    GwDrawn GwDrawnNew() { gwDrawnAt = (gwDrawnAt + 1) % gwDrawnRing.Length; var d = gwDrawnRing[gwDrawnAt] ?? (gwDrawnRing[gwDrawnAt] = new GwDrawn()); d.M = null; d.Mesh = null; d.Look = null; d.Group = null; d.Skin = 0; d.Subs = null; d.Over = null; d.Tint = Color.white; d.Flip = d.Dark = false; d.Ent = 0; d.Hands = null; return d; }
    static void GwBoneRows(Vector4[] to, int i, Matrix4x4 m) { to[i * 3] = m.GetRow(0); to[i * 3 + 1] = m.GetRow(1); to[i * 3 + 2] = m.GetRow(2); }

    // a rig drawn now, into the hook that's running (Lua's DrawModel, the view model)
    bool GwDrawRig(GwRig r, Matrix4x4 root, int ent, bool flip = false)
    {
        if (gwp == null || r?.M == null || !GwMdlReady(r.M)) return false;
        if (r.Merge?.M != null) root = r.Merge.Root;
        r.Root = root;
        var pose = GwRigPose(r);
        if (pose == null) return false;
        var d = GwDrawnNew();
        d.M = r.M;
        var w = kToUnity * root;
        int nb = Mathf.Min(r.M.Bones.Length, kGwBones);
        for (int i = 0; i < nb; i++) GwBoneRows(d.Bones, i, w * pose[i] * r.M.ToBone[i]);
        d.Group = r.Group != null ? (int[])r.Group.Clone() : null;
        d.Skin = r.Skin;
        d.Over = gwrOverride ?? r.Over;
        if (r.Sub.Count > 0) { d.Subs = new GwMat[r.M.Mats.Length]; foreach (var kv in r.Sub) if (kv.Key >= 0 && kv.Key < d.Subs.Length) d.Subs[kv.Key] = kv.Value; }
        d.Tint = new Color(gwrModul.x * r.Color.x, gwrModul.y * r.Color.y, gwrModul.z * r.Color.z, gwrBlend * r.Alpha);
        d.Ent = ent;
        GwDrawnState(d, flip);
        gwp.Ops.Add(new GwOp { Do = GwDo.Model, Model = d, S = d.S });
        return true;
    }
    void GwDrawnState(GwDrawn d, bool flip)
    {
        var s = new GwState { Src = 1, SrcA = 1, DstA = 10, Mask = 15, StComp = 8, StRead = 255, StWrite = 255, ZWrite = true, ZTest = (byte)(gwrIgnoreZ ? 8 : 4), Cull = 2 };
        GwOverrides(ref s, false);
        d.S = s;
        d.Flip = flip;
        d.Dark = gwrDark; d.DarkCol = gwrDarkCol;
    }

    static readonly int kGwB = Shader.PropertyToID("_GwB"), kGwEyeId = Shader.PropertyToID("_GwEye"), kGwPhong = Shader.PropertyToID("_GwPhong"), kGwFres = Shader.PropertyToID("_GwFres"), kGwPhTint = Shader.PropertyToID("_GwPhTint"), kGwRim = Shader.PropertyToID("_GwRim"),
        kGwSelf = Shader.PropertyToID("_GwSelf"), kGwDet = Shader.PropertyToID("_GwDet"), kGwEnv = Shader.PropertyToID("_GwEnv"), kGwHas = Shader.PropertyToID("_GwHas"), kGwDetail = Shader.PropertyToID("_GwDetail"), kGwPhongTex = Shader.PropertyToID("_GwPhongTex"),
        kGwSelfTex = Shader.PropertyToID("_GwSelfTex"), kGwSunDir = Shader.PropertyToID("_GwSunDir"), kGwSunCol = Shader.PropertyToID("_GwSunCol"), kGwUpId = Shader.PropertyToID("_GwUp"), kGwMid = Shader.PropertyToID("_GwMid"), kGwDown = Shader.PropertyToID("_GwDown"),
        kGwPtPos = Shader.PropertyToID("_GwPtPos"), kGwPtCol = Shader.PropertyToID("_GwPtCol");
    readonly Vector4[] gwPtPos = new Vector4[4], gwPtCol = new Vector4[4];

    void GwLightsInto(MaterialPropertyBlock b, GwDrawn d)
    {
        b.SetVector(kGwEyeId, cam.transform.position);
        b.SetVector(kGwSunDir, gwLightDir);
        b.SetVector(kGwSunCol, d.Dark ? Vector3.zero : gwLightCol);
        b.SetVector(kGwUpId, d.Dark ? d.DarkCol : gwAmbUp); b.SetVector(kGwMid, d.Dark ? d.DarkCol : gwAmbMid); b.SetVector(kGwDown, d.Dark ? d.DarkCol : gwAmbDown);
        for (int i = 0; i < 4; i++) { gwPtPos[i] = Vector4.zero; gwPtCol[i] = Vector4.zero; }
        int k = 0;
        foreach (var l in gwLamps) { if (k >= 3) break; gwPtPos[k] = new Vector4(l.At.x, l.At.y, l.At.z, 1f / Mathf.Max(0.05f, l.Range)); gwPtCol[k++] = l.Col; }
        if (Time.time - gwFlashAt < 0.06f) { gwPtPos[k] = new Vector4(gwFlashPos.x, gwFlashPos.y, gwFlashPos.z, 1f / 1.6f); gwPtCol[k] = new Vector4(2.6f, 1.7f, 0.8f) * (1f - (Time.time - gwFlashAt) / 0.06f); }
        b.SetVectorArray(kGwPtPos, gwPtPos); b.SetVectorArray(kGwPtCol, gwPtCol);
    }
    float gwFlashAt = -9f; Vector3 gwFlashPos; // (the last muzzle flash: it lights the gun and the hands)

    void GwModelRecord(CommandBuffer cb, GwDrawn d, bool depthOnly)
    {
        if (d == null) return;
        gwBlock.Clear();
        gwBlock.SetVectorArray(kGwB, d.Bones);
        if (!depthOnly) GwLightsInto(gwBlock, d);
        if (d.Hands != null) { GwHandsRecord(cb, d, depthOnly); return; }
        var m = d.M;
        // solid ones first, then what's seen through
        for (int turn = 0; turn < (depthOnly ? 1 : 2); turn++)
            for (int i = 0; i < m.Meshes.Length; i++)
            {
                var (part, model, matRef, _) = m.Meshes[i];
                int pick = d.Group != null && part < d.Group.Length ? d.Group[part] : 0;
                if (model != pick) continue;
                var skin = m.Skins[Mathf.Clamp(d.Skin, 0, m.Skins.Length - 1)];
                int mi = matRef < skin.Length ? skin[matRef] : matRef;
                var mat = d.Over ?? (d.Subs != null && mi < d.Subs.Length ? d.Subs[mi] : null) ?? (mi < m.Made.Length ? m.Made[mi] : GwPlain());
                if (mat.NoDraw) continue;
                if (turn == 0 && mat.Proxies.Count > 0) GwProxies(mat, d.Ent);
                bool see = mat.Additive || mat.Translucent || mat.Alpha < 0.999f || d.Tint.a < 0.999f;
                if (see != (turn == 1)) continue;
                GwMeshDraw(cb, m.Mesh, i, mat, d, see, depthOnly);
            }
    }
    void GwMeshDraw(CommandBuffer cb, Mesh mesh, int sub, GwMat mat, GwDrawn d, bool see, bool depthOnly)
    {
        var s = d.S;
        if (see && !gwOverBlend(d)) { s.Src = (byte)(mat.Additive && !mat.Translucent && mat.Alpha > 0.999f && d.Tint.a > 0.999f ? 1 : 5); s.Dst = (byte)(mat.Additive ? 1 : 10); s.ZWrite = false; }
        s.Cull = (byte)(mat.NoCull ? 0 : d.Flip ? 1 : 2);
        if (mat.IgnoreZ) s.ZTest = 8;
        Texture t = mat.Base == null ? Texture2D.whiteTexture : mat.Base.Error ? Texture2D.whiteTexture : GwPicture(mat.Base, mat.Frame);
        if (t == null) { if (see) return; t = gwGrey != null ? gwGrey : gwGrey = GwSolid(new Color32(70, 70, 74, 255)); } // (still being read: plain for a moment)
        var um = GwStateMat(s, true);
        if (um == null) return;
        var b = gwBlock;
        b.SetTexture(kGwBase, t);
        b.SetVector(kGwUvX, mat.UvX); b.SetVector(kGwUvY, mat.UvY);
        bool lit = mat.Shader.Contains("lit") && !mat.Shader.StartsWith("unlit") && !(mat.Additive && !mat.Phong);
        b.SetVector(kGwUse, new Vector4(lit ? 1f : 0f, mat.AlphaTest ? mat.AlphaRef : -1f, mat.Translucent || mat.AlphaTest || mat.Additive ? 1f : 0f, mat.HalfLambert ? 1f : 0f));
        if (depthOnly) { cb.DrawMesh(mesh, Matrix4x4.identity, um, sub, 1, b); return; }
        b.SetVector(kGwTint, new Vector4(mat.Tint.x * d.Tint.r, mat.Tint.y * d.Tint.g, mat.Tint.z * d.Tint.b, mat.Alpha * d.Tint.a));
        var bump = mat.Bump != null && !mat.Bump.Error ? GwPicture(mat.Bump, 0) : null;
        b.SetVector(kGwHas, new Vector4(bump != null ? 1f : 0f, 0f, 0f, 0f));
        if (bump != null) b.SetTexture(kGwBumpId, bump);
        var pe = mat.PhongExp != null && !mat.PhongExp.Error ? GwPicture(mat.PhongExp, 0) : null;
        if (pe != null) b.SetTexture(kGwPhongTex, pe);
        b.SetVector(kGwPhong, new Vector4(mat.PhongBoost, mat.PhongExpo, mat.Phong ? 1f : 0f, pe != null ? 1f : 0f));
        b.SetVector(kGwFres, mat.PhongFresnel); b.SetVector(kGwPhTint, mat.PhongTint);
        b.SetVector(kGwRim, new Vector4(mat.RimBoost, mat.RimExpo, mat.Rim ? 1f : 0f, mat.AlbedoTint ? 1f : 0f));
        var sm = mat.SelfMask != null && !mat.SelfMask.Error ? GwPicture(mat.SelfMask, 0) : null;
        if (sm != null) b.SetTexture(kGwSelfTex, sm);
        b.SetVector(kGwSelf, new Vector4(mat.SelfTint.x, mat.SelfTint.y, mat.SelfTint.z, mat.SelfIllum ? (sm != null ? 2f : 1f) : 0f));
        var det = mat.Detail != null ? GwPicture(mat.Detail, mat.DetailFrame) : null;
        if (det != null) b.SetTexture(kGwDetail, det);
        b.SetVector(kGwDet, new Vector4(mat.DetailScale, mat.DetailBlend, mat.DetailMode, det != null ? 1f : 0f));
        b.SetVector(kGwEnv, new Vector4(mat.EnvTint.x, mat.EnvTint.y, mat.EnvTint.z, mat.EnvMuch > 0f ? (mat.EnvBaseAlpha ? 2f : 1f) : 0f));
        cb.DrawMesh(mesh, Matrix4x4.identity, um, sub, 0, b);
    }
    static bool gwOverBlend(GwDrawn d) => d.S.Src != 1 || d.S.Dst != 0;
    Texture2D gwGrey;
    static Texture2D GwSolid(Color32 c) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.SetPixels32(new[] { c, c, c, c }); t.Apply(); return t; }

    // ------------------------------------------------------------------ entities' models
    readonly Dictionary<int, GwRig> gwRigs = new Dictionary<int, GwRig>();
    GwRig GwRigOf(int id, bool make = false)
    {
        if (id == gwWeaponEnt && gwWeaponEnt >= 0) { } // (a weapon's own model is its world model)
        if (gwRigs.TryGetValue(id, out var r)) { if (r.M != null && r.M.State == 1 && r.Group == null) r.Group = new int[r.M.Parts.Length]; return r; }
        if (!make) return null;
        gwRigs[id] = r = new GwRig { Start = Time.time };
        return r;
    }
    static GVec Sv(Vector3 v) => new GVec(v.x, v.y, v.z);
    static Vector3 Uv(GVec v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    static Vector3 Ua(GAng a) => new Vector3((float)a.P, (float)a.Y, (float)a.R);
    static GMat GwGmat(Matrix4x4 m) => new GMat(new double[] { m.m00, m.m01, m.m02, m.m03, m.m10, m.m11, m.m12, m.m13, m.m20, m.m21, m.m22, m.m23, 0, 0, 0, 1 });
    static Matrix4x4 GwUmat(GMat g)
    {
        var m = Matrix4x4.identity;
        for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) m[i, j] = (float)g.M[i * 4 + j];
        return m;
    }

    void GwModelsHost(GmodLua L)
    {
        DynValue Nil = DynValue.Nil;
        DynValue N(double d) => DynValue.NewNumber(d);
        GwRig R(CallbackArguments a, bool make = false) => OnMain ? GwRigOf((int)D(a[0], -1), make) : null;
        GwMdl Mm(GwRig r) => r?.M != null && r.M.State == 1 ? r.M : null;
        // an entity's model: (id, path, now: waited for)
        L.Def("rig_model", a =>
        {
            var r = R(a, true);
            if (r == null) return Nil;
            string p = a[1].CastToString();
            var m = GwMdlOf(p, a[2].CastToBool());
            if (r.M == m) return Nil;
            r.M = m; r.Seq = 0; r.From = -1; r.Group = null; r.Pose = null; r.PoseFrame = -1; r.Start = Time.time; r.Cycle0 = 0f; r.Hold = -1f; r.Moved = null; r.Sub.Clear();
            return Nil;
        });
        L.Def("rig_free", a => { if (OnMain) gwRigs.Remove((int)D(a[0], -1)); return Nil; });
        L.Def("rig_ready", a => DynValue.NewBoolean(Mm(R(a)) != null));
        L.Def("rig_seqs", a =>
        {
            var m = Mm(R(a));
            if (m == null) return Nil;
            var sb = new StringBuilder();
            foreach (var q in m.Seqs) sb.Append(q.Name).Append('|').Append(q.Act).Append('|').Append(q.Dur.ToString("0.#####", kInv)).Append('|').Append(q.Flags).Append('|').Append(q.Fps.ToString("0.###", kInv)).Append('\n');
            return DynValue.NewString(sb.ToString());
        });
        L.Def("rig_play", a => { var r = R(a); if (Mm(r) != null) GwRigPlay(r, (int)D(a[1]), Time.time, !a[2].CastToBool()); return Nil; });
        L.Def("rig_cycle", a =>
        {
            var r = R(a);
            if (Mm(r) == null) return N(0);
            if (a[1].Type == DataType.Number) { float c = (float)a[1].Number; if (r.Rate == 0f) r.Hold = Mathf.Clamp(c, 0f, 1f); else { r.Hold = -1f; r.Cycle0 = c; r.Start = Time.time; } r.PoseFrame = -1; }
            return N(r.Now(Time.time));
        });
        L.Def("rig_rate", a =>
        {
            var r = R(a);
            if (Mm(r) == null) return Nil;
            float k = (float)D(a[1], 1), c = r.Now(Time.time);
            r.Cycle0 = c; r.Start = Time.time; r.Rate = k; r.Hold = k == 0f ? c : -1f;
            return Nil;
        });
        L.Def("rig_seq", a => { var r = R(a); return N(r?.Seq ?? 0); });
        L.Def("rig_param", a =>
        {
            var r = R(a); var m = Mm(r);
            if (m == null) return Nil;
            string n = a[1].CastToString();
            for (int i = 0; i < m.Params.Length; i++)
                if (string.Equals(m.Params[i].name, n, StringComparison.OrdinalIgnoreCase))
                {
                    if (r.Pars == null) { r.Pars = new float[m.Params.Length]; for (int j = 0; j < r.Pars.Length; j++) r.Pars[j] = Mathf.InverseLerp(m.Params[j].lo, m.Params[j].hi, 0f); }
                    if (a[2].Type == DataType.Number) { r.Pars[i] = Mathf.InverseLerp(m.Params[i].lo, m.Params[i].hi, (float)a[2].Number); r.PoseFrame = -1; }
                    return N(r.Pars[i]);
                }
            return Nil;
        });
        // body groups, skins, colours, materials
        L.Def("rig_groups", a => { var m = Mm(R(a)); if (m == null) return Nil; var t = new Table(L.Lua); for (int i = 0; i < m.Parts.Length; i++) { var g = new Table(L.Lua); g["id"] = i; g["name"] = m.Parts[i].name; g["num"] = m.Parts[i].models.Length; var s = new Table(L.Lua); for (int j = 0; j < m.Parts[i].models.Length; j++) s[j] = m.Parts[i].models[j]; g["submodels"] = s; t[i + 1] = g; } return DynValue.NewTable(t); });
        L.Def("rig_group", a =>
        {
            var r = R(a); var m = Mm(r); int i = (int)D(a[1], -1);
            if (m == null || i < 0 || i >= m.Parts.Length) return N(0);
            if (r.Group == null) r.Group = new int[m.Parts.Length];
            if (a[2].Type == DataType.Number) { int v = (int)a[2].Number; r.Group[i] = v >= 0 && v < m.Parts[i].models.Length ? v : 0; }
            return N(r.Group[i]);
        });
        L.Def("rig_skin", a => { var r = R(a, true); if (r != null) r.Skin = (int)D(a[1]); return Nil; });
        L.Def("rig_skins", a => { var m = Mm(R(a)); return N(m?.Skins.Length ?? 1); });
        L.Def("rig_mats", a => { var m = Mm(R(a)); var t = new Table(L.Lua); if (m == null && (int)D(a[0], -1) == gwVmEnt && gwVmEnt >= 0) t[1] = "own"; if (m != null) for (int i = 0; i < m.Mats.Length; i++) t[i + 1] = m.Mats[i]; return DynValue.NewTable(t); });
        L.Def("rig_mat", a => { var r = R(a, true); if (r != null) { string n = a[1].CastToString(); r.Over = string.IsNullOrEmpty(n) ? null : GwMaterialOf(n); if (r.Over != null) GwMatAsk(r.Over); } return Nil; });
        L.Def("rig_submat", a =>
        {
            var r = R(a, true);
            if (r == null) return Nil;
            if (a[1].Type != DataType.Number) { r.Sub.Clear(); return Nil; }
            string n = a[2].CastToString();
            if (string.IsNullOrEmpty(n)) r.Sub.Remove((int)a[1].Number); else { var m = GwMaterialOf(n); m.Model = true; GwMatAsk(m); r.Sub[(int)a[1].Number] = m; }
            return Nil;
        });
        L.Def("rig_color", a => { var r = R(a, true); if (r != null) { r.Color = new Vector3(Mathf.GammaToLinearSpace((float)D(a[1], 255) / 255f), Mathf.GammaToLinearSpace((float)D(a[2], 255) / 255f), Mathf.GammaToLinearSpace((float)D(a[3], 255) / 255f)); r.Alpha = (float)D(a[4], 255) / 255f; } return Nil; });
        // drawn now: (id, pos, ang, scale, a matrix over it)
        L.Def("rig_draw", a =>
        {
            var r = R(a);
            GVec p = GmodMath.Vec(a[1]); var an = GmodMath.Ang(a[2]);
            if (Mm(r) == null || gwp == null || p == null || an == null) return DynValue.False;
            var root = GwRoot(Uv(p), Ua(an), (float)D(a[3], 1));
            var m = GmodMath.Mat(a[4]);
            if (m != null) root = root * GwUmat(m);
            if (gwrM != null) root = GwUmat(new GMat(gwrM)) * root;
            return DynValue.NewBoolean(GwDrawRig(r, root, (int)D(a[0])));
        });
        L.Def("rig_merge", a => { var r = R(a); if (r != null) { var on = GwRigOf((int)D(a[1], -1)); if (r.Merge != on) { r.Merge = on; r.MergeTo = null; r.PoseFrame = -1; } } return Nil; });
        // a model asked for before it's needed
        L.Def("mdl_ask", a => { GwMdlOf(a[0].CastToString()); return Nil; });
        L.Def("rig_place", a => { var r = R(a); GVec p = GmodMath.Vec(a[1]); var an = GmodMath.Ang(a[2]); if (r != null && p != null && an != null) { var root = GwRoot(Uv(p), Ua(an), (float)D(a[3], 1)); if (root != r.Root) { r.Root = root; } } return Nil; });
        // bones
        L.Def("rig_bonen", a => N(Mm(R(a))?.Bones.Length ?? 0));
        L.Def("rig_bone", a => { var m = Mm(R(a)); return m != null && m.BoneOf.TryGetValue(a[1].CastToString() ?? "", out int i) ? N(i) : Nil; });
        L.Def("rig_bonename", a => { var m = Mm(R(a)); int i = (int)D(a[1], -1); return m != null && i >= 0 && i < m.Bones.Length ? DynValue.NewString(m.Bones[i]) : Nil; });
        L.Def("rig_boneparent", a => { var m = Mm(R(a)); int i = (int)D(a[1], -1); return N(m != null && i >= 0 && i < m.Bones.Length ? m.Parent[i] : -1); });
        L.Def("rig_bonemat", a =>
        {
            var r = R(a); var pose = Mm(r) != null ? GwRigPose(r) : null; int i = (int)D(a[1], -1);
            return pose == null || i < 0 || i >= pose.Length ? Nil : GmodMath.M(GwGmat(r.Root * pose[i]));
        });
        L.Def("rig_boneput", a =>
        {
            var r = R(a); var m = GmodMath.Mat(a[2]); int i = (int)D(a[1], -1);
            if (Mm(r) == null || m == null || i < 0 || i >= r.M.Bones.Length) return Nil;
            var pose = GwRigPose(r);
            if (r.Put == null) r.Put = new Dictionary<int, Matrix4x4>();
            if (r.PutFrame != Time.frameCount) { r.Put.Clear(); r.PutFrame = Time.frameCount; }
            r.Put[i] = GwUmat(m);
            pose[i] = r.Root.inverse * r.Put[i];
            return Nil;
        });
        L.Def("rig_bonemove", a => // (id, bone, pos, ang, scale)
        {
            var r = R(a, true); int i = (int)D(a[1], -1);
            if (r == null || i < 0) return Nil;
            if (r.Moved == null) r.Moved = new Dictionary<int, GwBoneSet>();
            if (!r.Moved.TryGetValue(i, out var s)) s = new GwBoneSet { Scale = Vector3.one, Turn = Quaternion.identity };
            GVec p = GmodMath.Vec(a[2]), k = GmodMath.Vec(a[4]); var an = GmodMath.Ang(a[3]);
            if (p != null) s.Pos = Uv(p);
            if (k != null) s.Scale = Uv(k);
            if (an != null) { SrcAxes(Ua(an), out Vector3 f, out Vector3 rr, out Vector3 u); s.Turn = GwQuat(f, -rr, u); }
            r.Moved[i] = s;
            r.PoseFrame = -1;
            return Nil;
        });
        // attachments: (id, name or number) -> a matrix in the world
        L.Def("rig_attachn", a => { var m = Mm(R(a)); if (m == null) return N(0); if (a[1].Type == DataType.String) { for (int i = 0; i < m.Attach.Length; i++) if (string.Equals(m.Attach[i].name, a[1].String, StringComparison.OrdinalIgnoreCase)) return N(i + 1); return N(0); } return N(m.Attach.Length); });
        L.Def("rig_attachname", a => { var m = Mm(R(a)); int i = (int)D(a[1]) - 1; return m != null && i >= 0 && i < m.Attach.Length ? DynValue.NewString(m.Attach[i].name) : Nil; });
        L.Def("rig_attach", a => { var r = R(a); if (gwVmEnt >= 0 && (int)D(a[0], -1) == gwVmEnt && Mm(r) == null) return gwOwnGun != null ? GmodMath.M(GwGmat(gwOwnAtSrc)) : Nil; return GwAttach(r, (int)D(a[1], 1) - 1, out var m) ? GmodMath.M(GwGmat(m)) : Nil; });
        L.Def("rig_bounds", a => { var m = Mm(R(a)); return m == null ? Nil : DynValue.NewTuple(GmodMath.V(Sv(m.Lo)), GmodMath.V(Sv(m.Hi))); });
    }
    bool GwAttach(GwRig r, int i, out Matrix4x4 at)
    {
        at = Matrix4x4.identity;
        if (r?.M == null || r.M.State != 1 || i < 0 || i >= r.M.Attach.Length) return false;
        var pose = GwRigPose(r);
        var (_, bone, local) = r.M.Attach[i];
        at = r.Root * (bone >= 0 && bone < pose.Length ? pose[bone] : Matrix4x4.identity) * local;
        return true;
    }
    // a turn by its three axes (any right-handed space: the numbers are Source's)
    static Quaternion GwQuat(Vector3 x, Vector3 y, Vector3 z)
    {
        float t = x.x + y.y + z.z;
        Quaternion q;
        if (t > 0f) { float s = Mathf.Sqrt(t + 1f) * 2f; q = new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, 0.25f * s); }
        else if (x.x > y.y && x.x > z.z) { float s = Mathf.Sqrt(1f + x.x - y.y - z.z) * 2f; q = new Quaternion(0.25f * s, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
        else if (y.y > z.z) { float s = Mathf.Sqrt(1f + y.y - x.x - z.z) * 2f; q = new Quaternion((y.x + x.y) / s, 0.25f * s, (z.y + y.z) / s, (z.x - x.z) / s); }
        else { float s = Mathf.Sqrt(1f + z.z - x.x - y.y) * 2f; q = new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, 0.25f * s, (x.y - y.x) / s); }
        return q.normalized;
    }
}
