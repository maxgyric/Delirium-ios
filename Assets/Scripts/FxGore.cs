// Bodies that show what the bullets did, the way Dummy Lab does it (read from the user's own copy: its ALabBlood,
// ULabFlesh, ULabDismemberment work in each body's bind pose; made again here from scratch, nothing of it copied):
//  - every point of him is known by where it is in his bind pose (each mesh gets those places as its fourth texture
//    coordinates), so what's done to him stays put however his limbs bend;
//  - a bullet cuts a tube from where it went in to where it came out (or stopped inside): his skin and clothes cut
//    there (Delirium/Gore), the exit wider for a big gun, torn; inside, dark flesh;
//  - blood is painted on him in a volume over his bind pose: round each hole, a spray round an exit, the stain that
//    spreads while it bleeds, and runners: drops of it that run down him the way the ground is from where he is
//    (along his parts, over from one onto the next), leaving a trail, dripping off his underside;
//  - bruises where he's punched; pale as he loses blood.
// Made for a man the first time he's hit; his materials become Delirium/Gore copies of his own.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    const int kGoreHoles = 40; // (as many as Delirium/Gore draws)

    class Gore
    {
        public Man M;
        public Mannequin Body;
        public Renderer Skin;       // his skin's mesh (closed: its back faces are inside him)
        public bool Failed;
        public Dictionary<Transform, Matrix4x4> BoneToRef = new Dictionary<Transform, Matrix4x4>(); // a bone's own space -> the bind pose's
        public Vector3 Min;
        public float Vox;
        public int Nx, Ny, Nz, Stride;
        public byte[] Vol;          // blood (0), bruise (1) a voxel
        public Texture3D Tex;
        public bool Dirty, Props;
        public float UploadAt;
        public readonly Vector4[] HoleA = new Vector4[kGoreHoles], HoleB = new Vector4[kGoreHoles];
        // each hole's mouths on his skin, held by its bone (for where they are in the world now): in, out, their
        // widths (0: it didn't come out)
        public readonly Transform[] HoleBone = new Transform[kGoreHoles];
        public readonly Vector3[] HoleIn = new Vector3[kGoreHoles], HoleOut = new Vector3[kGoreHoles];
        public readonly Vector2[] HoleR = new Vector2[kGoreHoles];
        public readonly Vector4[] HoleWA = new Vector4[kGoreHoles], HoleWB = new Vector4[kGoreHoles];
        public int Holes, HoleNext;
        public readonly List<Renderer> Rends = new List<Renderer>();
        public readonly List<Mesh> Meshes = new List<Mesh>();
        public MaterialPropertyBlock Mpb;
        public float Lost;          // how pale (0..1)
        public float Bled, Dry;     // when he last bled; how dry the blood on him is
        public readonly List<Runner> Runs = new List<Runner>();
    }

    class Runner
    {
        public int Part;
        public Transform Bone;
        public Vector3 Local;
        public float Vol, Age, Seed;
        public Vector3 Was; // (bind pose) where its trail has got to
        public bool HasWas;
    }

    readonly Dictionary<Man, Gore> gores = new Dictionary<Man, Gore>();
    static Shader goreShader;
    readonly Dictionary<Material, Material> goreMats = new Dictionary<Material, Material>();
    int GoreHoleCap => OnQuest ? 16 : kGoreHoles;

    // ------------------------------------------------------------------ made for him
    Gore GoreOf(Man m)
    {
        if (m?.Body == null) return null;
        if (gores.TryGetValue(m, out var g))
        {
            if (g.Body == m.Body) return g.Failed ? null : g;
            GoreForget(m);
        }
        g = new Gore { M = m, Body = m.Body };
        gores[m] = g;
        try { GoreMake(g); }
        catch (Exception e) { Debug.LogWarning("[Gore] " + m.Body.name + ": " + e.Message); g.Failed = true; }
        return g.Failed ? null : g;
    }

    void GoreMake(Gore g)
    {
        if (goreShader == null) goreShader = Shader.Find("Delirium/Gore");
        if (goreShader == null || !goreShader.isSupported) { g.Failed = true; Debug.LogWarning("[Gore] no Delirium/Gore shader"); return; }
        var body = g.M.Body;
        Transform hips = body.Hips;
        var smrs = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        // the mesh most of him is (its bind poses tie every bone to the bind pose)
        SkinnedMeshRenderer main = null;
        int mainHips = -1;
        foreach (var s in smrs)
        {
            if (s.sharedMesh == null || !s.sharedMesh.isReadable) continue;
            int h = Array.IndexOf(s.bones, hips);
            if (h < 0) continue;
            if (main == null || s.sharedMesh.vertexCount > main.sharedMesh.vertexCount) { main = s; mainHips = h; }
        }
        if (main == null) { g.Failed = true; Debug.LogWarning("[Gore] " + body.name + ": no readable skinned mesh bound to his hips"); return; }
        g.Skin = main;
        var bpMain = main.sharedMesh.bindposes;
        // metres, whatever his hips are scaled by (a model in centimetres)
        var S = Matrix4x4.Scale(hips.lossyScale);
        for (int i = 0; i < main.bones.Length && i < bpMain.Length; i++)
            if (main.bones[i] != null && !g.BoneToRef.ContainsKey(main.bones[i]))
                g.BoneToRef[main.bones[i]] = S * bpMain[mainHips] * bpMain[i].inverse;

        // every mesh of his: its vertices' bind pose places as their fourth texture coordinates
        var all = new List<Vector3>();
        foreach (var s in smrs)
        {
            var src = s.sharedMesh;
            if (src == null || !src.isReadable) continue;
            var bp = src.bindposes;
            int k = -1;
            for (int i = 0; i < s.bones.Length && i < bp.Length; i++)
                if (s.bones[i] != null && g.BoneToRef.ContainsKey(s.bones[i])) { k = i; if (s.bones[i] == hips) break; }
            if (k < 0) continue;
            var toRef = g.BoneToRef[s.bones[k]] * bp[k];
            if (!GoreMaterials(s)) continue;
            s.sharedMesh = GoreMesh(g, src, toRef, all);
            g.Rends.Add(s);
        }
        // rigid meshes on his bones (a hat, glasses)
        foreach (var mr in body.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Transform b = mr.transform.parent;
            while (b != null && !g.BoneToRef.ContainsKey(b)) b = b.parent;
            if (b == null) continue;
            var toRef = g.BoneToRef[b] * b.worldToLocalMatrix * mr.transform.localToWorldMatrix;
            if (!GoreMaterials(mr)) continue;
            mf.sharedMesh = GoreMesh(g, mf.sharedMesh, toRef, all);
            g.Rends.Add(mr);
        }
        if (g.Rends.Count == 0 || all.Count == 0) { g.Failed = true; return; }

        // the volume round his bind pose: 1.8 cm a voxel (Dummy Lab's body grid is 1.5: this one goes up to the GPU
        // whole each time, a phone's), at most 112 a side
        Vector3 lo = all[0], hi = all[0];
        foreach (var p in all) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        lo -= Vector3.one * 0.04f;
        hi += Vector3.one * 0.04f;
        Vector3 size = hi - lo;
        float vox = Mathf.Max(0.018f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)) / 112f);
        g.Min = lo;
        g.Vox = vox;
        g.Nx = Mathf.Clamp(Mathf.CeilToInt(size.x / vox), 2, 112);
        g.Ny = Mathf.Clamp(Mathf.CeilToInt(size.y / vox), 2, 112);
        g.Nz = Mathf.Clamp(Mathf.CeilToInt(size.z / vox), 2, 112);
        var fmt = SystemInfo.SupportsTextureFormat(TextureFormat.RG16) ? TextureFormat.RG16 : TextureFormat.RGBA32;
        g.Stride = fmt == TextureFormat.RG16 ? 2 : 4;
        g.Vol = new byte[g.Nx * g.Ny * g.Nz * g.Stride];
        g.Tex = new Texture3D(g.Nx, g.Ny, g.Nz, fmt, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Gore " + body.name };
        g.Tex.SetPixelData(g.Vol, 0);
        g.Tex.Apply(false);
        g.Mpb = new MaterialPropertyBlock();
        g.Props = true;
        Debug.Log($"[Gore] {body.name}: {g.Rends.Count} meshes, {all.Count} vertices, blood volume {g.Nx}x{g.Ny}x{g.Nz} at {vox * 100f:F1} cm");
    }

    // A copy of the mesh with its vertices' bind pose places (his, in metres) as the fourth texture coordinates
    Mesh GoreMesh(Gore g, Mesh src, Matrix4x4 toRef, List<Vector3> all)
    {
        var copy = Instantiate(src);
        copy.name = src.name + " (gore)";
        var v = src.vertices;
        var refs = new List<Vector3>(v.Length);
        for (int i = 0; i < v.Length; i++) refs.Add(toRef.MultiplyPoint3x4(v[i]));
        copy.SetUVs(3, refs);
        all.AddRange(refs);
        g.Meshes.Add(copy);
        return copy;
    }

    // His materials as Delirium/Gore ones (their texture, colour, cut-outs, toon light); see-through ones (hair
    // blended in) kept as they are. False: none of them could be.
    bool GoreMaterials(Renderer r)
    {
        var mats = r.sharedMaterials;
        bool any = false;
        for (int i = 0; i < mats.Length; i++)
        {
            var src = mats[i];
            if (src == null || src.renderQueue >= 3000) continue;
            if (!goreMats.TryGetValue(src, out var gm) || gm == null)
            {
                gm = new Material(goreShader) { name = src.name + " (gore)" };
                Texture tex = src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
                gm.SetTexture("_MainTex", tex);
                if (src.HasProperty("_MainTex")) { gm.SetTextureScale("_MainTex", src.GetTextureScale("_MainTex")); gm.SetTextureOffset("_MainTex", src.GetTextureOffset("_MainTex")); }
                gm.SetColor("_Color", src.HasProperty("_Color") ? src.GetColor("_Color") : src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                // cut-outs only where the material cut them (an opaque one's _Cutoff means nothing)
                bool cut = src.renderQueue >= 2450 && src.HasProperty("_Cutoff");
                gm.SetFloat("_Cutoff", cut ? src.GetFloat("_Cutoff") : 0f);
                bool toon = src.shader != null && src.shader.name.Contains("Toon");
                gm.SetFloat("_Toon", toon ? 1f : 0f);
                if (src.HasProperty("_ShadowLevel")) gm.SetFloat("_ShadowLevel", src.GetFloat("_ShadowLevel"));
                if (src.HasProperty("_EmissionColor")) gm.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
                if (src.HasProperty("_EmissionMap")) gm.SetTexture("_EmissionMap", src.GetTexture("_EmissionMap"));
                if (src.HasProperty("_EmissionBase")) gm.SetFloat("_EmissionBase", src.GetFloat("_EmissionBase"));
                gm.SetFloat("_Sheen", src.HasProperty("_Sheen") ? src.GetFloat("_Sheen") : 0f);
                gm.SetFloat("_OrigCull", src.HasProperty("_Cull") ? src.GetFloat("_Cull") : 2f);
                goreMats[src] = gm;
            }
            mats[i] = gm;
            any = true;
        }
        if (any) r.sharedMaterials = mats;
        return any;
    }

    // A point of his in the world, held by `bone` (or the nearest bone above it the body knows): where it is in his
    // bind pose
    static bool GoreRef(Gore g, Transform bone, Vector3 world, out Vector3 r)
    {
        r = default;
        Transform b = bone;
        while (b != null && !g.BoneToRef.ContainsKey(b)) b = b.parent;
        if (b == null) return false;
        r = g.BoneToRef[b].MultiplyPoint3x4(b.InverseTransformPoint(world));
        return true;
    }

    // ------------------------------------------------------------------ what's done to him
    // A bullet into him at `at` (on `bone`'s part, its surface's outward way `normal`), going `dir`; out at `exit`
    // (where its line leaves that part). Its hole, the blood round it.
    void GoreShot(Man m, Transform bone, Vector3 at, Vector3 exit, Vector3 dir, Gun gun, float partRadius, bool pellet)
    {
        var g = GoreOf(m);
        if (g == null || bone == null) return;
        dir = dir.normalized;
        float dmg = gun != null ? gun.Damage : 25f;
        bool head = bone == m.Body.Bone("Head");
        // its width going in, coming out (radius, m): bigger than life, to be seen
        float rin = pellet ? 0.0045f : Mathf.Lerp(0.005f, 0.008f, Mathf.InverseLerp(15f, 150f, dmg));
        float rout = pellet ? 0.006f : dmg >= 120f ? 0.04f : dmg >= 45f ? 0.022f : dmg >= 30f ? 0.016f : 0.01f;
        if (head && dmg >= 45f && !pellet) rout *= 1.5f;
        // through him, or stopped inside: a small gun stops in the trunk, a pellet in anything but a thin limb
        bool through = pellet ? partRadius < 0.06f : dmg >= 25f || partRadius < 0.075f;
        if (!GoreRef(g, bone, at, out Vector3 a) || !GoreRef(g, bone, at + dir * 0.05f, out Vector3 a2)) return;
        Vector3 d = (a2 - a).normalized;
        Vector3 b;
        if (through && GoreRef(g, bone, exit, out Vector3 x)) b = x;
        else
        {
            b = a + d * Mathf.Min(Vector3.Distance(at, exit) * 0.7f, 0.12f);
            rout = rin * 0.8f;
        }
        // the tube a little longer than the part's capsule both ways (his skin may lie outside it)
        int hole = GoreHole(g, a - d * 0.08f, b + d * (through ? 0.08f : 0f), rin, rout);
        // and the same tube in the world as it moves with him (what's seen down it is inside him)
        float depth = through ? Vector3.Distance(at, exit) + 0.08f : Mathf.Min(Vector3.Distance(at, exit) * 0.7f, 0.12f);
        g.HoleBone[hole] = bone;
        g.HoleIn[hole] = bone.InverseTransformPoint(at - dir * 0.08f);
        g.HoleOut[hole] = bone.InverseTransformPoint(at + dir * depth);
        g.HoleR[hole] = new Vector2(Mathf.Max(rin, rout) * 1.3f + 0.004f, 0f);
        // blood: round the hole going in, more round the way out, a spray round that
        GorePaint(g, a - d * 0.03f, a + d * 0.04f, 0.022f + rin, 0.9f, 0, false);
        if (through)
        {
            float big = Mathf.Sqrt(rout / 0.01f);
            GorePaint(g, b - d * 0.04f, b + d * 0.03f, 0.03f * big, 1f, 0, false);
            Vector3 side = Vector3.Cross(d, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(d, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, d);
            int spots = pellet ? 1 : Mathf.RoundToInt(3 + 3 * big);
            for (int i = 0; i < spots; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f), far = UnityEngine.Random.Range(0.03f, 0.08f + 0.04f * big);
                Vector3 s = b + (side * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * far;
                GorePaint(g, s - d * 0.05f, s + d * 0.03f, UnityEngine.Random.Range(0.006f, 0.014f), UnityEngine.Random.Range(0.5f, 1f), 0, false);
            }
        }
        g.Lost = Mathf.Min(1f, g.Lost + (pellet ? 0.01f : 0.03f));
        g.Bled = Time.time;
        g.Props = true;
    }

    int GoreHole(Gore g, Vector3 a, Vector3 b, float ra, float rb)
    {
        int cap = GoreHoleCap, i;
        if (g.Holes < cap) i = g.Holes++;
        else { i = g.HoleNext; g.HoleNext = (g.HoleNext + 1) % cap; }
        g.HoleA[i] = new Vector4(a.x, a.y, a.z, ra);
        g.HoleB[i] = new Vector4(b.x, b.y, b.z, rb);
        g.HoleBone[i] = null;
        g.Props = true;
        return i;
    }

    // A blow landed on him at `at` (going `dir`): a bruise on the part nearest it
    void GoreBlow(Man m, Vector3 at, Vector3 dir, float strength)
    {
        if (m?.Body == null) return;
        int best = -1;
        float bestD = 0.25f;
        Transform bone = null;
        for (int i = 0; i <= kParts.Length; i++)
        {
            if (!GorePart(m, i, out Vector3 a, out Vector3 b, out float r, out Transform bn)) continue;
            float d = Mathf.Abs((at - Closest(a, b, at)).magnitude - r);
            if (d < bestD) { bestD = d; best = i; bone = bn; }
        }
        if (best >= 0) GoreBruise(m, bone, at, dir, strength);
    }

    // the radius of the part `bone` holds (FxOnBody's)
    float GorePartRadius(Man m, Transform bone)
    {
        int i = GorePartOf(m, bone);
        return i < 0 ? 0.1f : i < kParts.Length ? kParts[i].r : 0.105f;
    }

    // A punch's bruise (or a fall's) where it landed on him
    void GoreBruise(Man m, Transform bone, Vector3 at, Vector3 dir, float strength)
    {
        var g = GoreOf(m);
        if (g == null || bone == null) return;
        if (!GoreRef(g, bone, at - dir.normalized * 0.04f, out Vector3 a) || !GoreRef(g, bone, at + dir.normalized * 0.06f, out Vector3 b)) return;
        GorePaint(g, a, b, 0.035f + 0.02f * strength, 0.35f * strength, 1, false);
    }

    // Paints a tube of the volume (bind pose places, m) from a to b, `radius` round it: `amount` (0..1) more of
    // channel `ch` (0 blood, 1 bruise), fading to its edge; `max`: up to it, not added
    static void GorePaint(Gore g, Vector3 a, Vector3 b, float radius, float amount, int ch, bool max)
    {
        if (g?.Vol == null || amount <= 0f) return;
        Vector3 lo = Vector3.Min(a, b) - Vector3.one * radius, hi = Vector3.Max(a, b) + Vector3.one * radius;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((lo.x - g.Min.x) / g.Vox)), x1 = Mathf.Min(g.Nx - 1, Mathf.FloorToInt((hi.x - g.Min.x) / g.Vox));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((lo.y - g.Min.y) / g.Vox)), y1 = Mathf.Min(g.Ny - 1, Mathf.FloorToInt((hi.y - g.Min.y) / g.Vox));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((lo.z - g.Min.z) / g.Vox)), z1 = Mathf.Min(g.Nz - 1, Mathf.FloorToInt((hi.z - g.Min.z) / g.Vox));
        if (x0 > x1 || y0 > y1 || z0 > z1) return;
        Vector3 ab = b - a;
        float abab = Mathf.Max(Vector3.Dot(ab, ab), 1e-10f), r2 = radius * radius;
        bool any = false;
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector3 p = g.Min + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * g.Vox;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / abab);
                    float d2 = (p - (a + ab * t)).sqrMagnitude;
                    if (d2 >= r2) continue;
                    float k = 1f - d2 / r2;
                    int add = Mathf.RoundToInt(k * k * amount * 255f);
                    if (add <= 0) continue;
                    int i = ((z * g.Ny + y) * g.Nx + x) * g.Stride + ch;
                    int was = g.Vol[i];
                    g.Vol[i] = (byte)(max ? Mathf.Max(was, Mathf.Min(255, add)) : Mathf.Min(255, was + add));
                    any = true;
                }
        if (any) g.Dirty = true;
    }

    // ------------------------------------------------------------------ blood running down him
    // A body part's capsule now (the parts of FxWounds.cs, and his head)
    bool GorePart(Man m, int i, out Vector3 a, out Vector3 b, out float r, out Transform bone)
    {
        a = b = default;
        r = 0f;
        bone = null;
        var body = m.Body;
        if (i < kParts.Length)
        {
            var p = kParts[i];
            Transform ta = body.Bone(p.a), tb = body.Bone(p.b);
            if (ta == null || tb == null) return false;
            a = ta.position; b = tb.position; r = p.r; bone = ta;
            return true;
        }
        Transform head = body.Bone("Head"), neck = body.Bone("Neck");
        if (head == null) return false;
        Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
        Vector3 c = head.position + up * 0.08f;
        a = c - up * 0.02f; b = c + up * 0.03f; r = 0.105f; bone = head;
        return true;
    }

    int GorePartOf(Man m, Transform bone)
    {
        if (bone == m.Body.Bone("Head")) return kParts.Length;
        for (int i = 0; i < kParts.Length; i++) if (m.Body.Bone(kParts[i].a) == bone) return i;
        return -1;
    }

    // a drop of blood out of a wound to run down him (`vol`: how far it runs, about 1)
    void GoreRunner(Man m, Transform bone, Vector3 at, float vol)
    {
        var g = GoreOf(m);
        if (g == null || bone == null) return;
        if (g.Runs.Count >= (OnQuest ? 6 : 14)) return;
        int part = GorePartOf(m, bone);
        if (part < 0) return;
        g.Runs.Add(new Runner { Part = part, Bone = bone, Local = bone.InverseTransformPoint(at), Vol = vol, Seed = UnityEngine.Random.value * 50f });
    }

    // A thread of blood from a to b (bind pose places), `r` round it, thinner than the volume's own grain: each voxel
    // near it keeps how far inside it lies, so between them its edge falls where it should (what's there already
    // stays if it's more)
    static void GoreThread(Gore g, Vector3 a, Vector3 b, float r)
    {
        if (g?.Vol == null) return;
        float reach = r + g.Vox * 1.1f;
        Vector3 lo = Vector3.Min(a, b) - Vector3.one * reach, hi = Vector3.Max(a, b) + Vector3.one * reach;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((lo.x - g.Min.x) / g.Vox)), x1 = Mathf.Min(g.Nx - 1, Mathf.FloorToInt((hi.x - g.Min.x) / g.Vox));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((lo.y - g.Min.y) / g.Vox)), y1 = Mathf.Min(g.Ny - 1, Mathf.FloorToInt((hi.y - g.Min.y) / g.Vox));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((lo.z - g.Min.z) / g.Vox)), z1 = Mathf.Min(g.Nz - 1, Mathf.FloorToInt((hi.z - g.Min.z) / g.Vox));
        Vector3 ab = b - a;
        float abab = Mathf.Max(Vector3.Dot(ab, ab), 1e-10f);
        bool any = false;
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector3 p = g.Min + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * g.Vox;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / abab);
                    float d = (p - (a + ab * t)).magnitude;
                    // (Delirium/Gore draws it from about 0.23 up)
                    int v = Mathf.RoundToInt(Mathf.Clamp01(0.23f + (r - d) / g.Vox * 0.42f) * 255f);
                    int i = ((z * g.Ny + y) * g.Nx + x) * g.Stride;
                    if (v <= g.Vol[i]) continue;
                    g.Vol[i] = (byte)v;
                    any = true;
                }
        if (any) g.Dirty = true;
    }

    void GoreRunnersStep(Gore g, float dt)
    {
        var m = g.M;
        Vector3 down = Vector3.down;
        Vector3 bodyVel = FxBodyVel(m);
        for (int k = g.Runs.Count - 1; k >= 0; k--)
        {
            var r = g.Runs[k];
            r.Age += dt;
            if (r.Bone == null || r.Vol <= 0f || r.Age > 12f) { g.Runs.RemoveAt(k); continue; }
            Vector3 p = r.Bone.TransformPoint(r.Local);
            if (!GorePart(m, r.Part, out Vector3 a, out Vector3 b, out float rad, out _)) { g.Runs.RemoveAt(k); continue; }
            Vector3 axis = Closest(a, b, p);
            Vector3 n = p - axis;
            n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
            float under = Vector3.Dot(n, down);
            // off his underside: a drop falls (most of what's left)
            if (under > 0.82f && fx?.Drops != null)
            {
                Emit(fx.Drops, P(p + n * 0.01f, bodyVel + down * 0.4f + Rnd(0.08f), UnityEngine.Random.Range(0.012f, 0.020f), 1.4f, kBlood));
                r.Vol -= 0.5f;
                if (r.Vol <= 0f) { g.Runs.RemoveAt(k); continue; }
            }
            Vector3 slide = down - n * Vector3.Dot(down, n);
            float steep = slide.magnitude;
            if (steep < 0.12f)
            {
                // on top of him (lying on his back): it spreads and soaks in where it is
                GorePaintAt(g, r.Bone, p, n, 0.014f, 0.25f * dt * 4f);
                r.Vol -= dt * 0.6f;
                continue;
            }
            // down the slope, slower as it thins; it wanders, and hangs a moment here and there before it goes on
            float hang = Mathf.PerlinNoise(r.Seed, r.Age * 0.9f);
            float speed = (0.05f + 0.07f * Mathf.Min(r.Vol, 1.5f)) * steep * Mathf.Clamp(hang * 3f - 0.75f, 0.06f, 1.5f);
            Vector3 way = slide / steep;
            way = (way + Vector3.Cross(way, n) * ((Mathf.PerlinNoise(r.Seed + 9f, r.Age * 1.7f) - 0.5f) * 0.75f)).normalized;
            Vector3 q = p + way * speed * dt;
            // still on him: on this part or the next it's come onto
            int best = -1;
            float bestOff = 0.045f;
            Vector3 onto = q;
            Transform bone = null;
            for (int i = 0; i <= kParts.Length; i++)
            {
                if (!GorePart(m, i, out Vector3 a2, out Vector3 b2, out float r2, out Transform bn)) continue;
                Vector3 c2 = Closest(a2, b2, q);
                Vector3 off = q - c2;
                float dist = off.magnitude;
                float o = Mathf.Abs(dist - r2) + (i == r.Part ? 0f : 0.006f);
                if (o < bestOff) { bestOff = o; best = i; onto = c2 + (dist > 1e-5f ? off / dist : n) * r2; bone = bn; }
            }
            if (best < 0)
            {
                // off him: it falls
                if (fx?.Drops != null) Emit(fx.Drops, P(q, bodyVel + slide * 0.2f + down * 0.3f, UnityEngine.Random.Range(0.012f, 0.018f), 1.4f, kBlood));
                g.Runs.RemoveAt(k);
                continue;
            }
            r.Part = best;
            r.Bone = bone;
            r.Local = bone.InverseTransformPoint(onto);
            Vector3 n2 = (onto - Closest(m, best, onto, n));
            n2 = n2.sqrMagnitude > 1e-8f ? n2.normalized : n;
            // its trail: a thread along his surface (a little sheet of it through the skin, wherever that lies exactly)
            float thick = 0.0065f + 0.0045f * Mathf.Min(r.Vol, 1.2f);
            if (GoreRef(g, bone, onto - n2 * 0.03f, out Vector3 t0) && GoreRef(g, bone, onto + n2 * 0.02f, out Vector3 t1))
            {
                Vector3 mid = (t0 + t1) * 0.5f;
                if (!r.HasWas || (mid - r.Was).sqrMagnitude > 0.004f * 0.004f)
                {
                    GoreThread(g, t0, t1, thick);
                    r.Was = mid;
                    r.HasWas = true;
                }
            }
            r.Vol -= dt * 0.18f;
        }
    }

    Vector3 Closest(Man m, int part, Vector3 p, Vector3 fallback)
    {
        return GorePart(m, part, out Vector3 a, out Vector3 b, out _, out _) ? Closest(a, b, p) : p - fallback;
    }

    static Vector3 Closest(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(Vector3.Dot(ab, ab), 1e-8f));
        return a + ab * t;
    }

    // paint where `world` is on his surface (a part's capsule there, `n` out of it): a short tube along `n`
    // through it, so whatever of his skin or clothes lies near the capsule's surface takes it
    void GorePaintAt(Gore g, Transform bone, Vector3 world, Vector3 n, float radius, float amount)
    {
        if (!GoreRef(g, bone, world - n * 0.05f, out Vector3 a) || !GoreRef(g, bone, world + n * 0.025f, out Vector3 b)) return;
        GorePaint(g, a, b, radius, amount, 0, false);
    }

    // ------------------------------------------------------------------ each frame
    void GoreUpdate()
    {
        if (gores.Count == 0) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        List<Man> gone = null;
        foreach (var kv in gores)
        {
            var g = kv.Value;
            // (his body gone, or another in its place: a model loaded for him)
            if (kv.Key.Body == null || kv.Key.Body != g.Body) { if (gone == null) gone = new List<Man>(); gone.Add(kv.Key); continue; }
            if (g.Failed) continue;
            if (g.Runs.Count > 0) { GoreRunnersStep(g, dt); g.Bled = Time.time; }
            // it dries on him, a while after the last of it came
            float dry = Mathf.Clamp01((Time.time - g.Bled - 25f) / 70f);
            if (Mathf.Abs(dry - g.Dry) > 0.02f || (dry == 0f && g.Dry != 0f)) { g.Dry = dry; g.Props = true; }
            if (g.Dirty && Time.time >= g.UploadAt)
            {
                g.Dirty = false;
                g.UploadAt = Time.time + (OnQuest ? 0.3f : 0.2f);
                g.Tex.SetPixelData(g.Vol, 0);
                g.Tex.Apply(false);
                g.Props = true;
            }
            // where his holes' mouths are now (Delirium/Gore: what's seen through them is inside him)
            if (g.Holes > 0)
            {
                for (int i = 0; i < g.Holes; i++)
                {
                    var b = g.HoleBone[i];
                    if (b == null) { g.HoleWA[i] = g.HoleWB[i] = Vector4.zero; continue; }
                    Vector3 pin = b.TransformPoint(g.HoleIn[i]), pout = b.TransformPoint(g.HoleOut[i]);
                    g.HoleWA[i] = new Vector4(pin.x, pin.y, pin.z, g.HoleR[i].x);
                    g.HoleWB[i] = new Vector4(pout.x, pout.y, pout.z, 0f);
                }
                g.Mpb.SetVectorArray("_HoleWA", g.HoleWA);
                g.Mpb.SetVectorArray("_HoleWB", g.HoleWB);
                g.Props = true;
            }
            if (g.Props)
            {
                g.Props = false;
                g.Mpb.SetTexture("_GoreVol", g.Tex);
                g.Mpb.SetVector("_GoreMin", g.Min);
                g.Mpb.SetVector("_GoreInv", new Vector4(1f / (g.Nx * g.Vox), 1f / (g.Ny * g.Vox), 1f / (g.Nz * g.Vox), 0f));
                g.Mpb.SetVectorArray("_HoleA", g.HoleA);
                g.Mpb.SetVectorArray("_HoleB", g.HoleB);
                g.Mpb.SetFloat("_HoleN", g.Holes);
                Vector3 lo = Vector3.one * 1e6f, hi = -lo;
                for (int i = 0; i < g.Holes; i++)
                {
                    float r = Mathf.Max(g.HoleA[i].w, g.HoleB[i].w), far = r * 1.3f + Mathf.Max(r * 1.69f + 0.004f, 0.03f); // (as Delirium/Gore has it)
                    Vector3 a = g.HoleA[i], b = g.HoleB[i];
                    lo = Vector3.Min(lo, Vector3.Min(a, b) - Vector3.one * far);
                    hi = Vector3.Max(hi, Vector3.Max(a, b) + Vector3.one * far);
                }
                g.Mpb.SetVector("_HoleLo", lo);
                g.Mpb.SetVector("_HoleHi", hi);
                g.Mpb.SetFloat("_BloodDry", g.Dry);
                g.Mpb.SetFloat("_Pale", Mathf.Clamp01(g.Lost) * 0.75f);
                foreach (var r in g.Rends)
                {
                    if (r == null) continue;
                    g.Mpb.SetFloat("_Inside", r == g.Skin ? 1f : 0f);
                    r.SetPropertyBlock(g.Mpb);
                }
            }
        }
        if (gone != null) foreach (var m in gone) GoreForget(m);
    }

    // his bleeding wound now: it seeps round itself, and sends drops running down him (FxWounds.cs, each bleed)
    void GoreBleed(Man m, Transform bone, Vector3 at, Vector3 n, float strength, float age)
    {
        var g = GoreOf(m);
        if (g == null) return;
        GorePaintAt(g, bone, at, n, 0.02f + Mathf.Min(age, 20f) * 0.0018f, 0.12f * strength);
        g.Lost = Mathf.Min(1f, g.Lost + 0.004f * strength);
        g.Bled = Time.time;
        g.Props = true;
        // runs down him unless he's flying (then it's flung off)
        if (FxBodyVel(m).magnitude < 2.5f && UnityEngine.Random.value < 0.75f) GoreRunner(m, bone, at, UnityEngine.Random.Range(0.6f, 1.4f) * Mathf.Max(strength, 0.5f));
    }

    // (stood up as new) clean again
    void GoreClear(Man m)
    {
        if (!gores.TryGetValue(m, out var g) || g.Failed) return;
        if (g.Vol != null) Array.Clear(g.Vol, 0, g.Vol.Length);
        g.Holes = g.HoleNext = 0;
        g.Lost = g.UploadAt = 0f; // (shown clean at once)
        g.Bled = -999f;
        g.Runs.Clear();
        g.Dirty = g.Props = true;
    }

    void GoreForget(Man m)
    {
        if (!gores.TryGetValue(m, out var g)) return;
        gores.Remove(m);
        if (g.Tex != null) Destroy(g.Tex);
        foreach (var mesh in g.Meshes) if (mesh != null) Destroy(mesh);
    }
}
