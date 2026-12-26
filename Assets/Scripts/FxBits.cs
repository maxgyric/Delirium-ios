// Small hard things: spent cases that ring, roll and lie where they fell, chips of stone, splinters, clods, glass. Each
// falls, bounces and settles by itself (a ray along its way, only while it moves); all drawn as one mesh.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    enum BitKind { Case, RifleCase, Hull, Chip0, Chip1, Chip2, Splinter, Count }
    class BitShape { public Vector3[] V, N; public Color32[] C; public int[] T; }
    struct Bit
    {
        public Vector3 P, V, W, S; // where, speed, spin (rad/s), size (m)
        public Quaternion Q;
        public BitKind K;
        public float Age, Life, R, Smoke; // Smoke: seconds more it trails smoke
        public bool Still, Rang;
        public Color32 C;
    }
    BitShape[] bitShapes;
    readonly List<Bit> bits = new List<Bit>();
    int BitMax => OnQuest ? 70 : 190;
    Mesh bitMesh;
    Material bitMat;
    float bitRang;
    readonly List<Vector3> btV = new List<Vector3>(), btN = new List<Vector3>();
    readonly List<Color32> btC = new List<Color32>();
    readonly List<int> btI = new List<int>();

    bool BitsReady()
    {
        if (bitShapes != null) return bitMat != null;
        bitShapes = new BitShape[(int)BitKind.Count];
        var brass = new Color(0.86f, 0.62f, 0.27f, 1f);
        var dark = new Color(0.10f, 0.08f, 0.06f, 0.4f);
        // (radius, along; its length 1)
        bitShapes[(int)BitKind.Case] = BitLathe(new[] { V2(0f, 0f), V2(.26f, 0f), V2(.26f, .06f), V2(.215f, .09f), V2(.25f, .15f), V2(.245f, 1f), V2(.20f, 1f), V2(.19f, .55f), V2(0f, .5f) }, 6, brass, dark, 0.55f);
        bitShapes[(int)BitKind.RifleCase] = BitLathe(new[] { V2(0f, 0f), V2(.148f, 0f), V2(.148f, .035f), V2(.12f, .05f), V2(.142f, .09f), V2(.132f, .70f), V2(.092f, .82f), V2(.09f, 1f), V2(.07f, 1f), V2(.06f, .8f), V2(0f, .75f) }, 8, brass, dark, 0.95f);
        var red = new Color(0.62f, 0.07f, 0.05f, 0.05f);
        bitShapes[(int)BitKind.Hull] = BitLathe(new[] { V2(0f, 0f), V2(.175f, 0f), V2(.175f, .035f), V2(.155f, .05f), V2(.158f, .24f), V2(.150f, .25f), V2(.150f, 1f), V2(.125f, 1f), V2(.12f, .5f), V2(0f, .45f) }, 7, red, dark, 0.55f);
        var gold = (Color32)new Color(0.86f, 0.66f, 0.30f, 1f);
        var hull = bitShapes[(int)BitKind.Hull];
        for (int i = 0; i < hull.V.Length; i++) if (hull.V[i].z + 0.5f < 0.243f) hull.C[i] = gold;
        var rnd = new System.Random(3);
        for (int k = 0; k < 3; k++) bitShapes[(int)BitKind.Chip0 + k] = BitChip(rnd);
        bitShapes[(int)BitKind.Splinter] = BitSplinter();
        var sh = Shader.Find("Hidden/Delirium/Bits");
        if (sh == null) { Debug.LogWarning("[Fx] no Hidden/Delirium/Bits shader"); return false; }
        bitMat = new Material(sh);
        bitMesh = new Mesh { name = "bits", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        bitMesh.MarkDynamic();
        return true;
    }

    static Vector2 V2(float r, float z) => new Vector2(r, z);

    // turned on a lathe: a profile (radius, along) round +Z, its middle at the origin; from the `inside`-th point on its
    // inside, dark
    static BitShape BitLathe(Vector2[] p, int inside, Color outer, Color inner, float unused)
    {
        const int kSides = 10;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
        for (int i = 0; i + 1 < p.Length; i++)
        {
            Vector2 a = p[i], b = p[i + 1], d = (b - a).normalized;
            var out_ = new Vector2(d.y, -d.x); // (the profile goes up its outside: outward is to its right)
            int o = v.Count;
            for (int s = 0; s <= kSides; s++)
            {
                float th = s * Mathf.PI * 2f / kSides, x = Mathf.Cos(th), y = Mathf.Sin(th);
                v.Add(new Vector3(x * a.x, y * a.x, a.y - 0.5f));
                v.Add(new Vector3(x * b.x, y * b.x, b.y - 0.5f));
                var nn = new Vector3(x * out_.x, y * out_.x, out_.y);
                n.Add(nn); n.Add(nn);
                Color32 col = i >= inside ? inner : outer;
                c.Add(col); c.Add(col);
            }
            for (int s = 0; s < kSides; s++)
            {
                int q = o + s * 2;
                t.Add(q); t.Add(q + 1); t.Add(q + 2);
                t.Add(q + 2); t.Add(q + 1); t.Add(q + 3);
            }
        }
        var m = new BitShape { V = v.ToArray(), N = n.ToArray(), C = c.ToArray(), T = t.ToArray() };
        BitOutward(m);
        return m;
    }

    // each triangle turned so its front is the way its normals point (Unity: clockwise)
    static void BitOutward(BitShape m)
    {
        for (int i = 0; i < m.T.Length; i += 3)
        {
            Vector3 a = m.V[m.T[i]], b = m.V[m.T[i + 1]], c = m.V[m.T[i + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), m.N[m.T[i]] + m.N[m.T[i + 1]] + m.N[m.T[i + 2]]) >= 0f) continue;
            int s = m.T[i + 1]; m.T[i + 1] = m.T[i + 2]; m.T[i + 2] = s;
        }
    }

    // a broken lump: an octahedron pulled about, every face flat
    static BitShape BitChip(System.Random rnd)
    {
        var p = new Vector3[6];
        var ax = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        for (int i = 0; i < 6; i++) p[i] = ax[i] * (0.32f + 0.22f * (float)rnd.NextDouble()) + new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f) * 0.34f;
        var f = new[] { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3 };
        return BitFlat(p, f, rnd);
    }

    static BitShape BitSplinter()
    {
        var p = new[] { new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, -.4f, -.42f), new Vector3(.1f, .5f, -.36f), new Vector3(-.2f, -.2f, .5f), new Vector3(.22f, -.12f, .30f), new Vector3(.02f, .28f, .40f) };
        var f = new[] { 0, 1, 2, 3, 4, 5, 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4, 2, 0, 3, 2, 3, 5 };
        return BitFlat(p, f, new System.Random(5));
    }

    static BitShape BitFlat(Vector3[] p, int[] f, System.Random rnd)
    {
        var m = new BitShape { V = new Vector3[f.Length], N = new Vector3[f.Length], C = new Color32[f.Length], T = new int[f.Length] };
        for (int i = 0; i < f.Length; i += 3)
        {
            Vector3 a = p[f[i]], b = p[f[i + 1]], c = p[f[i + 2]], n = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(n, a + b + c) < 0f) n = -n;
            byte s = (byte)(205 + rnd.Next(50));
            for (int k = 0; k < 3; k++) { m.V[i + k] = p[f[i + k]]; m.N[i + k] = n; m.C[i + k] = new Color32(s, s, s, 0); m.T[i + k] = i + k; }
        }
        BitOutward(m);
        return m;
    }

    void BitAdd(BitKind k, Vector3 at, Vector3 v, Vector3 size, Color c, float life)
    {
        if (!BitsReady()) return;
        if (bits.Count >= BitMax) bits.RemoveAt(0);
        bits.Add(new Bit
        {
            K = k, P = at, V = v, S = size, C = c, Life = life, R = Mathf.Max(0.0015f, (k <= BitKind.Hull ? 0.17f * size.z : 0.3f * Mathf.Min(size.x, size.y))),
            Q = UnityEngine.Random.rotationUniform, W = UnityEngine.Random.insideUnitSphere * (k <= BitKind.Hull ? 28f : 22f),
        });
    }

    // a spent case out of the gun
    void CaseOut(Vector3 at, Vector3 v, Vector3 barrel, Gun gun)
    {
        if (!BitsReady()) return;
        var k = gun.Pellets ? BitKind.Hull : gun.Name == "ak47" || gun.Name == "sniper" ? BitKind.RifleCase : BitKind.Case;
        // (a third over life size, or they'd not be seen at all)
        float len = gun.Pellets ? 0.078f : gun.Name == "sniper" ? 0.082f : gun.Name == "ak47" ? 0.055f : gun.Name == "deagle" ? 0.040f : 0.028f;
        BitAdd(k, at, v, Vector3.one * len, Color.white, 25f);
        var b = bits[bits.Count - 1];
        b.Q = Quaternion.LookRotation(barrel.sqrMagnitude > 1e-6f ? barrel : Vector3.forward);
        b.W = Vector3.Cross(barrel, v).normalized * UnityEngine.Random.Range(14f, 30f) + Rnd(8f);
        bits[bits.Count - 1] = b;
    }

    // what a bullet (or a body) breaks off: `n` of them, `k` times the usual size
    void Chips(Vector3 at, Vector3 normal, Vector3 way, Surf s, Color own, int n, float k, float fast = 1f)
    {
        if (OnQuest) n = (n + 1) / 2;
        for (int i = 0; i < n; i++)
        {
            float u = UnityEngine.Random.value, big = Mathf.Lerp(0.009f, 0.034f, u * u * u) * k, shade = UnityEngine.Random.Range(0.75f, 1.12f);
            Vector3 v = (way.normalized * 0.7f + normal * UnityEngine.Random.Range(0.4f, 1.2f) + Rnd(0.75f)) * UnityEngine.Random.Range(1.2f, 4.6f) * Mathf.Lerp(1.15f, 0.6f, u) * fast;
            Vector3 size = new Vector3(UnityEngine.Random.Range(0.7f, 1.3f), UnityEngine.Random.Range(0.45f, 0.9f), UnityEngine.Random.Range(0.8f, 1.4f)) * big;
            Color c;
            var kind = BitKind.Chip0 + UnityEngine.Random.Range(0, 3);
            if (s == Surf.Wood)
            {
                kind = BitKind.Splinter;
                size = new Vector3(big * 0.35f, big * 0.25f, big * UnityEngine.Random.Range(2f, 4.2f));
                c = Color.Lerp(new Color(0.78f, 0.60f, 0.38f), own, 0.25f) * shade;
            }
            else if (s == Surf.Earth) { c = new Color(0.30f, 0.23f, 0.16f) * shade; size *= 1.15f; }
            else if (s == Surf.Glass) { c = new Color(0.72f, 0.86f, 0.88f) * shade; size.y *= 0.18f; }
            else c = Color.Lerp(Color.Lerp(own, new Color(0.74f, 0.70f, 0.64f), 0.55f), own, i % 3 == 0 ? 0.8f : 0f) * shade; // (some with its paint still on)
            c.a = s == Surf.Glass ? 0.75f : 0f;
            BitAdd(kind, at + normal * 0.012f + Rnd(0.02f), v, size, c, UnityEngine.Random.Range(3.5f, 8f));
        }
    }

    void BitsUpdate(float dt)
    {
        int n = bits.Count;
        if (n == 0) return;
        for (int i = n - 1; i >= 0; i--)
        {
            var b = bits[i];
            b.Age += dt;
            if (b.Age >= b.Life || b.P.y < -500f) { bits.RemoveAt(i); continue; }
            if (!b.Still && dt > 0f) BitMove(ref b, dt);
            if (b.Smoke > 0f && dt > 0f)
            {
                float was = b.Smoke;
                b.Smoke -= dt;
                if (Mathf.FloorToInt(was * 38f) != Mathf.FloorToInt(b.Smoke * 38f))
                    PuffAdd(b.P, b.V * 0.06f + Rnd(0.1f), 0.2f, UnityEngine.Random.Range(0.34f, 0.55f), UnityEngine.Random.Range(0.45f, 0.9f), new Color(0.27f, 0.26f, 0.26f, 0.30f * Mathf.Clamp01(b.Smoke * 1.5f)), b.P - Vector3.up * 50f, Vector3.up, 1f, 2f, 0.3f, 12f);
            }
            bits[i] = b;
        }
        if (bits.Count == 0) return;
        btV.Clear(); btN.Clear(); btC.Clear(); btI.Clear();
        foreach (var b in bits)
        {
            var m = bitShapes[(int)b.K];
            float k = Mathf.Clamp01((b.Life - b.Age) / 0.5f); // (gone by shrinking, not by a pop)
            Vector3 s = b.S * k;
            int o = btV.Count;
            for (int i = 0; i < m.V.Length; i++)
            {
                Vector3 v = m.V[i];
                btV.Add(b.P + b.Q * new Vector3(v.x * s.x, v.y * s.y, v.z * s.z));
                btN.Add(b.Q * m.N[i]);
                Color32 c = m.C[i];
                btC.Add(new Color32((byte)(c.r * b.C.r / 255), (byte)(c.g * b.C.g / 255), (byte)(c.b * b.C.b / 255), b.K <= BitKind.Hull ? c.a : b.C.a));
            }
            for (int i = 0; i < m.T.Length; i++) btI.Add(o + m.T[i]);
        }
        bitMesh.Clear();
        bitMesh.SetVertices(btV);
        bitMesh.SetNormals(btN);
        bitMesh.SetColors(btC);
        bitMesh.SetTriangles(btI, 0, true);
        Graphics.DrawMesh(bitMesh, Matrix4x4.identity, bitMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.On, true);
    }

    void BitMove(ref Bit b, float dt)
    {
        b.V += Physics.gravity * dt;
        Vector3 step = b.V * dt;
        float far = step.magnitude;
        bool isCase = b.K <= BitKind.Hull;
        if (far > 1e-6f && Physics.Raycast(b.P, step / far, out var h, far + b.R, VrWorldMask(), QueryTriggerInteraction.Ignore))
        {
            float into = -Vector3.Dot(b.V, h.normal);
            b.P = h.point + h.normal * b.R;
            Vector3 along = b.V + h.normal * into;
            b.V = along * (isCase ? 0.72f : 0.55f) + h.normal * into * (isCase ? UnityEngine.Random.Range(0.32f, 0.5f) : 0.26f);
            // it rolls the way it goes, and a bounce knocks it round
            b.W = Vector3.Cross(h.normal, along) / Mathf.Max(b.R * 3f, 0.006f) * 0.35f + Rnd(Mathf.Min(into, 3f) * 7f);
            b.W = Vector3.ClampMagnitude(b.W, 45f);
            if (isCase && into > 0.7f && Time.time - bitRang > 0.045f)
            {
                bitRang = Time.time;
                bool hull = b.K == BitKind.Hull;
                Play(Sfx.Case, b.P, Mathf.Clamp(into * 0.16f, 0.08f, 0.42f) * (b.Rang ? 0.6f : 1f) * (hull ? 0.6f : 1f));
                b.Rang = true;
            }
            if (b.V.sqrMagnitude < 0.09f && h.normal.y > 0.55f)
            {
                b.Still = true;
                b.V = b.W = Vector3.zero;
                b.P = h.point + h.normal * b.R;
                // lying down: a case on its side, a splinter along the floor
                Vector3 ax = Vector3.ProjectOnPlane(b.Q * Vector3.forward, h.normal);
                if (ax.sqrMagnitude < 1e-4f) ax = Vector3.Cross(h.normal, Vector3.right);
                if (isCase || b.K == BitKind.Splinter) b.Q = Quaternion.LookRotation(ax, h.normal) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                return;
            }
        }
        else b.P += step;
        float w = b.W.magnitude;
        if (w > 0.01f) b.Q = Quaternion.AngleAxis(w * dt * Mathf.Rad2Deg, b.W / w) * b.Q;
    }
}
