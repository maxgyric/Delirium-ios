// Blood that lies (drawn by Hidden/Delirium/BloodMark). A drop leaves the mark its fall makes: a round scalloped one
// straight down, a long one with a tail the way it went at a slant. Where drops keep falling a pool gathers: it takes
// them in, ringing, and creeps out over the floor, its edge held here and let go there. On a wall blood runs: a fat drop
// going down it by fits and starts, wandering, a thin trail behind. All of it dries, thin parts first.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class MarkInfo
    {
        public Vector3 Normal;
        public float Size;              // m across (a pool's: what it's growing to)
        public bool Pool, Hole;
        public float Shown, Seed, Made; // (a pool) how big it's got; when it was last wet
        public int Cell;                // which of the atlas' marks
        public Vector2 Quad;
        public Vector4 Ring;            // the last drop into it (its shader's _Ring)
        public bool Grew, Wet;          // (Wet: blood fell in it: not drying now)
        public Vector4 Off;             // (a pool) where on the floor its middle is
        public int Id;                  // (a pool) its number: made one after another
        public GameObject G;
        public bool Near;               // (working: it or one beside it changed)
        public Transform T, On;         // its own, and what it's on (null: the world)
        public Vector3 At;              // where it is (one on something that moves: as of this frame)
    }
    readonly Dictionary<GameObject, MarkInfo> fxMarkInfo = new Dictionary<GameObject, MarkInfo>();
    const float kPoolMax = 1.7f;
    static readonly int kIdKind = Shader.PropertyToID("_Kind"), kIdCell = Shader.PropertyToID("_Cell"), kIdRadius = Shader.PropertyToID("_Radius"),
        kIdLen = Shader.PropertyToID("_Len"), kIdAge0 = Shader.PropertyToID("_Age0"), kIdDry = Shader.PropertyToID("_Dry"), kIdSeed = Shader.PropertyToID("_Seed"),
        kIdQuad = Shader.PropertyToID("_Quad"), kIdRing = Shader.PropertyToID("_Ring"), kIdMode = Shader.PropertyToID("_Mode"), kIdNoise = Shader.PropertyToID("_Noise"),
        kIdLobe = Shader.PropertyToID("_Lobe"), kIdOff = Shader.PropertyToID("_Off"), kIdLobeAge = Shader.PropertyToID("_LobeAge"),
        kIdLobes = Shader.PropertyToID("_Lobes"), kIdOwn = Shader.PropertyToID("_Own");
    const int kLobes = 16; // (as many as its shader takes)
    readonly Vector4[] lobeProps = new Vector4[kLobes], lobeAges = new Vector4[kLobes], ringProps = new Vector4[4];
    readonly List<MarkInfo> pools = new List<MarkInfo>(), beside = new List<MarkInfo>();
    int poolIds;
    MaterialPropertyBlock markBlock;

    // ------------------------------------------------------------------ materials
    // one of the blood's shaders (Resources/Blood) with its textures; null if it isn't there
    static Material BloodMat(string shader, float mode)
    {
        var sh = Shader.Find("Hidden/Delirium/" + shader);
        var noise = Resources.Load<Texture2D>("Blood/BloodNoise");
        if (sh == null || noise == null) { Debug.LogWarning("[Blood] no " + shader); return null; }
        var m = new Material(sh);
        if (shader == "BloodMark")
        {
            m.SetFloat(kIdKind, mode);
            m.mainTexture = Resources.Load<Texture2D>("Blood/BloodMarks");
            m.SetTexture(kIdNoise, noise);
            // (a pool over the drops it's come over, runs over the marks they come from)
            m.renderQueue = 2990 + (mode == 0f ? 0 : mode == 1f ? 1 : 2);
        }
        else
        {
            m.SetFloat(kIdMode, mode);
            m.mainTexture = noise;
        }
        return m;
    }

    // what its shader needs to draw a mark as it is now
    void BloodProps(GameObject g, MarkInfo mi)
    {
        if (markBlock == null) markBlock = new MaterialPropertyBlock();
        markBlock.Clear();
        markBlock.SetFloat(kIdCell, mi.Cell);
        markBlock.SetFloat(kIdSeed, mi.Seed);
        markBlock.SetFloat(kIdAge0, mi.Made);
        markBlock.SetFloat(kIdDry, mi.Pool ? 170f : 45f);
        markBlock.SetVector(kIdQuad, mi.Quad);
        g.GetComponent<MeshRenderer>().SetPropertyBlock(markBlock);
    }

    // (FxMark, for a blood mark just put down)
    void BloodMarkMade(GameObject g, MarkInfo mi)
    {
        mi.Seed = Random.value * 7f;
        mi.Made = Time.time;
        mi.Ring = new Vector4(0f, 0f, -100f, 0f);
        mi.Quad = Vector2.one * mi.Size;
        if (mi.Pool)
        {
            // its quad turned the same way for every pool on this floor, so the floor's unevenness is one for all of them
            Vector3 n = mi.Normal;
            var tr = g.transform;
            tr.rotation = Quaternion.LookRotation(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up);
            // (its noise comes round every 2 m)
            mi.Off = new Vector4(Mathf.Repeat(Vector3.Dot(tr.position, tr.right), 2f), Mathf.Repeat(Vector3.Dot(tr.position, tr.up), 2f), 0f, 0f);
            mi.Id = ++poolIds;
            mi.G = g;
            mi.Shown = 0.004f; // (it comes up from nothing)
            mi.Grew = true;
            PoolProps(mi);
            return;
        }
        BloodProps(g, mi);
    }

    // a pool as it is now: its quad big enough for its part, and in its shader all the pools round it (they're one surface)
    void PoolProps(MarkInfo mi)
    {
        var tr = mi.G.transform;
        float quad = 2f * (mi.Shown * 0.45f * 1.75f + 0.045f);
        tr.localScale *= quad / Mathf.Max(mi.Quad.x, 1e-4f);
        mi.Quad = Vector2.one * quad;
        Vector3 x = tr.right, y = tr.up, at = tr.position;
        beside.Clear();
        beside.Add(mi);
        foreach (var o in pools)
            if (o != mi && PoolsMeet(mi, o)) beside.Add(o);
        // too many: the nearest
        while (beside.Count > kLobes)
        {
            int far = 1;
            float most = -1f;
            for (int i = 1; i < beside.Count; i++)
            {
                float d = (beside[i].G.transform.position - at).magnitude - beside[i].Shown * 0.45f;
                if (d > most) { most = d; far = i; }
            }
            beside.RemoveAt(far);
        }
        beside.Sort((p, q) => p.Id.CompareTo(q.Id)); // (the same order for all of them: the same surface)
        for (int i = 0; i < 4; i++) ringProps[i] = new Vector4(0f, 0f, -100f, 0f);
        int own = 0;
        for (int i = 0; i < kLobes; i++)
        {
            if (i >= beside.Count) { lobeProps[i] = lobeAges[i] = Vector4.zero; continue; }
            var o = beside[i];
            if (o == mi) own = i;
            Vector3 to = o.G.transform.position - at;
            float ox = Vector3.Dot(to, x), oy = Vector3.Dot(to, y);
            lobeProps[i] = new Vector4(ox, oy, o.Shown * 0.45f, o.Id % 64);
            lobeAges[i] = new Vector4(o.Made, 0f, 0f, 0f);
            // its last ring, if it's among the four newest
            int old = 0;
            for (int k = 1; k < 4; k++) if (ringProps[k].z < ringProps[old].z) old = k;
            if (o.Ring.z > ringProps[old].z) ringProps[old] = new Vector4(o.Ring.x + ox, o.Ring.y + oy, o.Ring.z, o.Ring.w);
        }
        if (markBlock == null) markBlock = new MaterialPropertyBlock();
        markBlock.Clear();
        markBlock.SetVector(kIdQuad, mi.Quad);
        markBlock.SetVector(kIdOff, mi.Off);
        markBlock.SetFloat(kIdSeed, 1.3f);
        markBlock.SetFloat(kIdDry, 170f);
        markBlock.SetVectorArray(kIdLobe, lobeProps);
        markBlock.SetVectorArray(kIdLobeAge, lobeAges);
        markBlock.SetVectorArray(kIdRing, ringProps);
        markBlock.SetFloat(kIdLobes, beside.Count);
        markBlock.SetFloat(kIdOwn, own);
        mi.G.GetComponent<MeshRenderer>().SetPropertyBlock(markBlock);
    }

    // near enough, on the same floor, to change each other's edges
    static bool PoolsMeet(MarkInfo a, MarkInfo b)
    {
        if (Vector3.Dot(a.Normal, b.Normal) < 0.98f || a.T == null || b.T == null) return false;
        Vector3 to = b.At - a.At;
        if (a.On != b.On) return false;
        float r = (a.Shown + b.Shown) * 0.45f * 1.6f + 0.13f;
        return to.sqrMagnitude < r * r && Mathf.Abs(Vector3.Dot(to, a.Normal)) < 0.03f;
    }

    // a mark of the atlas' (its rows of 4: straight drops, slanted ones, spatters 2 + 2 slanted, a spurt, a cast-off, a
    // smear, a splat), its up along `along` (zero: any way), `stretch` times as long as wide
    GameObject BloodMark(int cell, Vector3 at, Vector3 normal, float size, Vector3 along, float stretch, Collider on)
    {
        if (fx?.Splat == null) return null;
        var g = FxMark(fx.Splat, at, normal, size, Color.white, on);
        if (g == null || !fxMarkInfo.TryGetValue(g, out var mi)) return g;
        mi.Cell = cell;
        along = Vector3.ProjectOnPlane(along, normal);
        if (along.sqrMagnitude > 1e-6f) g.transform.rotation = Quaternion.LookRotation(normal, along);
        if (stretch != 1f)
        {
            var sc = g.transform.localScale;
            g.transform.localScale = new Vector3(sc.x, sc.y * stretch, sc.z);
            mi.Quad = new Vector2(size, size * stretch);
        }
        BloodProps(g, mi);
        return g;
    }

    // what flew out of him the way `dir` onto the wall behind him, and its runs
    void BloodOnWall(Vector3 from, Vector3 dir, float amount)
    {
        if (!Physics.Raycast(from, dir, out var hit, 2.8f, VrWorldMask(), QueryTriggerInteraction.Ignore) || !FxCanMark(hit.collider)) return;
        // further off: wider, thinner
        float size = Random.Range(0.55f, 0.85f) * Mathf.Sqrt(amount) * Mathf.Lerp(0.7f, 1.25f, hit.distance / 2.8f);
        float square = Mathf.Abs(Vector3.Dot(hit.normal, dir.normalized));
        Vector3 along = Vector3.ProjectOnPlane(dir, hit.normal);
        if (square < 0.72f && along.sqrMagnitude > 1e-4f)
        {
            along.Normalize();
            float st = Mathf.Clamp(0.8f / Mathf.Max(square, 0.3f), 1f, 1.8f);
            BloodMark(Random.Range(10, 12), hit.point + along * (size * st * 0.26f), hit.normal, size, along, st, hit.collider);
        }
        else BloodMark(Random.Range(8, 10), hit.point, hit.normal, size, Vector3.zero, 1f, hit.collider);
        if (amount > 1.2f || Random.value < 0.35f) BloodMark(15, hit.point + Vector3.ProjectOnPlane(Rnd(0.1f), hit.normal), hit.normal, size * 0.5f, Vector3.zero, 1f, hit.collider);
        FxRunsFrom(hit.point, hit.normal, size * 0.5f, hit.collider);
    }

    // ------------------------------------------------------------------ a drop lands
    // at `at` on `on`, going `vel`; `big`: how much of it (1 a drop); `pool`: onto the floor where it keeps coming
    void FxDropLanded(Vector3 at, Vector3 normal, Collider on, Vector3 vel, float big, bool pool)
    {
        if (fx?.Pool == null) return;
        bool floor = normal.y > 0.6f;
        // blood near it already, lying the same way: a pool takes it in; two drops in one place start one
        GameObject best = null, drip = null;
        MarkInfo bestInfo = null;
        Vector2 bestAt = default;
        float bestD = 0.03f;
        foreach (var kv in fxMarkInfo)
        {
            var g = kv.Key;
            var mi = kv.Value;
            if (mi.Hole || Vector3.Dot(mi.Normal, normal) < 0.85f) continue;
            if (mi.On != null) mi.At = mi.T.position;
            Vector3 to = at - mi.At;
            // (far from it, or not on the same surface: nearly all of them)
            float reach = mi.Pool ? mi.Shown * 0.45f + 0.04f : mi.Size;
            if (Mathf.Abs(Vector3.Dot(to, normal)) > 0.05f || to.sqrMagnitude > reach * reach + 0.0026f) continue;
            if (g == null || !g.activeInHierarchy) continue;
            if (mi.Pool)
            {
                var tr = g.transform;
                var p = new Vector2(Vector3.Dot(to, tr.right), Vector3.Dot(to, tr.up));
                float d = p.magnitude - mi.Shown * 0.45f;
                if (d < bestD) { bestD = d; best = g; bestInfo = mi; bestAt = p; }
            }
            else if (floor && mi.Cell < 8 && Vector3.ProjectOnPlane(to, normal).magnitude < mi.Size * 0.4f) drip = g;
        }
        float speed = vel.magnitude;
        if (best != null)
        {
            // a drop's worth of area (about a 5 cm disc), more slowly the bigger the pool is
            float all = bestInfo.Size, add = 0.0028f * big / (1f + all * all * 1.5f);
            // at its edge now and then a new one, beside it and one with it: so it spreads the way the blood falls
            if (floor && bestD > -0.012f && bestInfo.Shown > 0.13f && Random.value < 0.35f)
                FxMark(fx.Pool, at, normal, Mathf.Sqrt(add) * 1.2f, Color.white, on);
            else if (all < kPoolMax) bestInfo.Size = Mathf.Sqrt(all * all + add);
            // its rings
            bestInfo.Ring = new Vector4(bestAt.x, bestAt.y, Time.time, Mathf.Clamp(speed * 0.3f, 0.25f, 1f));
            bestInfo.Wet = bestInfo.Grew = true;
            if (!floor && Random.value < 0.25f) FxRun(at, normal, on, 0.011f + 0.007f * Random.value, 0.15f + 0.3f * Random.value);
            if (floor && speed > 2.5f && bestInfo.Size > 0.12f) DropSplash(at, normal, vel, 0.11f + 0.05f * big);
            return;
        }
        if (pool || drip != null)
        {
            FxMark(fx.Pool, at, normal, Random.Range(0.06f, 0.085f) * Mathf.Sqrt(big), Color.white, on);
            return;
        }
        // its own mark: rounder the squarer it hit
        float square = speed > 0.1f ? Mathf.Abs(Vector3.Dot(vel / speed, normal)) : 1f;
        float size = Random.Range(0.034f, 0.075f) * Mathf.Sqrt(big);
        if (Random.value < 0.12f) size *= 1.5f;
        if (square > 0.74f) BloodMark(Random.Range(0, 4), at, normal, size, Vector3.zero, 1f, on);
        else
        {
            Vector3 along = Vector3.ProjectOnPlane(vel, normal).normalized;
            float st = Mathf.Clamp(0.62f / Mathf.Max(square, 0.2f), 0.9f, 2.4f);
            BloodMark(Random.Range(4, 8), at + along * (size * st * 0.2f), normal, size * 1.35f, along, st, on);
        }
        if (floor) { if (speed > 3f && Random.value < 0.5f) DropSplash(at, normal, vel, 0.07f * Mathf.Sqrt(big)); }
        else if (Random.value < 0.3f) FxRun(at, normal, on, 0.007f + 0.007f * Random.value * big, 0.08f + 0.35f * Random.value * big);
    }

    // where a drop hits hard: a tiny crown, a few specks off it
    void DropSplash(Vector3 at, Vector3 normal, Vector3 vel, float scale)
    {
        if (bursts.Count < (OnQuest ? 5 : 16)) BloodBurst(Splash.Crown, at, normal, Vector3.zero, scale);
        Vector3 on = Vector3.ProjectOnPlane(vel, normal) * 0.25f;
        for (int i = 0; i < 3; i++)
            Emit(fx.Micro, P(at + normal * 0.006f, on + normal * Random.Range(0.5f, 1.3f) + Rnd(0.55f), Random.Range(0.004f, 0.009f), Random.Range(0.12f, 0.24f), kBlood));
    }

    // (each frame) the pools creep out to what they've taken in; nothing of them ever moves or jumps, it only grows
    void PoolsUpdate()
    {
        float dt = Time.deltaTime, k = 1f - Mathf.Exp(-dt * 1.4f);
        bool any = false;
        pools.Clear();
        foreach (var kv in fxMarkInfo)
        {
            var mi = kv.Value;
            if (!mi.Pool || kv.Key == null) continue;
            if (mi.On != null) mi.At = mi.T.position;
            pools.Add(mi);
            mi.Near = mi.Grew || mi.Wet;
            if (!mi.Near) continue;
            any = true;
            mi.Grew = mi.Size - mi.Shown > 0.001f;
            if (mi.Grew) mi.Shown += (mi.Size - mi.Shown) * k;
            // (wet again, not all at once)
            if (mi.Wet)
            {
                mi.Made = Mathf.MoveTowards(mi.Made, Time.time - 2f, dt * 30f);
                if (Time.time - mi.Made < 4f) mi.Wet = false;
            }
        }
        if (!any) return;
        MarkInfo under = null, over = null;
        foreach (var a in pools)
        {
            bool now = a.Near;
            foreach (var b in pools)
            {
                if (b == a || !b.Near || !PoolsMeet(a, b)) continue;
                now = true;
                // one wholly under another, deep in it: nothing of it shows any more
                float d = (a.At - b.At).magnitude;
                if (under == null && d + a.Shown * 0.45f * 1.6f + 0.07f < b.Shown * 0.45f * 0.6f) { under = a; over = b; }
            }
            if (now) PoolProps(a);
        }
        if (under != null)
        {
            over.Size = Mathf.Min(kPoolMax, Mathf.Sqrt(over.Size * over.Size + under.Size * under.Size));
            over.Grew = true;
            fxMarks.Remove(under.G);
            fxMarkInfo.Remove(under.G);
            Destroy(under.G);
        }
    }

    // a spatter on a wall: a few runs down from it
    void FxRunsFrom(Vector3 at, Vector3 normal, float size, Collider on)
    {
        if (normal.y > 0.6f || normal.y < -0.6f) return; // (a floor, a ceiling)
        int n = Random.Range(1, OnQuest ? 3 : 5);
        Vector3 side = Vector3.Cross(normal, Vector3.up);
        if (side.sqrMagnitude < 1e-4f) return;
        side.Normalize();
        for (int i = 0; i < n; i++)
            FxRun(at + side * Random.Range(-0.35f, 0.35f) * size - Vector3.up * size * 0.1f, normal, on, 0.010f + 0.018f * Random.value * Mathf.Min(size * 2f, 1f), (0.3f + 0.9f * Random.value) * Mathf.Clamp(size * 2f, 0.4f, 1.5f));
    }

    // ------------------------------------------------------------------ runs down walls
    class Run { public GameObject G; public MeshRenderer R; public float Born, Length, Width, Tau, Seed; public bool Done; }
    readonly List<Run> fxRuns = new List<Run>();
    int fxRunNext;
    Mesh fxRunMesh;
    int MaxRuns => OnQuest ? 24 : 60;

    // from `at` down the wall, `width` thick, to come `length` in the end
    void FxRun(Vector3 at, Vector3 normal, Collider on, float width, float length)
    {
        if (fx?.Run == null) return;
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, normal);
        if (down.sqrMagnitude < 0.04f) return; // (a floor: nothing runs)
        down.Normalize();
        if (fxRunMesh == null)
        {
            // pivot at its top
            fxRunMesh = new Mesh { name = "run" };
            fxRunMesh.vertices = new[] { new Vector3(-0.5f, -1f, 0f), new Vector3(0.5f, -1f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 0f) };
            fxRunMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            fxRunMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            fxRunMesh.RecalculateBounds();
        }
        Run r = null;
        fxRuns.RemoveAll(x => x.G == null);
        if (fxRuns.Count < MaxRuns)
        {
            var g = new GameObject("Run");
            g.AddComponent<MeshFilter>().sharedMesh = fxRunMesh;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = fx.Run;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            r = new Run { G = g, R = mr };
            fxRuns.Add(r);
        }
        else
        {
            fxRunNext = (fxRunNext + 1) % fxRuns.Count;
            r = fxRuns[fxRunNext];
        }
        r.Born = Time.time;
        r.Length = length;
        r.Width = width;
        r.Tau = Random.Range(2.5f, 6f);
        r.Seed = Random.value * 7f;
        r.Done = false;
        // its quad: all the way it will come, with room for it to wander (the shader draws how far it is)
        var t = r.G.transform;
        t.SetParent(null, false);
        t.SetPositionAndRotation(at + normal * 0.007f, Quaternion.LookRotation(normal, -down));
        t.localScale = new Vector3(width * 7f, length + width, 1f);
        Transform parent = on != null && on.attachedRigidbody != null && on.attachedRigidbody.isKinematic ? on.transform : null;
        if (parent != null) t.SetParent(parent, true);
        RunProps(r, 0.001f);
    }

    void RunProps(Run r, float len)
    {
        if (markBlock == null) markBlock = new MaterialPropertyBlock();
        markBlock.Clear();
        markBlock.SetFloat(kIdRadius, r.Width);
        markBlock.SetFloat(kIdLen, len);
        markBlock.SetFloat(kIdSeed, r.Seed);
        markBlock.SetFloat(kIdAge0, r.Born);
        markBlock.SetFloat(kIdDry, 60f);
        markBlock.SetVector(kIdQuad, new Vector4(r.Width * 7f, r.Length + r.Width, 0f, 0f));
        r.R.SetPropertyBlock(markBlock);
    }

    // (each frame) the runs that are still running: on by fits and starts, slower as they go
    void FxRunsUpdate()
    {
        float now = Time.time;
        foreach (var r in fxRuns)
        {
            if (r.Done || r.G == null) continue;
            float t = now - r.Born;
            float going = Mathf.Max(0f, t + 0.42f * (Mathf.Sin(t * 2.3f + r.Seed) - Mathf.Sin(r.Seed)));
            RunProps(r, r.Length * (1f - Mathf.Exp(-going / r.Tau)));
            if (t > r.Tau * 4f) r.Done = true;
        }
    }

    void FxRunsClear()
    {
        foreach (var r in fxRuns) if (r.G != null) Destroy(r.G);
        fxRuns.Clear();
        fxRunNext = 0;
    }
}
