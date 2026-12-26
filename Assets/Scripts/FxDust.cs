// Dust and smoke as something with a body (Resources/Fx/DeliriumDust.shader: a smoke simulation lit from six sides).
// Every puff is moved here and all of them drawn as one mesh. What makes it: bullets (FxHits.cs), guns (FxGun.cs), and
// here bodies: one coming down throws it out from under him, by how fast he came; sliding and rolling drag a trail.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    struct Puff
    {
        public Vector3 P, V, Axis, N; // Axis: a jet's way; N: the surface it came off (with D)
        public float D, From, To, Turn, Spin, Life, Age, Drag, Rise, Lit, Soft, Key, First; // First: the frame it starts at (a ball at 0, torn already by 20)
        public int Run;
        public Color32 C;
    }
    readonly List<Puff> puffs = new List<Puff>();
    int PuffMax => OnQuest ? 60 : 300;
    Mesh puffMesh;
    Material puffMat;
    bool puffTried;
    readonly List<Vector3> pfV = new List<Vector3>();
    readonly List<Color32> pfC = new List<Color32>();
    readonly List<Vector4> pfA = new List<Vector4>(), pfB = new List<Vector4>(), pfP = new List<Vector4>(), pfD = new List<Vector4>();
    readonly List<int> pfI = new List<int>();
    static readonly Comparison<Puff> kFarFirst = (a, b) => b.Key.CompareTo(a.Key);
    static readonly int kIdGunLight = Shader.PropertyToID("_GunLight");

    bool PuffReady()
    {
        if (puffTried) return puffMat != null;
        puffTried = true;
        var sh = Shader.Find("Hidden/Delirium/Dust");
        var a = Resources.Load<Texture2D>("Fx/DustA");
        if (sh == null || a == null) { Debug.LogWarning("[Fx] no dust: " + (sh == null ? "its shader" : "Fx/DustA")); return false; }
        puffMat = new Material(sh);
        puffMat.SetTexture("_A", a);
        puffMat.SetTexture("_B", Resources.Load<Texture2D>("Fx/DustB"));
        puffMat.SetTexture("_Flow", Resources.Load<Texture2D>("Fx/DustFlow"));
        puffMesh = new Mesh { name = "dust" };
        puffMesh.MarkDynamic();
        return true;
    }

    // is `p` in the sun? (once, when a puff's made)
    float SunAt(Vector3 p)
    {
        var s = SunLight();
        if (s == null || shadowDistance < 0.5f) return 1f;
        return Physics.Raycast(p, -s.transform.forward, 60f, VrWorldMask(), QueryTriggerInteraction.Ignore) ? 0.12f : 1f;
    }

    // a round puff at `at` going `v`, `from` metres across growing to `to`, on the surface through `on` facing `n`
    void PuffAdd(Vector3 at, Vector3 v, float from, float to, float life, Color c, Vector3 on, Vector3 n, float lit, float drag = 2.6f, float rise = 0.12f, float first = 0f)
    {
        if (!PuffReady()) return;
        if (puffs.Count >= PuffMax) puffs.RemoveAt(0);
        puffs.Add(new Puff
        {
            P = at, V = v, N = n, D = Vector3.Dot(on, n), From = from, To = to, Turn = UnityEngine.Random.Range(0f, 6.283f), Spin = UnityEngine.Random.Range(-0.5f, 0.5f),
            Life = life, Drag = drag, Rise = rise, Lit = lit, First = first, Soft = to * 0.2f, Run = UnityEngine.Random.value < 0.5f ? 0 : 1, C = c,
        });
    }

    // a jet out of a surface, `size` metres tall at its end
    void JetAdd(Vector3 at, Vector3 n, Vector3 way, float size, float life, Color c, float lit)
    {
        if (!PuffReady()) return;
        if (puffs.Count >= PuffMax) puffs.RemoveAt(0);
        puffs.Add(new Puff
        {
            P = at, Axis = way.normalized, N = n, D = Vector3.Dot(at, n), From = size * 0.92f, To = size * 1.08f, Turn = UnityEngine.Random.Range(0f, 6.283f),
            Life = life, Lit = lit, Soft = 0.012f, Run = UnityEngine.Random.value < 0.5f ? 2 : 3, C = c,
        });
    }

    void PuffsUpdate(float dt)
    {
        if (puffs.Count == 0 || cam == null) return;
        Vector3 eye = cam.transform.position;
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life) { puffs.RemoveAt(i); continue; }
            if (p.Run < 2)
            {
                // (slowed to the air's own way: smoke leans with the wind)
                p.V = Vector3.Lerp(airWind * (p.Rise > 0f ? 0.45f : 0f), p.V, Mathf.Exp(-p.Drag * dt));
                p.V.y += p.Rise * dt;
                p.P += p.V * dt;
                p.Turn += p.Spin * dt * Mathf.Exp(-p.Age * 1.5f);
            }
            p.Key = (p.P - eye).sqrMagnitude;
            puffs[i] = p;
        }
        int n = puffs.Count;
        if (n == 0) return;
        puffs.Sort(kFarFirst); // (they're see-through: the far ones first)
        pfV.Clear(); pfC.Clear(); pfA.Clear(); pfB.Clear(); pfP.Clear(); pfD.Clear(); pfI.Clear();
        for (int i = 0; i < n; i++)
        {
            var p = puffs[i];
            float k = p.Age / p.Life;
            // quick at first, then slower and slower (the frames and the size both)
            float fr = p.First + (63f - p.First) * Mathf.Pow(k, 0.62f), size = Mathf.Lerp(p.From, p.To, 1f - (1f - k) * (1f - k) * (1f - k));
            var c = p.C;
            // (a round puff's simulation starts as a ball with a hard edge: it comes in over its first moments)
            float a = c.a * (p.Run < 2 ? Mathf.Clamp01(p.Age / 0.07f + 0.15f) : 1f) * Mathf.Clamp01((1f - k) * 3.5f);
            c.a = (byte)a;
            var b = new Vector4(size, p.Turn, p.Lit, Mathf.Max(p.Soft, 0.004f));
            var pl = new Vector4(p.N.x, p.N.y, p.N.z, p.D);
            int o = pfV.Count;
            for (int q = 0; q < 4; q++)
            {
                pfV.Add(p.P);
                pfC.Add(c);
                pfA.Add(new Vector4(q == 0 || q == 3 ? -1f : 1f, q < 2 ? -1f : 1f, fr, p.Run));
                pfB.Add(b);
                pfP.Add(pl);
                pfD.Add(p.Axis);
            }
            pfI.Add(o); pfI.Add(o + 1); pfI.Add(o + 2); pfI.Add(o); pfI.Add(o + 2); pfI.Add(o + 3);
        }
        puffMesh.Clear();
        puffMesh.SetVertices(pfV);
        puffMesh.SetColors(pfC);
        puffMesh.SetUVs(0, pfA);
        puffMesh.SetUVs(1, pfB);
        puffMesh.SetUVs(2, pfP);
        puffMesh.SetUVs(3, pfD);
        puffMesh.SetTriangles(pfI, 0, false);
        puffMesh.bounds = new Bounds(eye, Vector3.one * 600f);
        Graphics.DrawMesh(puffMesh, Matrix4x4.identity, puffMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }

    // ------------------------------------------------------------------ bodies
    // the bone at the start of each of Delirium's parts and the one at its end (the part's middle between them)
    static readonly (string a, string b, float r)[] kDustParts =
    {
        ("Hips", "Spine", 0.15f), ("LeftUpLeg", "LeftLeg", 0.085f), ("LeftLeg", "LeftFoot", 0.06f), ("LeftFoot", null, 0.05f),
        ("RightUpLeg", "RightLeg", 0.085f), ("RightLeg", "RightFoot", 0.06f), ("RightFoot", null, 0.05f),
        ("Spine", "Spine1", 0.15f), ("Spine1", "Spine2", 0.15f), ("Spine2", "Spine3", 0.15f), ("Spine3", "Neck", 0.14f), ("Neck", "Head", 0.075f), ("Head", null, 0.1f),
        ("LeftShoulder", "LeftArm", 0.065f), ("LeftArm", "LeftForeArm", 0.055f), ("LeftForeArm", "LeftHand", 0.045f), ("LeftHand", null, 0.04f),
        ("RightShoulder", "RightArm", 0.065f), ("RightArm", "RightForeArm", 0.055f), ("RightForeArm", "RightHand", 0.045f), ("RightHand", null, 0.04f),
    };

    class Trail
    {
        public readonly Vector3[] Was = new Vector3[21];
        public readonly float[] Run = new float[21];
        public bool Has;
        public float HitAt;
        public int[] Touch;     // what each part touches (null: he's on his clips), as of StAt's frame (Sounds.cs)
        public bool Upright, Wet;
        public int StAt = -1;
        public float Budget;
    }
    readonly Dictionary<Man, Trail> trails = new Dictionary<Man, Trail>();

    static bool DustPart(Man m, int k, out Vector3 p)
    {
        p = default;
        if (k < 0 || k >= kDustParts.Length) return false;
        Transform a = m.Body.Bone(kDustParts[k].a), b = kDustParts[k].b != null ? m.Body.Bone(kDustParts[k].b) : null;
        if (a == null) return false;
        p = b != null ? (a.position + b.position) * 0.5f : a.position;
        return true;
    }

    static readonly RaycastHit[] dustHits = new RaycastHit[12];
    // the world's surface under `p` (not a body on it)
    static bool GroundUnder(Vector3 p, float reach, out RaycastHit hit)
    {
        hit = default;
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.15f, Vector3.down, dustHits, reach + 0.15f, VrWorldMask(), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = dustHits[i];
            var rb = h.collider.attachedRigidbody;
            if (h.distance >= best || (rb != null && !rb.isKinematic) || h.collider.transform.root.name.Contains("ragdoll")) continue;
            best = h.distance;
            hit = h;
        }
        return best < float.MaxValue;
    }

    // he came down on part `k` at `speed`: a ring of it out from under him, more of it behind a slanting fall
    void BodyFell(Man m, int k, float speed, Vector3 vel)
    {
        if (!DustPart(m, k, out Vector3 p) || !GroundUnder(p, 0.6f, out var g)) return;
        var t = TrailOf(m);
        if (Time.time - t.HitAt < 0.12f) return;
        t.HitAt = Time.time;
        DustRing(g.point, g.normal, SurfOf(g.collider, g.triangleIndex, out Color own), own, Mathf.InverseLerp(1.8f, 9f, speed), Vector3.ProjectOnPlane(vel, g.normal));
        if (speed > 5.5f && k != 3 && k != 6) Kick(at: g.point, much: Mathf.InverseLerp(5f, 14f, speed) * 0.3f, reach: 9f);
    }

    // how much dust a surface gives, and its colour
    static float Dusty(Surf s) => s == Surf.Earth ? 1.15f : s == Surf.Stone ? 1f : s == Surf.Wood ? 0.6f : s == Surf.Cloth ? 0.55f : s == Surf.Metal ? 0.3f : s == Surf.Glass ? 0.2f : 0f;
    static Color DustColour(Surf s, Color own, float alpha)
    {
        Color c = s == Surf.Earth ? new Color(0.56f, 0.46f, 0.35f) : s == Surf.Wood ? new Color(0.72f, 0.62f, 0.50f) : s == Surf.Water ? new Color(0.93f, 0.97f, 1f) : new Color(0.76f, 0.72f, 0.66f);
        // (paler than what it's off, a little of its colour)
        c = Color.Lerp(c, Color.Lerp(own, Color.white, 0.32f), s == Surf.Water ? 0f : 0.55f);
        c.a = Mathf.Clamp01(alpha);
        return c;
    }

    // k: 0 a stumble, 1 a fall from high up
    void DustRing(Vector3 at, Vector3 n, Surf s, Color own, float k, Vector3 along)
    {
        float d = Dusty(s);
        if (d <= 0f || !PuffReady()) return;
        float lit = SunAt(at + n * 0.3f);
        int count = Mathf.RoundToInt(Mathf.Lerp(4f, OnQuest ? 8f : 13f, k) * Mathf.Lerp(0.6f, 1f, d));
        float turn = UnityEngine.Random.Range(0f, 360f), wide = Mathf.Lerp(0.42f, 1.35f, k), life = Mathf.Lerp(0.75f, 1.7f, k);
        Vector3 x = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        along = Vector3.ClampMagnitude(along * 0.22f, 1.6f);
        for (int i = 0; i < count; i++)
        {
            Vector3 way = Quaternion.AngleAxis(turn + (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * 360f / count, n) * x;
            float r = UnityEngine.Random.Range(0.6f, 1.25f);
            Vector3 v = way * Mathf.Lerp(0.9f, 4.2f, k) * r + n * UnityEngine.Random.Range(0.15f, 0.55f) * Mathf.Lerp(0.6f, 1.8f, k) + along;
            float size = wide * UnityEngine.Random.Range(0.6f, 1.3f);
            PuffAdd(at + way * 0.16f + n * size * 0.16f, v, size * 0.5f, size, life * UnityEngine.Random.Range(0.7f, 1.2f), DustColour(s, own, d * Mathf.Lerp(0.28f, 0.72f, k) * UnityEngine.Random.Range(0.55f, 1.15f)), at, n, lit, 3.6f, 0.06f, UnityEngine.Random.Range(12f, 24f));
        }
        // and what hangs over the place a while
        if (k > 0.35f) PuffAdd(at + n * wide * 0.3f, n * 0.5f + along * 0.5f, wide * 0.7f, wide * 1.7f, life * 1.6f, DustColour(s, own, d * 0.26f * k), at, n, lit, 2f, 0.08f, 18f);
    }

    Trail TrailOf(Man m)
    {
        if (!trails.TryGetValue(m, out var t)) trails[m] = t = new Trail();
        return t;
    }

    // (each frame) what drags along the ground leaves dust behind it
    void BodyDust(float dt)
    {
        if (dt <= 0f) return;
        if (trails.Count > men.Count + 6)
        {
            var gone = new List<Man>();
            foreach (var k in trails.Keys) if (!men.Contains(k)) gone.Add(k);
            foreach (var k in gone) trails.Remove(k);
        }
        Vector3 eye = cam.transform.position;
        foreach (var m in men)
        {
            if (m?.Body?.Hips == null) continue;
            var t = TrailOf(m);
            t.Budget = Mathf.Min(t.Budget + dt * (OnQuest ? 12f : 26f), 5f);
            if (m.Rising || (m.Body.Hips.position - eye).sqrMagnitude > 45f * 45f || (m.Hero && riding)) { t.Has = false; continue; }
            // (his state as Contacts had it this frame: it isn't cheap to ask for)
            bool doll = t.StAt == Time.frameCount && t.Touch != null, upright = doll && t.Upright;
            if (doll && t.Wet) { t.Has = false; continue; }
            for (int k = 0; k < 21; k++)
            {
                // on his clips only the hips and chest are looked at (a slide, a dive's landing)
                if (!doll && k != 0 && k != 9) continue;
                if (doll && k >= t.Touch.Length) break;
                if (!DustPart(m, k, out Vector3 p)) continue;
                Vector3 was = t.Was[k];
                t.Was[k] = p;
                if (!t.Has) continue;
                if (doll && t.Touch[k] == 0) continue;
                Vector3 go = p - was;
                go.y = 0f;
                float far = go.magnitude, speed = far / dt;
                bool foot = k == 3 || k == 6;
                if (far > 1.5f || speed < (foot && upright ? 2.6f : 1.4f)) continue;
                t.Run[k] += far;
                if (t.Run[k] < 0.2f || t.Budget < 1f) continue;
                t.Run[k] = UnityEngine.Random.Range(-0.08f, 0.05f);
                if (!GroundUnder(p, doll ? 0.45f : 0.38f, out var g)) continue;
                t.Budget -= 1f;
                var s = SurfOf(g.collider, g.triangleIndex, out Color own);
                float d = Dusty(s), big = Mathf.Clamp01((speed - 1f) / 7f) * (foot ? 0.6f : 1f);
                if (d <= 0f) continue;
                float size = Mathf.Lerp(0.22f, 0.75f, big) * UnityEngine.Random.Range(0.8f, 1.25f);
                PuffAdd(g.point + g.normal * size * 0.18f + Rnd(0.05f), go / dt * 0.2f + g.normal * UnityEngine.Random.Range(0.15f, 0.5f) + Rnd(0.25f), size * 0.4f, size, Mathf.Lerp(0.6f, 1.35f, big) * UnityEngine.Random.Range(0.8f, 1.2f),
                    DustColour(s, own, d * Mathf.Lerp(0.2f, 0.52f, big) * UnityEngine.Random.Range(0.6f, 1.15f)), g.point, g.normal, SunAt(g.point + g.normal * 0.2f), 2.8f, 0.06f, UnityEngine.Random.Range(12f, 22f));
                // a scrape: sparks off metal are the bike's; off stone a crumb now and then
                if (big > 0.35f && s != Surf.Metal && s != Surf.Glass && UnityEngine.Random.value < 0.35f) Chips(g.point, g.normal, go.normalized * 2f + g.normal, s, own, 1, 0.55f);
            }
            t.Has = true;
        }
    }

    // on his feet from a jump, or a wheel's or a chest's landing (each Sfx.Land: Sounds.cs)
    void FxLanded(Vector3 at, float loud)
    {
        if (cam == null || !GroundUnder(at + Vector3.up * 0.3f, 1.3f, out var g)) return;
        DustRing(g.point, g.normal, SurfOf(g.collider, g.triangleIndex, out Color own), own, Mathf.Clamp01(loud * 0.3f), Vector3.zero);
    }
}
