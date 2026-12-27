// What a blast leaves (Game.Blast's boom): a wave of dust racing out along the ground, broken pieces flung far, some of
// them trailing smoke, and the place itself: scorched, its cracks glowing out over a few seconds, smoking on a while.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class BurntPlace { public GameObject G; public MaterialPropertyBlock B; public Vector3 At, N; public float R, Born, Next, Pop; public Color Ember; public bool Lit; }
    readonly List<BurntPlace> burnt = new List<BurntPlace>();
    Material scorchMat;
    bool scorchTried;

    bool ScorchReady()
    {
        if (scorchTried) return scorchMat != null;
        scorchTried = true;
        var sh = Shader.Find("Hidden/Delirium/Hole");
        var t = Resources.Load<Texture2D>("Fx/Scorch");
        if (sh == null || t == null) { Debug.LogWarning("[Fx] no scorch"); return false; }
        scorchMat = new Material(sh) { mainTexture = t };
        return true;
    }

    // how wide a mark lies flat there: smaller till its whole edge has ground under it
    static float FlatRound(Vector3 at, Vector3 n, float r)
    {
        Vector3 x = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(n, x);
        for (int tries = 0; tries < 5; tries++)
        {
            bool all = true;
            for (int i = 0; i < 8 && all; i++)
            {
                float a = i * 0.7854f;
                Vector3 p = at + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * r * 0.75f;
                all = Physics.Raycast(p + n * 0.3f, -n, out var h, 0.45f, VrWorldMask(), QueryTriggerInteraction.Ignore) && Mathf.Abs(Vector3.Dot(h.point - at, n)) < 0.06f;
            }
            if (all) return r;
            r *= 0.7f;
        }
        return 0f;
    }

    // `ground`: under it; `scale` 1: a fireball some 5 m across
    void BlastAfter(Vector3 ground, float scale, int look)
    {
        AirBlast(ground, 9f * scale); // the leaves and the grass (FxAir.cs)
        float lvl = WaterLevel(ground, 0.2f, 8f);
        if (!float.IsNaN(lvl) && lvl > ground.y + 0.1f)
        {
            var wet = new Vector3(ground.x, lvl, ground.z);
            for (int i = 0; i < 5; i++) FxWaterShot(wet + Vector3.ProjectOnPlane(Rnd(0.8f), Vector3.up) * scale, 3.2f * scale);
            return;
        }
        if (!GroundUnder(ground + Vector3.up * 0.4f, 1.6f, out var g)) return;
        Vector3 at = g.point, n = g.normal;
        var s = SurfOf(g.collider, g.triangleIndex, out Color own);
        float lit = SunAt(at + n * 0.5f), d = Mathf.Max(Dusty(s), 0.35f);
        Vector3 x = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        // the wave
        int count = OnQuest ? 10 : 24;
        for (int i = 0; i < count; i++)
        {
            Vector3 way = Quaternion.AngleAxis((i + Random.Range(-0.35f, 0.35f)) * 360f / count, n) * x;
            float size = Random.Range(1.3f, 2.3f) * scale;
            PuffAdd(at + way * 1.3f * scale + n * 0.25f * scale, way * Random.Range(8f, 13f) * scale + n * Random.Range(0.4f, 1.3f), size * 0.4f, size, Random.Range(1.1f, 2.1f), DustColour(s, own, d * Random.Range(0.32f, 0.6f)), at, n, lit, 2.7f, 0.12f, Random.Range(10f, 20f));
        }
        // what it breaks off
        float big = Mathf.Sqrt(scale);
        Chips(at + n * 0.1f, n, n, s, own, Mathf.RoundToInt(22 * big), 2.5f * big, 2.2f);
        if (BitsReady())
            for (int i = 0; i < (OnQuest ? 3 : 7); i++)
            {
                Vector3 way = (Quaternion.AngleAxis(Random.Range(0f, 360f), n) * x * Random.Range(0.5f, 1.1f) + n * Random.Range(0.7f, 1.4f)).normalized;
                float k = Random.Range(0.06f, 0.12f) * big;
                Color c = Color.Lerp(own, new Color(0.10f, 0.09f, 0.09f), 0.65f);
                c.a = 0f;
                BitAdd(BitKind.Chip0 + Random.Range(0, 3), at + n * 0.2f, way * Random.Range(5f, 10.5f) * big, new Vector3(k, k * 0.7f, k * 1.2f), c, Random.Range(8f, 14f));
                var b = bits[bits.Count - 1];
                b.Smoke = Random.Range(0.8f, 1.5f);
                bits[bits.Count - 1] = b;
            }
        // the place
        ScorchPlace(at, n, g.collider, 2.7f * scale, look == 2 ? new Color(0.25f, 3.4f, 0.45f) : look == 3 ? new Color(3.4f, 0.35f, 2.3f) : new Color(4.6f, 1.25f, 0.16f));
    }

    // a scorched mark up to `want` m round there, its cracks glowing `ember` and going out over 10 s, smoking a while
    // (a blast's; a molotov's: Molotov.cs)
    void ScorchPlace(Vector3 at, Vector3 n, Collider col, float want, Color ember)
    {
        if (!FxCanMark(col) || !ScorchReady()) return;
        float r = FlatRound(at, n, want);
        if (r < 0.35f) return;
        FxMake();
        var go = FxMark(scorchMat, at, n, r * 2f, Color.white, col);
        if (go == null) return;
        go.transform.position = at + n * 0.004f; // (under the bullet marks and the blood that come after)
        var mr = go.GetComponent<MeshRenderer>();
        mr.receiveShadows = true;
        var block = new MaterialPropertyBlock();
        var soot = new Color(0.17f, 0.155f, 0.155f);
        block.SetColor("_Color", soot);
        block.SetColor("_Fresh", soot);
        block.SetVector("_Cell", new Vector4(0f, 0f, 1f, 1f));
        block.SetFloat("_Metal", 0f);
        mr.SetPropertyBlock(block);
        if (burnt.Count >= 6) burnt.RemoveAt(0);
        burnt.Add(new BurntPlace { G = go, B = block, At = at, N = n, R = r, Born = Time.time, Lit = true, Ember = ember });
    }

    void BlastUpdate()
    {
        for (int i = burnt.Count - 1; i >= 0; i--)
        {
            var b = burnt[i];
            float age = Time.time - b.Born;
            // (its mark reused for another, or the map gone)
            if (b.G == null || !fxMarkInfo.ContainsKey(b.G) || b.G.GetComponent<MeshRenderer>().sharedMaterial != scorchMat || age > 12f)
            {
                burnt.RemoveAt(i);
                continue;
            }
            // the cracks: breathing, dying down
            float hot = Mathf.Clamp01(1f - age / 10f);
            hot *= hot * (0.82f + 0.18f * Mathf.PerlinNoise(Time.time * 3.1f, i * 9.7f));
            if (hot > 0.001f || b.Lit)
            {
                b.Lit = hot > 0.001f;
                var c = b.Ember * hot;
                b.B.SetVector("_Ember", new Vector4(c.r, c.g, c.b, 0f));
                b.G.GetComponent<MeshRenderer>().SetPropertyBlock(b.B);
            }
            // smoke off it, thick then thin
            if (age > 0.5f && age < 8f && Time.time >= b.Next)
            {
                b.Next = Time.time + (OnQuest ? 0.3f : 0.13f);
                float k = 1f - age / 8f, size = Random.Range(0.8f, 1.35f) * Mathf.Sqrt(b.R / 2.7f);
                float grey = Random.Range(0.17f, 0.30f);
                PuffAdd(b.At + Vector3.ProjectOnPlane(Rnd(b.R * 0.34f), b.N) + b.N * 0.1f, b.N * Random.Range(0.5f, 1.1f) + Rnd(0.12f), size * 0.25f, size * 1.6f, Random.Range(1.9f, 3.2f),
                    new Color(grey, grey * 0.97f, grey * 0.96f, 0.36f * k), b.At, b.N, SunAt(b.At + b.N * 0.6f), 0.8f, 0.42f, Random.Range(6f, 16f));
            }
            // a spark pops now and then
            if (age < 5f && Time.time >= b.Pop && fx?.Sparks != null)
            {
                b.Pop = Time.time + Random.Range(0.05f, 0.35f) * (1f + age);
                Vector3 p = b.At + Vector3.ProjectOnPlane(Rnd(b.R * 0.3f), b.N) + b.N * 0.03f;
                SparkOff(p, b.N * Random.Range(1.2f, 3.4f) + Rnd(0.6f), Random.Range(0.4f, 0.9f));
            }
        }
    }
}
