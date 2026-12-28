// First person's hands: your hero's own (Garry's Mod's "player model's hands"), cut out of his model once and hung on the
// view model's hands bone by bone, fingers and all, as Garry's Mod hangs c_hands on it. The view model's skeleton has
// ValveBiped's arm bones (its animations are made for them); his bones are found under his hands (whatever the model
// calls them) and each is turned the way its ValveBiped one points, palm to palm, in his own proportions.
//
// The mannequin of capsules has no fingers: he gets a jointed pair made here. A gun whose view model isn't on this
// phone (Garry's Mod's own) is held by the same hands in a grip worked out here.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public partial class Game
{
    // ValveBiped's arm: 18 bones a side (the left's first)
    static readonly string[] kArmBones = GwArmNames();
    static string[] GwArmNames()
    {
        var l = new List<string>();
        foreach (string s in new[] { "L", "R" })
        {
            foreach (string n in new[] { "UpperArm", "Forearm", "Hand" }) l.Add("ValveBiped.Bip01_" + s + "_" + n);
            for (int f = 0; f < 5; f++) { l.Add("ValveBiped.Bip01_" + s + "_Finger" + f); l.Add("ValveBiped.Bip01_" + s + "_Finger" + f + "1"); l.Add("ValveBiped.Bip01_" + s + "_Finger" + f + "2"); }
        }
        return l.ToArray();
    }
    const int kArmN = 18; // upper arm, forearm, hand, then five fingers of three, the thumb first

    sealed class GwHandSkin
    {
        public Mesh Mesh;
        public GwMat[] Mats;                 // (a sub-mesh each)
        public int[] Arm;                    // each bone's ValveBiped one (kArmBones)
        public Vector3[] At;                 // each bone's place at rest, in his own space
        public float[] Along;                // a twist bone's place down the forearm (0-1), -1: not one
        public Vector4[] Rows = new Vector4[kGwBones * 3];
        public bool Made;                    // (the jointed pair: its bones are ValveBiped's own)
    }
    sealed class GwHandRest { public Vector3 At, F, P; public float Len; public bool Ok; } // a ValveBiped bone's counterpart on him: where, which way, its palm side
    Mannequin gwHandsOf;
    GwHandSkin[] gwHands;
    readonly GwHandRest[] gwHandRest = new GwHandRest[kArmN * 2];
    bool gwHandFingers;
    float gwHandSize;     // his wrist to his middle knuckle
    bool gwHandTwist;     // he has twist bones of his own

    void GwHandsOf(Mannequin body)
    {
        if (gwHandsOf == body && gwHands != null) return;
        if (gwHands != null) foreach (var h in gwHands) if (h.Mesh != null) Destroy(h.Mesh);
        gwHandsOf = body;
        gwHands = null;
        try { gwHands = GwHandsCut(body); }
        catch (Exception e) { Debug.LogWarning("[GMod] his hands: " + e.Message); }
        if (gwHands == null || gwHands.Length == 0) gwHands = new[] { GwHandsMade(body) };
    }

    static bool GwUnder(Transform t, Transform top) { for (; t != null; t = t.parent) if (t == top) return true; return false; }

    GwHandSkin[] GwHandsCut(Mannequin body)
    {
        if (body.GetComponentInChildren<SkinnedMeshRenderer>() == null) return null;
        var skins = new List<SkinnedMeshRenderer>();
        foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            if (r.sharedMesh != null && r.sharedMesh.isReadable && r.gameObject.activeInHierarchy && r.bones.Length == r.sharedMesh.bindposes.Length) skins.Add(r);
        // which bones carry any of him, and where each is at rest in his own space
        var rest = new Dictionary<Transform, Vector3>();
        var weight = new Dictionary<Transform, float>();
        foreach (var r in skins)
        {
            var m = body.SkinRest(r);
            var binds = r.sharedMesh.bindposes;
            for (int i = 0; i < r.bones.Length; i++) if (r.bones[i] != null && !rest.ContainsKey(r.bones[i])) rest[r.bones[i]] = m.MultiplyPoint3x4(binds[i].inverse.GetColumn(3));
            foreach (var w in r.sharedMesh.boneWeights)
            {
                void Add(int b, float k) { if (k <= 0f || b < 0 || b >= r.bones.Length || r.bones[b] == null) return; weight.TryGetValue(r.bones[b], out float was); weight[r.bones[b]] = was + k; }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            }
        }
        var arm = new Dictionary<Transform, int>();       // his bone -> ValveBiped's
        var along = new Dictionary<Transform, float>();
        for (int i = 0; i < gwHandRest.Length; i++) gwHandRest[i] = new GwHandRest();
        gwHandFingers = true;
        gwHandTwist = false;
        gwHandSize = 0f;
        for (int side = 0; side < 2; side++)
        {
            string s = side == 0 ? "Left" : "Right";
            Transform up = body.Bone(s + "Arm"), fore = body.Bone(s + "ForeArm"), hand = body.Bone(s + "Hand");
            if (up == null || fore == null || hand == null || !rest.ContainsKey(up) || !rest.ContainsKey(fore) || !rest.ContainsKey(hand)) return null;
            int o = side * kArmN;
            Vector3 pu = rest[up], pf = rest[fore], ph = rest[hand];
            // his fingers: the chains of bones that hang from the hand and carry some of him
            var chains = new List<List<Transform>>();
            void Walk(Transform t, List<Transform> chain)
            {
                if (weight.TryGetValue(t, out float w) && w > 0.5f && rest.ContainsKey(t)) chain.Add(t);
                Transform best = null;
                int deep = -1;
                for (int i = 0; i < t.childCount; i++) { int d = GwDepth(t.GetChild(i), weight); if (d > deep) { deep = d; best = t.GetChild(i); } }
                if (best != null && deep > 0) Walk(best, chain);
            }
            for (int i = 0; i < hand.childCount; i++) { var c = new List<Transform>(); Walk(hand.GetChild(i), c); if (c.Count >= 2) chains.Add(c); }
            Vector3 reach = Vector3.zero;
            foreach (var c in chains) reach += rest[c[0]] - ph;
            Vector3 fwd = chains.Count > 0 ? reach.normalized : (ph - pf).normalized;
            // the thumb: by its name, else the one that starts nearest the wrist
            List<Transform> thumb = null;
            foreach (var c in chains) { string n = c[0].name.ToLowerInvariant(); if (n.Contains("thumb") || n.EndsWith("finger0")) thumb = c; }
            if (thumb == null && chains.Count >= 3) { float near = float.MaxValue; foreach (var c in chains) { float d = Vector3.Dot(rest[c[0]] - ph, fwd); if (d < near) { near = d; thumb = c; } } }
            var others = new List<List<Transform>>(chains);
            if (thumb != null) others.Remove(thumb);
            if (thumb != null) { Vector3 q = rest[thumb[0]]; others.Sort((a, b) => (rest[a[0]] - q).sqrMagnitude.CompareTo((rest[b[0]] - q).sqrMagnitude)); }
            if (others.Count > 4) others.RemoveRange(4, others.Count - 4);
            // each: past a bone inside the palm (four of them: the first is the metacarpal)
            var finger = new List<Transform>[5];
            finger[0] = thumb;
            int[] slot = others.Count == 4 ? new[] { 1, 2, 3, 4 } : others.Count == 3 ? new[] { 1, 2, 4 } : others.Count == 2 ? new[] { 1, 3 } : new[] { 2 };
            for (int i = 0; i < others.Count; i++) { var c = others[i]; if (c.Count >= 4) c = c.GetRange(1, c.Count - 1); finger[slot[i]] = c; }
            if (others.Count == 0) gwHandFingers = false;
            Vector3 mid = others.Count > 0 ? rest[(finger[2] ?? finger[1] ?? others[0])[0]] : ph + (ph - pf) * 0.36f;
            Vector3 across = others.Count >= 2 ? rest[(finger[1] ?? others[0])[0]] - rest[(finger[4] ?? finger[3] ?? others[others.Count - 1])[0]] : thumb != null ? rest[thumb[0]] - mid : Vector3.forward;
            fwd = (mid - ph).normalized;
            across = Vector3.ProjectOnPlane(across, fwd).normalized;
            // (arms out, palms down: the thumb's side ahead; the palm is on the other side of across)
            Vector3 palm = Vector3.Cross(fwd, across) * (side == 0 ? -1f : 1f);
            gwHandSize += (mid - ph).magnitude * 0.5f;
            void Set(int i, Vector3 at, Vector3 to, Vector3 p) { var r = gwHandRest[o + i]; r.At = at; r.F = (to - at).normalized; r.Len = (to - at).magnitude; r.P = Vector3.ProjectOnPlane(p, r.F).normalized; r.Ok = r.Len > 1e-5f && r.P.sqrMagnitude > 0.5f; }
            // (an arm bone's own "palm side" here is its thumb's side: what its elbow bends towards)
            Set(0, pu, pf, across); Set(1, pf, ph, across); Set(2, ph, mid, palm);
            arm[up] = o; arm[fore] = o + 1; arm[hand] = o + 2;
            for (int f = 0; f < 5; f++)
            {
                var c = finger[f];
                if (c == null) continue;
                for (int j = 0; j < 3 && j < c.Count; j++)
                {
                    Vector3 a = rest[c[j]];
                    Vector3 b = j + 1 < c.Count ? rest[c[j + 1]] : a + (a - rest[c[Mathf.Max(0, j - 1)]]) * 0.8f;
                    if (j == 0 && c.Count == 1) b = a + fwd * 0.02f;
                    // a finger bends to the palm; ValveBiped's thumb has its own turn (back, out, a little off the palm)
                    Vector3 p = f > 0 ? palm : fwd * -0.66f - palm * 0.18f + across * 0.73f;
                    Set(3 + f * 3 + j, a, b, p);
                    arm[c[j]] = o + 3 + f * 3 + j;
                }
            }
            // everything else that hangs from the arm goes with the nearest of these; twist bones a part of the way
            foreach (var kv in rest)
            {
                var t = kv.Key;
                if (arm.ContainsKey(t) || !GwUnder(t, up)) continue;
                var q = t.parent;
                while (q != null && !arm.ContainsKey(q)) q = q.parent;
                if (q == null) continue;
                arm[t] = arm[q];
                if (arm[q] == o + 1)
                {
                    float k = Vector3.Dot(kv.Value - pf, (ph - pf).normalized) / Mathf.Max(1e-4f, (ph - pf).magnitude);
                    string n = t.name.ToLowerInvariant();
                    if (k > 0.05f && k < 1.15f && (n.Contains("twist") || n.Contains("roll") || n.Contains("ulna") || n.Contains("wrist") || n.Contains("aux"))) { along[t] = Mathf.Clamp01(k); if (weight.ContainsKey(t)) gwHandTwist = true; }
                }
            }
        }
        var made = new List<GwHandSkin>();
        foreach (var r in skins)
        {
            var h = GwHandsMesh(body, r, rest, arm, along);
            if (h != null) made.Add(h);
        }
        return made.ToArray();
    }
    static int GwDepth(Transform t, Dictionary<Transform, float> weight)
    {
        int d = 0;
        for (int i = 0; i < t.childCount; i++) d = Mathf.Max(d, GwDepth(t.GetChild(i), weight));
        return weight.TryGetValue(t, out float w) && w > 0.5f ? d + 1 : d > 0 ? d : 0;
    }

    // one skin's part of the arms: its triangles that are on them, their vertices' weights the arms' bones' only
    GwHandSkin GwHandsMesh(Mannequin body, SkinnedMeshRenderer r, Dictionary<Transform, Vector3> rest, Dictionary<Transform, int> arm, Dictionary<Transform, float> along)
    {
        var src = r.sharedMesh;
        var bones = r.bones;
        var slot = new int[bones.Length];
        var h = new GwHandSkin();
        var at = new List<Vector3>(); var ids = new List<int>(); var al = new List<float>();
        for (int i = 0; i < bones.Length; i++)
        {
            slot[i] = -1;
            if (bones[i] == null || !arm.TryGetValue(bones[i], out int a) || ids.Count >= kGwBones) continue;
            slot[i] = ids.Count;
            ids.Add(a); at.Add(rest[bones[i]]); al.Add(along.TryGetValue(bones[i], out float k) ? k : -1f);
        }
        if (ids.Count == 0) return null;
        var w = src.boneWeights;
        var v = src.vertices; var n = src.normals; var uv = src.uv;
        var on = new float[v.Length];
        float Of(int b, float k) => b >= 0 && b < slot.Length && slot[b] >= 0 ? k : 0f;
        for (int i = 0; i < v.Length; i++) { var q = w[i]; on[i] = Of(q.boneIndex0, q.weight0) + Of(q.boneIndex1, q.weight1) + Of(q.boneIndex2, q.weight2) + Of(q.boneIndex3, q.weight3); }
        var map = new int[v.Length];
        for (int i = 0; i < map.Length; i++) map[i] = -1;
        var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var B = new List<Vector3>(); var W = new List<Vector3>();
        var m = body.SkinRest(r);
        var tris = new List<List<int>>(); var mats = new List<GwMat>();
        var look = r.sharedMaterials;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            if (src.GetTopology(s) != MeshTopology.Triangles) continue;
            var t = src.GetTriangles(s);
            var to = new List<int>();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                if (on[t[i]] < 0.5f || on[t[i + 1]] < 0.5f || on[t[i + 2]] < 0.5f) continue;
                for (int j = 0; j < 3; j++)
                {
                    int k = t[i + j];
                    if (map[k] < 0)
                    {
                        map[k] = V.Count;
                        V.Add(m.MultiplyPoint3x4(v[k])); N.Add(n.Length > k ? m.MultiplyVector(n[k]).normalized : Vector3.up);
                        U.Add(uv.Length > k ? new Vector2(uv[k].x, 1f - uv[k].y) : Vector2.zero);
                        // the three heaviest of the arms' bones
                        var q = w[k];
                        var p = new[] { (q.boneIndex0, Of(q.boneIndex0, q.weight0)), (q.boneIndex1, Of(q.boneIndex1, q.weight1)), (q.boneIndex2, Of(q.boneIndex2, q.weight2)), (q.boneIndex3, Of(q.boneIndex3, q.weight3)) };
                        Array.Sort(p, (a, b) => b.Item2.CompareTo(a.Item2));
                        float sum = Mathf.Max(1e-6f, p[0].Item2 + p[1].Item2 + p[2].Item2);
                        int S(int a) => p[a].Item2 > 0f ? slot[p[a].Item1] : 0;
                        B.Add(new Vector3(S(0), S(1), S(2))); W.Add(new Vector3(p[0].Item2, p[1].Item2, p[2].Item2) / sum);
                    }
                    to.Add(map[k]);
                }
            }
            if (to.Count == 0) continue;
            tris.Add(to);
            mats.Add(GwHandLook(s < look.Length ? look[s] : look.Length > 0 ? look[look.Length - 1] : null));
        }
        if (tris.Count == 0) return null;
        var mesh = new Mesh { name = "GMod hands", indexFormat = V.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, U); mesh.SetUVs(1, B); mesh.SetUVs(2, W);
        mesh.subMeshCount = tris.Count;
        for (int s = 0; s < tris.Count; s++) mesh.SetTriangles(tris[s], s, false);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        h.Mesh = mesh; h.Mats = mats.ToArray(); h.Arm = ids.ToArray(); h.At = at.ToArray(); h.Along = al.ToArray();
        return h;
    }
    // his own material's texture and colour, on the view model's shader
    static GwMat GwHandLook(Material u)
    {
        var m = new GwMat { Id = -2, Name = "hands", Shader = "vertexlitgeneric", Model = true, HalfLambert = true };
        if (u == null) return m;
        var t = u.HasProperty("_MainTex") ? u.GetTexture("_MainTex") : null;
        if (t != null) m.Base = new GwTexture { Name = "hands", Frames = new[] { t }, W = t.width, H = t.height };
        if (u.HasProperty("_Color")) { var c = u.color.linear; m.Tint = new Vector3(c.r, c.g, c.b); }
        if (u.HasProperty("_Cutoff") && u.GetFloat("_Cutoff") > 0.01f) { m.AlphaTest = true; m.AlphaRef = u.GetFloat("_Cutoff"); }
        if (u.HasProperty("_Cull") && u.GetFloat("_Cull") < 0.5f) m.NoCull = true;
        return m;
    }

    // ------------------------------------------------------------------ the jointed pair (the mannequin's)
    // ValveBiped's arm at rest, for the made hands and the grips: each bone's length (inches) and where a finger starts
    static readonly float[] kFingerLen = { 1.79f, 1.3f, 1.1f, 1.72f, 1.05f, 0.95f, 1.72f, 1.2f, 1.0f, 1.54f, 1.15f, 0.95f, 1.31f, 0.8f, 0.85f };
    static readonly Vector3[] kFingerAt = { new Vector3(0.8f, -0.36f, 1.32f), new Vector3(3.86f, -0.14f, 1.33f), new Vector3(3.88f, -0.05f, 0.43f), new Vector3(3.94f, 0.05f, -0.43f), new Vector3(3.86f, -0.14f, -1.19f) }; // (the left's; the right's z the other way)
    GwHandSkin GwHandsMade(Mannequin body)
    {
        var V = new List<Vector3>(); var N = new List<Vector3>(); var B = new List<Vector3>(); var T = new List<int>();
        // a rounded, tapering limb along +x, `flat` as thick as it's wide
        void Limb(int bone, float x0, float x1, float r0, float r1, float flat, Vector3 off)
        {
            const int A = 14, R = 9;
            int o = V.Count;
            for (int i = 0; i < R; i++)
            {
                float t = i / (R - 1f), cap = i == 0 || i == R - 1 ? 0.02f : i == 1 || i == R - 2 ? 0.72f : 1f;
                float x = Mathf.Lerp(x0 - r0 * 0.8f, x1 + r1 * 0.8f, i == 0 ? 0f : i == R - 1 ? 1f : Mathf.Lerp(0.06f, 0.94f, (i - 1f) / (R - 3f)));
                float r = Mathf.Lerp(r0, r1, t) * cap;
                for (int j = 0; j < A; j++)
                {
                    float a = 2f * Mathf.PI * j / A;
                    var n = new Vector3(i == 0 ? -1f : i == R - 1 ? 1f : i == 1 ? -0.6f : i == R - 2 ? 0.6f : 0f, Mathf.Cos(a) / Mathf.Max(0.3f, flat), Mathf.Sin(a)).normalized;
                    V.Add(new Vector3(x, Mathf.Cos(a) * r * flat, Mathf.Sin(a) * r) + off); N.Add(n); B.Add(new Vector3(bone, 0f, 0f));
                }
            }
            for (int i = 0; i + 1 < R; i++)
                for (int j = 0; j < A; j++)
                {
                    int a = o + i * A + j, b = o + i * A + (j + 1) % A;
                    T.Add(a); T.Add(a + A); T.Add(b); T.Add(b); T.Add(a + A); T.Add(b + A);
                }
        }
        for (int s = 0; s < 2; s++)
        {
            int o = s * kArmN;
            float z = s == 0 ? 1f : -1f;
            Limb(o, 0f, 11.3f, 1.75f, 1.35f, 1f, Vector3.zero);
            Limb(o + 1, 0.4f, 10.6f, 1.4f, 0.98f, 0.95f, Vector3.zero);
            Limb(o + 2, 0.5f, 3.3f, 1.35f, 1.72f, 0.42f, new Vector3(0f, -0.1f, 0.05f * z));
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    float r = (f == 0 ? 0.46f : f == 4 ? 0.34f : 0.4f) - j * 0.035f;
                    Limb(o + 3 + f * 3 + j, 0f, kFingerLen[f * 3 + j] * (j == 2 ? 0.8f : 1f), r, r - 0.03f, 0.95f, Vector3.zero);
                }
        }
        var W = new List<Vector3>();
        for (int i = 0; i < V.Count; i++) W.Add(new Vector3(1f, 0f, 0f));
        // (Source's space is right-handed: turned round for Unity)
        for (int i = 0; i < T.Count; i += 3) { int k = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = k; }
        var mesh = new Mesh { name = "GMod made hands" };
        mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, new List<Vector2>(new Vector2[V.Count])); mesh.SetUVs(1, B); mesh.SetUVs(2, W);
        mesh.SetTriangles(T, 0, false);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        Material u = null;
        var smr = body != null ? body.GetComponentInChildren<SkinnedMeshRenderer>() : null;
        if (smr != null) u = smr.sharedMaterial;
        var look = GwHandLook(u);
        look.Base = null;
        if (u != null && u.mainTexture != null) look.Tint = new Vector3(0.6f, 0.42f, 0.32f); // (a model with no arms to cut: skin)
        return new GwHandSkin { Mesh = mesh, Mats = new[] { look }, Made = true };
    }

    // ------------------------------------------------------------------ on the view model
    readonly Matrix4x4[] gwArmPose = new Matrix4x4[kArmN * 2];
    readonly bool[] gwArmHas = new bool[kArmN * 2];
    int[] gwArmIdx; GwMdl gwArmIdxOf;

    // the view model's arm bones where they are now (its own space); false: it has no hands to hang ours on
    bool GwArmsFrom(GwRig r)
    {
        var m = r.M;
        if (gwArmIdxOf != m)
        {
            gwArmIdxOf = m;
            gwArmIdx = new int[kArmN * 2];
            for (int i = 0; i < gwArmIdx.Length; i++) gwArmIdx[i] = m.BoneOf.TryGetValue(kArmBones[i], out int b) ? b : -1;
        }
        var pose = GwRigPose(r);
        for (int i = 0; i < gwArmIdx.Length; i++) { gwArmHas[i] = gwArmIdx[i] >= 0 && gwArmIdx[i] < pose.Length; if (gwArmHas[i]) gwArmPose[i] = pose[gwArmIdx[i]]; }
        bool any = false;
        for (int s = 0; s < 2; s++)
        {
            int o = s * kArmN;
            if (!gwArmHas[o + 2]) continue;
            any = true;
            // (a finger it hasn't: straight on from the bone before, or from the palm)
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    int i = o + 3 + f * 3 + j;
                    if (gwArmHas[i]) continue;
                    gwArmHas[i] = true;
                    if (j > 0) gwArmPose[i] = gwArmPose[i - 1] * Matrix4x4.Translate(new Vector3(kFingerLen[f * 3 + j - 1], 0f, 0f));
                    else { var at = kFingerAt[f]; if (s == 1) at.z = -at.z; gwArmPose[i] = gwArmPose[o + 2] * Matrix4x4.Translate(at); }
                }
        }
        return any;
    }

    // drawn on them (root: the view model in the world, Source's space)
    void GwHandsDraw(Matrix4x4 root, bool flip, int only = -1)
    {
        if (gwp == null || hero == null || hero.Body == null) return;
        GwHandsOf(hero.Body);
        var d = GwDrawnNew();
        d.Hands = gwHands;
        d.Tint = new Color(gwrModul.x, gwrModul.y, gwrModul.z, gwrBlend);
        GwDrawnState(d, flip);
        var w = kToUnity * root;
        foreach (var h in gwHands) GwHandsPose(h, w);
        gwp.Ops.Add(new GwOp { Do = GwDo.Model, Model = d, S = d.S });
    }
    void GwHandsPose(GwHandSkin h, Matrix4x4 w)
    {
        if (h.Made)
        {
            for (int i = 0; i < kArmN * 2; i++) GwBoneRows(h.Rows, i, gwArmHas[i] ? w * gwArmPose[i] : Matrix4x4.zero);
            return;
        }
        // each ValveBiped bone's turn and stretch, once
        for (int s = 0; s < 2; s++)
        {
            int o = s * kArmN;
            if (!gwArmHas[o] || !gwArmHas[o + 1]) { gwArmHas[o] = gwArmHas[o + 1] = gwArmHas[o + 2]; if (gwArmHas[o + 2]) { gwArmPose[o + 1] = gwArmPose[o + 2] * Matrix4x4.Translate(new Vector3(-11.5f, 0f, 0f)); gwArmPose[o] = gwArmPose[o + 1] * Matrix4x4.Translate(new Vector3(-11.7f, 0f, 0f)); } }
        }
        for (int i = 0; i < kArmN * 2; i++)
        {
            var r = gwHandRest[i];
            if (!r.Ok || !gwArmHas[i]) { gwArmTo[i] = Matrix4x4.zero; continue; }
            var p = w * gwArmPose[i];
            int side = i / kArmN, k = i % kArmN;
            Vector3 at = p.GetColumn(3), x = ((Vector3)p.GetColumn(0)).normalized, y = ((Vector3)p.GetColumn(1)).normalized;
            // its way, and its palm's side (ValveBiped: -y; an arm bone's -y is its thumb's side)
            Vector3 f = x, q = -y;
            // where the next one is says how long it is here
            int next = k == 0 ? i + 1 : k == 1 ? i + 1 : k == 2 ? i + 1 + 2 * 3 : (k - 3) % 3 < 2 ? i + 1 : -1;
            float len = next >= 0 && gwArmHas[next] ? ((Vector3)(w * gwArmPose[next]).GetColumn(3) - at).magnitude : -1f;
            if (k < 2 && len > 1e-4f) f = (((Vector3)(w * gwArmPose[next]).GetColumn(3)) - at) / len; // (the arm runs from joint to joint)
            float thick = gwHandScale(w, side), stretch = len > 0f && r.Len > 1e-4f ? Mathf.Clamp(len / r.Len, thick * 0.4f, thick * 2.5f) : thick;
            if (k == 2) stretch = thick;
            Quaternion qh = Quaternion.LookRotation(r.F, r.P), qv = Quaternion.LookRotation(f, q);
            gwArmTurn[i] = qv; gwArmAt[i] = at; gwArmF[i] = f;
            gwArmTo[i] = Matrix4x4.TRS(at, qv, new Vector3(thick, thick, stretch)) * Matrix4x4.Rotate(Quaternion.Inverse(qh)) * Matrix4x4.Translate(-r.At);
        }
        for (int s = 0; s < 2; s++)
        {
            // how far the wrist has turned against the forearm: its skin turns with it down its length
            int o = s * kArmN;
            gwArmTwist[s] = 0f;
            if (!gwArmHas[o + 2] || !gwHandRest[o + 2].Ok) continue;
            var hand = w * gwArmPose[o + 2];
            Vector3 thumb = ((Vector3)hand.GetColumn(2)).normalized * (s == 0 ? 1f : -1f), axis = gwArmF[o + 1];
            Vector3 a = Vector3.ProjectOnPlane(gwArmTurn[o + 1] * Vector3.up, axis), b = Vector3.ProjectOnPlane(thumb, axis);
            if (a.sqrMagnitude > 1e-4f && b.sqrMagnitude > 1e-4f) gwArmTwist[s] = Vector3.SignedAngle(a, b, axis);
        }
        for (int i = 0; i < h.Arm.Length; i++)
        {
            int k = h.Arm[i];
            // (a bone of the hand's he has and the rig hasn't placed: with the hand)
            var m = gwArmTo[k];
            if (k % kArmN > 2 && gwArmTo[k] == Matrix4x4.zero) m = gwArmTo[k - k % kArmN + 2];
            if (k % kArmN == 1)
            {
                float t = h.Along[i] >= 0f ? h.Along[i] : gwHandTwist ? 0f : 0.45f;
                if (t > 0.01f) m = Matrix4x4.Translate(gwArmAt[k]) * Matrix4x4.Rotate(Quaternion.AngleAxis(gwArmTwist[k / kArmN] * t, gwArmF[k])) * Matrix4x4.Translate(-gwArmAt[k]) * m;
            }
            GwBoneRows(h.Rows, i, m);
        }
    }
    readonly Matrix4x4[] gwArmTo = new Matrix4x4[kArmN * 2];
    readonly Quaternion[] gwArmTurn = new Quaternion[kArmN * 2];
    readonly Vector3[] gwArmAt = new Vector3[kArmN * 2], gwArmF = new Vector3[kArmN * 2];
    readonly float[] gwArmTwist = new float[2];
    // his hands as big as the rig's (wrist to middle knuckle)
    float gwHandScale(Matrix4x4 w, int side)
    {
        int o = side * kArmN;
        float len = ((Vector3)(w * gwArmPose[o + 9]).GetColumn(3) - (Vector3)(w * gwArmPose[o + 2]).GetColumn(3)).magnitude;
        return Mathf.Clamp(len / Mathf.Max(0.01f, gwHandSize), 0.15f, 6f);
    }

    void GwHandsRecord(CommandBuffer cb, GwDrawn d, bool depthOnly)
    {
        foreach (var h in d.Hands)
        {
            gwBlock.SetVectorArray(kGwB, h.Rows);
            for (int s = 0; s < h.Mats.Length; s++) GwMeshDraw(cb, h.Mesh, s, h.Mats[s], d, false, depthOnly);
        }
    }

    // ------------------------------------------------------------------ a grip of our own
    // for a gun whose view model isn't here: both arms worked out from where the hands go (the view model's space:
    // x ahead, y left, z up, inches from the eye)
    void GwGrip(int side, Vector3 hand, Vector3 fwd, Vector3 thumb, Vector3 shoulder, float curl, float point)
    {
        int o = side * kArmN;
        fwd.Normalize();
        thumb = Vector3.ProjectOnPlane(thumb, fwd).normalized;
        // the hand's axes: x the fingers' way, z the thumb's side (the right's the other way), y away from the palm
        Vector3 z = side == 0 ? thumb : -thumb, y = Vector3.Cross(z, fwd);
        gwArmPose[o + 2] = GwBasis(hand, fwd, y, z);
        const float A = 11.69f, B = 11.48f;
        Vector3 to = hand - shoulder;
        float d = Mathf.Clamp(to.magnitude, 1f, A + B - 0.2f);
        Vector3 dir = to.normalized;
        shoulder = hand - dir * d;
        float x = (d * d + A * A - B * B) / (2f * d), hgt = Mathf.Sqrt(Mathf.Max(0f, A * A - x * x));
        Vector3 pole = Vector3.ProjectOnPlane(new Vector3(0f, side == 0 ? 0.5f : -0.5f, -1f), dir).normalized; // (elbows down and out)
        Vector3 elbow = shoulder + dir * x + pole * hgt;
        void Arm(int i, Vector3 p, Vector3 q) { Vector3 f = (q - p).normalized, t = Vector3.ProjectOnPlane(thumb, f).normalized; gwArmPose[i] = GwBasis(p, f, -t, Vector3.Cross(f, -t)); }
        Arm(o, shoulder, elbow); Arm(o + 1, elbow, hand);
        for (int f = 0; f < 5; f++)
        {
            Vector3 at = kFingerAt[f];
            if (side == 1) at.z = -at.z;
            Matrix4x4 p = gwArmPose[o + 2] * Matrix4x4.Translate(at);
            if (f == 0)
            {
                float m = side == 0 ? 1f : -1f;
                Vector3 tx = new Vector3(0.72f, -0.55f, 0.42f * m).normalized, tz = Vector3.ProjectOnPlane(new Vector3(0.52f * m, 0.81f * m, 0.27f), tx).normalized;
                p = gwArmPose[o + 2] * GwBasis(at, tx, Vector3.Cross(tz, tx), tz);
            }
            for (int j = 0; j < 3; j++)
            {
                float bend = f == 0 ? (j == 0 ? 8f : 22f) * curl : f == 1 ? Mathf.Lerp(new[] { 55f, 75f, 45f }[j] * curl, new[] { 12f, 28f, 18f }[j], point) : new[] { 58f, 80f, 48f }[j] * curl;
                p = p * Matrix4x4.Rotate(Quaternion.AngleAxis(f == 0 ? bend : -bend, Vector3.forward));
                gwArmPose[o + 3 + f * 3 + j] = p;
                p = p * Matrix4x4.Translate(new Vector3(kFingerLen[f * 3 + j], 0f, 0f));
            }
        }
        for (int i = 0; i < kArmN; i++) gwArmHas[o + i] = true;
    }
    static Matrix4x4 GwBasis(Vector3 at, Vector3 x, Vector3 y, Vector3 z) => new Matrix4x4(x, y, z, new Vector4(at.x, at.y, at.z, 1f));
}
