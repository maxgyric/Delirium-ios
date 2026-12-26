// The air: one wind (Resources/Fx/DeliriumAir.cginc) that the grass and the trees move by, smoke leans with and leaves
// ride; leaves that tumble down, settle, are lifted again by a gust, a blast, someone running by; specks of dust that
// shine against the sun. The grass and the leaves are the sandbox's own; the specks are on any map.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    const string kPrefAir = "delirium.air";
    bool airOn = true;
    Vector3 airWind;                    // now (m/s)
    Vector3 airBlastAt;
    float airBlastT = -99f;
    readonly Vector4[] airFeet = new Vector4[4];
    static readonly int kIdWind = Shader.PropertyToID("_AirWind"), kIdAirBlast = Shader.PropertyToID("_AirBlast"), kIdFeet = Shader.PropertyToID("_AirFeet");
    GameObject grass;
    Material matGrass;

    struct Leaf { public Vector3 P, V, W; public Quaternion Q; public float Size, Phase, Still, Age; public bool Down; public Color32 C; }
    readonly List<Leaf> leaves = new List<Leaf>();
    Mesh leafMesh;
    struct Speck { public Vector3 P; public float Phase, Size, Lit; }
    readonly List<Speck> specks = new List<Speck>();
    int speckTurn;
    Mesh speckMesh;
    Material speckMat;
    readonly List<Vector3> aiV = new List<Vector3>(), aiN = new List<Vector3>();
    readonly List<Vector2> aiU = new List<Vector2>();
    readonly List<Color32> aiC = new List<Color32>();
    readonly List<int> aiI = new List<int>();

    void AirBlast(Vector3 at, float reach)
    {
        airBlastAt = at;
        airBlastT = Time.time;
        for (int i = 0; i < leaves.Count; i++)
        {
            var l = leaves[i];
            Vector3 d = l.P - at;
            float r = d.magnitude;
            if (r > reach || r < 1e-3f) continue;
            l.V += (d / r + Vector3.up * 0.7f) * (1f - r / reach) * 11f;
            l.W = Rnd(18f);
            l.Down = false;
            leaves[i] = l;
        }
    }

    // (each frame)
    void AirUpdate(float dt)
    {
        float t = Time.time;
        // slow changes of mind, now and then a gust
        float way = 0.9f + (Mathf.PerlinNoise(t * 0.021f, 3.7f) - 0.5f) * 1.9f, gust = Mathf.Clamp01((Mathf.PerlinNoise(t * 0.11f, 9.1f) - 0.32f) * 2.2f);
        float strong = airOn ? 0.35f + 1.0f * gust * gust : 0.12f;
        bool own = mapRoot == null && softLook;
        airWind = new Vector3(Mathf.Cos(way), 0f, Mathf.Sin(way)) * strong * (own ? 1.5f : 0.35f);
        Shader.SetGlobalVector(kIdWind, new Vector4(Mathf.Cos(way), Mathf.Sin(way), strong, 0f));
        Shader.SetGlobalVector(kIdAirBlast, new Vector4(airBlastAt.x, airBlastAt.y, airBlastAt.z, t - airBlastT));
        if (cam == null) return;
        if (own && grass != null)
        {
            // whoever's nearest the eye parts the grass
            Vector3 e = cam.transform.position;
            for (int i = 0; i < 4; i++) airFeet[i] = new Vector4(0f, -999f, 0f, 0.01f);
            int n = 0;
            foreach (var m in men)
            {
                if (n >= 4) break;
                if (m?.Body?.Hips == null) continue;
                Vector3 p = m.Body.Hips.position;
                if ((p - e).sqrMagnitude > 14f * 14f) continue;
                airFeet[n++] = new Vector4(p.x, p.y - 0.75f, p.z, 0.55f);
            }
            Shader.SetGlobalVectorArray(kIdFeet, airFeet);
        }
        if (own && airOn) Leaves(dt); else leaves.Clear();
        if (airOn && softLook && !OnQuest) Specks(dt); else specks.Clear();
    }

    // ------------------------------------------------------------------ leaves
    int LeafMax => OnQuest ? 14 : 60;

    Leaf LeafNew(Vector3 e, bool anywhere)
    {
        float a = UnityEngine.Random.Range(0f, 6.283f), r = Mathf.Sqrt(UnityEngine.Random.value) * 14f + 1.2f, u = UnityEngine.Random.value;
        Color c = u < 0.4f ? Rgb(0xd29a4c) : u < 0.65f ? Rgb(0xc0703a) : u < 0.85f ? Rgb(0x8fae58) : Rgb(0xa8482f);
        c.a = 0f;
        return new Leaf
        {
            P = new Vector3(e.x + Mathf.Cos(a) * r, anywhere ? UnityEngine.Random.Range(0.3f, 6.5f) : UnityEngine.Random.Range(4.5f, 8f), e.z + Mathf.Sin(a) * r) - (anywhere ? Vector3.zero : airWind * 2f),
            Q = UnityEngine.Random.rotationUniform, W = Rnd(5f), Size = UnityEngine.Random.Range(0.08f, 0.15f), Phase = UnityEngine.Random.Range(0f, 50f), C = c, Age = anywhere ? 1f : 0f,
        };
    }

    void Leaves(float dt)
    {
        if (!BitsReady()) return;
        Vector3 e = cam.transform.position;
        bool first = leaves.Count == 0;
        while (leaves.Count < LeafMax) leaves.Add(LeafNew(e, first));
        float t = Time.time, wind = airWind.magnitude;
        for (int i = 0; i < leaves.Count; i++)
        {
            var l = leaves[i];
            Vector3 d = l.P - e;
            d.y = 0f;
            if (d.sqrMagnitude > 24f * 24f || l.P.y < -4f || (l.Down && l.Age > l.Still)) { leaves[i] = LeafNew(e, false); continue; }
            l.Age += dt;
            // someone going by
            foreach (var m in men)
            {
                if (m?.Body?.Hips == null) continue;
                Vector3 h = l.P - m.Body.Hips.position;
                if (h.sqrMagnitude > 1.3f) continue;
                Vector3 v = FxBodyVel(m);
                if (v.sqrMagnitude < 5f) continue;
                l.V += (v * 0.35f + Vector3.up * v.magnitude * 0.25f + Rnd(0.8f)) * Mathf.Clamp01(dt * 9f);
                l.Down = false;
            }
            if (l.Down)
            {
                // a gust picks it up again
                if (wind > 1.55f && UnityEngine.Random.value < dt * 0.5f) { l.Down = false; l.V = airWind + Vector3.up * UnityEngine.Random.Range(0.8f, 2f); l.W = Rnd(9f); }
            }
            else if (dt > 0f)
            {
                // it slips from side to side as it falls, turning over
                float s = t * 2.3f + l.Phase;
                Vector3 want = airWind * 1.25f + new Vector3(Mathf.Sin(s) * 0.75f, -0.72f + 0.42f * Mathf.Cos(s * 2f), Mathf.Cos(s * 0.83f) * 0.75f);
                l.V = Vector3.Lerp(want, l.V, Mathf.Exp(-1.9f * dt));
                l.W = Vector3.Lerp(new Vector3(Mathf.Cos(s) * 3.2f, 1.1f, Mathf.Sin(s * 0.83f) * 3.2f), l.W, Mathf.Exp(-1.5f * dt));
                Vector3 step = l.V * dt;
                float far = step.magnitude, w = l.W.magnitude;
                if (l.V.y < 0f && far > 1e-6f && Physics.Raycast(l.P, step / far, out var hit, far + 0.01f, VrWorldMask(), QueryTriggerInteraction.Ignore))
                {
                    l.P = hit.point + hit.normal * 0.006f;
                    if (hit.normal.y > 0.6f)
                    {
                        l.Down = true;
                        l.V = Vector3.zero;
                        l.Age = 0f;
                        l.Still = UnityEngine.Random.Range(6f, 22f);
                        l.Q = Quaternion.LookRotation(Vector3.ProjectOnPlane(l.Q * Vector3.forward + Vector3.right * 1e-3f, hit.normal), hit.normal);
                    }
                    else l.V = Vector3.ProjectOnPlane(l.V, hit.normal);
                }
                else l.P += step;
                if (!l.Down && w > 0.01f) l.Q = Quaternion.AngleAxis(w * dt * Mathf.Rad2Deg, l.W / w) * l.Q;
            }
            leaves[i] = l;
        }
        // drawn: folded along the middle, both sides
        aiV.Clear(); aiN.Clear(); aiC.Clear(); aiI.Clear();
        foreach (var l in leaves)
        {
            float s = l.Size * (l.Down ? Mathf.Clamp01((l.Still - l.Age) * 2f) : Mathf.Clamp01(l.Age * 2f));
            if (s <= 0f) continue;
            Vector3 a = l.P + l.Q * new Vector3(0f, 0f, -0.5f * s), b = l.P + l.Q * new Vector3(0f, 0f, 0.5f * s);
            Vector3 x = l.P + l.Q * new Vector3(-0.27f * s, 0.10f * s, -0.04f * s), y = l.P + l.Q * new Vector3(0.27f * s, 0.10f * s, -0.04f * s);
            LeafSide(a, x, b, l.C); LeafSide(a, b, y, l.C);
        }
        if (leafMesh == null) { leafMesh = new Mesh { name = "leaves" }; leafMesh.MarkDynamic(); }
        leafMesh.Clear();
        leafMesh.SetVertices(aiV);
        leafMesh.SetNormals(aiN);
        leafMesh.SetColors(aiC);
        leafMesh.SetTriangles(aiI, 0, true);
        Graphics.DrawMesh(leafMesh, Matrix4x4.identity, bitMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.On, true);
    }

    void LeafSide(Vector3 a, Vector3 b, Vector3 c, Color32 col)
    {
        // (thin: the light comes through it, so it's never dark from below)
        Vector3 n = Vector3.Cross(b - a, c - a).normalized;
        for (int side = 0; side < 2; side++)
        {
            int o = aiV.Count;
            aiV.Add(a); aiV.Add(side == 0 ? b : c); aiV.Add(side == 0 ? c : b);
            for (int k = 0; k < 3; k++) { aiN.Add(((side == 0 ? n : -n) + Vector3.up * 1.3f).normalized); aiC.Add(col); aiI.Add(o + k); }
        }
    }

    // ------------------------------------------------------------------ specks
    const float kSpeckBox = 7f;

    void Specks(float dt)
    {
        if (speckMat == null)
        {
            var sh = Shader.Find("Hidden/Delirium/Fx");
            if (sh == null) return;
            speckMat = FxMat(sh, FxTex(32, (x, y) => { float r = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)); return r * r; }, false), true);
            speckMesh = new Mesh { name = "specks" };
            speckMesh.MarkDynamic();
        }
        var c = cam.transform;
        Vector3 e = c.position + c.forward * kSpeckBox * 0.42f, sun = SunLight() != null ? -SunLight().transform.forward : Vector3.up;
        while (specks.Count < 110) specks.Add(new Speck { P = e + new Vector3(UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f) * kSpeckBox, Phase = UnityEngine.Random.Range(0f, 90f), Size = UnityEngine.Random.Range(0.0035f, 0.0085f) });
        // (is one in the sun? a few asked each frame)
        for (int k = 0; k < 4; k++)
        {
            speckTurn = (speckTurn + 1) % specks.Count;
            var s = specks[speckTurn];
            s.Lit = SunAt(s.P);
            specks[speckTurn] = s;
        }
        aiV.Clear(); aiU.Clear(); aiC.Clear(); aiI.Clear();
        Color warm = SunLight() != null ? SunLight().color : Color.white;
        float t = Time.time;
        for (int i = 0; i < specks.Count; i++)
        {
            var s = specks[i];
            float p = t * 0.5f + s.Phase;
            s.P += (airWind * 0.16f + new Vector3(Mathf.Sin(p), Mathf.Sin(p * 0.7f + 2f) * 0.7f, Mathf.Cos(p * 0.9f)) * 0.07f) * dt;
            // the box goes with the eye; what leaves one side comes in at the other
            Vector3 d = s.P - e;
            const float h = kSpeckBox * 0.5f;
            if (Mathf.Abs(d.x) > h) { s.P.x -= Mathf.Round(d.x / kSpeckBox) * kSpeckBox; s.Lit = 0f; }
            if (Mathf.Abs(d.y) > h) { s.P.y -= Mathf.Round(d.y / kSpeckBox) * kSpeckBox; s.Lit = 0f; }
            if (Mathf.Abs(d.z) > h) { s.P.z -= Mathf.Round(d.z / kSpeckBox) * kSpeckBox; s.Lit = 0f; }
            specks[i] = s;
            d = s.P - e;
            Vector3 see = s.P - c.position;
            float far = see.magnitude, edge = Mathf.Clamp01((h - Mathf.Max(Mathf.Abs(d.x), Mathf.Max(Mathf.Abs(d.y), Mathf.Abs(d.z)))) / 0.8f);
            if (far < 0.35f || s.Lit < 0.5f) continue;
            float against = Mathf.Clamp01(Vector3.Dot(see / far, sun)), a = (0.10f + 0.75f * against * against) * edge * Mathf.Clamp01((far - 0.35f) / 0.6f) * (0.55f + 0.45f * Mathf.Sin(p * 3.1f));
            if (a < 0.01f) continue;
            Vector3 r = c.right * s.Size, u = c.up * s.Size;
            int o = aiV.Count;
            aiV.Add(s.P - r - u); aiV.Add(s.P + r - u); aiV.Add(s.P + r + u); aiV.Add(s.P - r + u);
            aiU.Add(new Vector2(0f, 0f)); aiU.Add(new Vector2(1f, 0f)); aiU.Add(new Vector2(1f, 1f)); aiU.Add(new Vector2(0f, 1f));
            Color32 col = new Color(warm.r, warm.g, warm.b, a);
            aiC.Add(col); aiC.Add(col); aiC.Add(col); aiC.Add(col);
            aiI.Add(o); aiI.Add(o + 2); aiI.Add(o + 1); aiI.Add(o); aiI.Add(o + 3); aiI.Add(o + 2);
        }
        if (aiI.Count == 0) return;
        speckMesh.Clear();
        speckMesh.SetVertices(aiV);
        speckMesh.SetUVs(0, aiU);
        speckMesh.SetColors(aiC);
        speckMesh.SetTriangles(aiI, 0, false);
        speckMesh.bounds = new Bounds(e, Vector3.one * kSpeckBox * 2f);
        Graphics.DrawMesh(speckMesh, Matrix4x4.identity, speckMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }

    // ------------------------------------------------------------------ grass (made with the land: Look.cs)
    void MakeGrass(Transform with)
    {
        var sh = Shader.Find("Hidden/Delirium/Grass");
        if (sh == null) { Debug.LogWarning("[Look] no grass shader"); return; }
        if (matGrass == null) matGrass = new Material(sh);
        var rnd = new System.Random(21);
        Func<float, float, float> R = (lo, hi) => lo + (hi - lo) * (float)rnd.NextDouble();
        var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color32>(); var u = new List<Vector2>(); var t = new List<int>();
        // the meadow's, round the floor: thick close by, thinner further out
        int want = OnQuest ? 500 : 3000, made = 0;
        for (int tries = 0; tries < want * 6 && made < want; tries++)
        {
            float q = (float)rnd.NextDouble(), out_ = 40.3f + 26f * q * q, along = R(-out_, out_);
            int side = rnd.Next(4);
            float x = side < 2 ? along : (side == 2 ? out_ : -out_), z = side < 2 ? (side == 0 ? out_ : -out_) : along;
            float patch = Mathf.PerlinNoise(x * 0.11f + 60f, z * 0.11f + 20f);
            if (patch < 0.36f) continue;
            made++;
            var at = new Vector3(x, LandHeight(x, z) - 0.03f, z);
            Color col = Color.Lerp(Rgb(0x5e8748), Rgb(0x9db45c), Mathf.Clamp01((patch - 0.36f) * 2.2f + R(-0.2f, 0.2f)));
            Tuft(v, n, c, u, t, at, R(0.65f, 1.35f), 0.32f, 6, col, rnd);
            if (rnd.NextDouble() < 0.07) Flower(v, n, c, u, t, at + new Vector3(R(-0.2f, 0.2f), 0f, R(-0.2f, 0.2f)), R(0.75f, 1.2f), rnd.NextDouble() < 0.5 ? Rgb(0xf2ead0) : rnd.NextDouble() < 0.5 ? Rgb(0xe8c24a) : Rgb(0xb79ad8), R);
        }
        // and in the sandbox itself: out of the joints along the blocks and the edge
        var lines = new[]
        {
            new Vector4(-2.5f, 6.82f, 2.5f, 6.82f), new Vector4(-2.5f, 7.18f, 2.5f, 7.18f), new Vector4(-4f, -5.77f, 4f, -5.77f), new Vector4(-4f, -6.23f, 4f, -6.23f),
            new Vector4(9.1f, 1.54f, 13.1f, 1.54f), new Vector4(9.1f, -1.54f, 13.1f, -1.54f), new Vector4(13.14f, -1.5f, 13.14f, 1.5f), new Vector4(7f, 1.54f, 9.1f, 1.54f), new Vector4(7f, -1.54f, 9.1f, -1.54f),
            new Vector4(-39f, 39.46f, 39f, 39.46f), new Vector4(-39f, -39.46f, 39f, -39.46f), new Vector4(39.46f, -39f, 39.46f, 39f), new Vector4(-39.46f, -39f, -39.46f, 39f),
        };
        for (int i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            float len = Mathf.Abs(l.z - l.x) + Mathf.Abs(l.w - l.y);
            int k = Mathf.RoundToInt(len * (i < 9 ? 3.2f : 1.5f) * (OnQuest ? 0.4f : 1f));
            for (int j = 0; j < k; j++)
            {
                float f = (float)rnd.NextDouble(), x = Mathf.Lerp(l.x, l.z, f), z = Mathf.Lerp(l.y, l.w, f);
                if (Mathf.PerlinNoise(x * 0.9f + 31f, z * 0.9f + 77f) < 0.47f) continue;
                Color col = Color.Lerp(Rgb(0x64874a), Rgb(0xa3b265), R(0f, 1f));
                Tuft(v, n, c, u, t, new Vector3(x + R(-0.03f, 0.03f), -0.01f, z + R(-0.03f, 0.03f)), R(0.10f, 0.30f), 0.05f, 7, col, rnd);
            }
        }
        var mesh = new Mesh { name = "Grass", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetColors(c);
        mesh.SetUVs(0, u);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        grass = new GameObject("Grass");
        grass.transform.SetParent(with, false);
        grass.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = grass.AddComponent<MeshRenderer>();
        r.sharedMaterial = matGrass;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        grass.SetActive(airOn);
    }

    static void Tuft(List<Vector3> v, List<Vector3> n, List<Color32> c, List<Vector2> u, List<int> t, Vector3 at, float tall, float wide, int blades, Color col, System.Random rnd)
    {
        for (int b = 0; b < blades; b++)
        {
            float a = (b + (float)rnd.NextDouble()) * 6.283f / blades, h = tall * (0.55f + 0.5f * (float)rnd.NextDouble()), lean = h * (0.12f + 0.42f * (float)rnd.NextDouble());
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var x = new Vector3(-d.z, 0f, d.x) * (0.013f + 0.021f * tall);
            Vector3 root = at + d * wide * (float)rnd.NextDouble(), mid = root + d * lean * 0.32f + Vector3.up * h * 0.55f, tip = root + d * lean + Vector3.up * h * 0.97f;
            var nn = (Vector3.up + d * 0.45f).normalized;
            Color g = Color.Lerp(col, Color.Lerp(col, new Color(0.93f, 0.86f, 0.55f), 0.55f), (float)rnd.NextDouble() * 0.7f);
            Color32 c0 = new Color(col.r, col.g, col.b, 0f), c1 = new Color(g.r, g.g, g.b, 0.56f), c2 = new Color(Mathf.Min(g.r * 1.08f, 1f), Mathf.Min(g.g * 1.05f, 1f), g.b, 1f);
            int o = v.Count;
            v.Add(root - x); v.Add(root + x); v.Add(mid - x * 0.8f); v.Add(mid + x * 0.8f); v.Add(tip);
            c.Add(c0); c.Add(c0); c.Add(c1); c.Add(c1); c.Add(c2);
            for (int k = 0; k < 5; k++) { n.Add(nn); u.Add(new Vector2(h, 0f)); }
            t.Add(o); t.Add(o + 2); t.Add(o + 1); t.Add(o + 1); t.Add(o + 2); t.Add(o + 3); t.Add(o + 2); t.Add(o + 4); t.Add(o + 3);
        }
    }

    // a stalk with a small round head
    static void Flower(List<Vector3> v, List<Vector3> n, List<Color32> c, List<Vector2> u, List<int> t, Vector3 at, float h, Color col, Func<float, float, float> R)
    {
        Vector3 top = at + new Vector3(R(-0.1f, 0.1f), h, R(-0.1f, 0.1f));
        const float s = 0.055f;
        int o = v.Count;
        Color32 green = new Color(0.36f, 0.52f, 0.28f, 0f), head = new Color(col.r, col.g, col.b, 1f);
        v.Add(at + Vector3.right * 0.012f); v.Add(at - Vector3.right * 0.012f); v.Add(top);
        c.Add(green); c.Add(green); c.Add(new Color(0.4f, 0.56f, 0.3f, 1f));
        for (int k = 0; k < 3; k++) { n.Add(Vector3.up); u.Add(new Vector2(h, 0f)); }
        t.Add(o); t.Add(o + 2); t.Add(o + 1);
        o = v.Count;
        v.Add(top + Vector3.up * s * 0.7f);
        n.Add(Vector3.up);
        for (int k = 0; k < 6; k++)
        {
            float a = k * 1.0472f;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v.Add(top + d * s);
            n.Add((Vector3.up + d).normalized);
            t.Add(o); t.Add(o + 1 + k); t.Add(o + 1 + (k + 1) % 6);
        }
        for (int k = 0; k < 7; k++) { c.Add(head); u.Add(new Vector2(h, 0f)); }
    }
}
