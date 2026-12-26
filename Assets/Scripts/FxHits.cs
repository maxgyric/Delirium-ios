// A bullet meeting the world, by what it meets: stone flakes and smokes, metal sparks and rings, wood splinters, earth
// jumps, water stands up in a column. What a surface is: a map's by its material's name (GMod's say it:
// "concrete/...", "metal/..."), the sandbox's own is stone.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    enum Surf { Stone, Metal, Wood, Earth, Glass, Cloth, Water }
    readonly Dictionary<Material, Surf> surfs = new Dictionary<Material, Surf>();
    Material holeMat;
    bool holeTried;

    static readonly (Surf s, string[] w)[] kSurfWords =
    {
        (Surf.Glass, new[] { "glass", "window" }),
        (Surf.Metal, new[] { "metal", "steel", "iron", "grate", "vent", "pipe", "vehicle", "duct", "chain", "rust", "copper", "alumin", "locker", "barrel", "chrome" }),
        (Surf.Wood, new[] { "wood", "plank", "crate", "pallet", "bark", "furniture", "cabinet", "parquet", "door", "ply" }),
        (Surf.Cloth, new[] { "carpet", "cloth", "fabric", "curtain", "couch", "mattress", "leather" }),
        (Surf.Earth, new[] { "dirt", "grass", "sand", "mud", "gravel", "nature", "snow", "soil", "leaves", "forest", "foliage", "ground" }),
    };

    static Surf SurfNamed(string name)
    {
        name = name.ToLowerInvariant();
        // ("sandstone" is stone, not sand)
        if (name.Contains("stone") || name.Contains("concrete") || name.Contains("brick") || name.Contains("plaster") || name.Contains("tile")) return Surf.Stone;
        foreach (var k in kSurfWords)
            foreach (var w in k.w) if (name.Contains(w)) return k.s;
        return Surf.Stone;
    }

    // what the thing hit there is made of, and its own colour (a guess for a textured one)
    Surf SurfOf(Collider c, int triangle, out Color own)
    {
        own = new Color(0.62f, 0.59f, 0.55f);
        if (c == null) return Surf.Stone;
        var r = c.GetComponent<Renderer>();
        Material m = null;
        if (r != null)
        {
            var all = r.sharedMaterials;
            int k = 0;
            if (all.Length > 1 && triangle >= 0 && c is MeshCollider mc && mc.sharedMesh != null)
                for (int i = 0; i < mc.sharedMesh.subMeshCount && i < all.Length; i++)
                {
                    var sub = mc.sharedMesh.GetSubMesh(i);
                    if (triangle * 3 >= sub.indexStart && triangle * 3 < sub.indexStart + sub.indexCount) { k = i; break; }
                }
            m = all.Length > 0 ? all[Mathf.Min(k, all.Length - 1)] : null;
        }
        string root = c.transform.root.name;
        if (m == null) return root.Contains("Bike") || root.Contains("Swing") ? Surf.Metal : Surf.Stone;
        if (!surfs.TryGetValue(m, out var s))
        {
            s = root.Contains("Bike") || root.Contains("Swing") ? Surf.Metal : mapRoot != null ? SurfNamed(m.name) : Surf.Stone;
            if (surfs.Count > 600) surfs.Clear();
            surfs[m] = s;
        }
        if (m.HasProperty("_Color") && (m.mainTexture == null || m.mainTexture == Texture2D.whiteTexture)) own = m.color;
        else if (s == Surf.Wood) own = new Color(0.46f, 0.33f, 0.21f);
        else if (s == Surf.Earth) own = new Color(0.34f, 0.29f, 0.20f);
        else if (s == Surf.Metal) own = new Color(0.40f, 0.42f, 0.44f);
        return s;
    }

    // a bullet on the map; k: how big a bullet (a pistol's 1, a pellet 0.5)
    void FxImpact(Vector3 at, Vector3 normal, Vector3 dir, Collider on, int triangle = -1, float k = 1f)
    {
        FxMake();
        if (fx.Sparks == null) return;
        dir.Normalize();
        var s = SurfOf(on, triangle, out Color own);
        Vector3 off = Vector3.Reflect(dir, normal), way = (normal * 1.1f + off * 0.55f + Rnd(0.12f)).normalized;
        float lit = SunAt(at + normal * 0.1f), far = cam != null ? Vector3.Distance(cam.transform.position, at) : 0f;
        bool near = far < 45f;
        float wide = Mathf.Sqrt(k); // (a pellet's puff isn't half a bullet's)
        float d = s == Surf.Metal ? 0.35f : s == Surf.Glass ? 0.4f : s == Surf.Wood ? 0.6f : s == Surf.Earth ? 1.25f : 1f;
        // the jet out of it, quick; then what hangs in the air
        JetAdd(at, normal, way, Random.Range(0.42f, 0.62f) * wide * Mathf.Sqrt(d), Random.Range(0.45f, 0.7f) * Mathf.Sqrt(k), DustColour(s, own, 0.8f * Mathf.Sqrt(d) * wide), lit);
        if (near)
        {
            int n = k < 0.7f ? 1 : 2;
            for (int i = 0; i < n; i++)
            {
                float size = Random.Range(0.30f, 0.50f) * wide * Mathf.Sqrt(d);
                PuffAdd(at + normal * (0.06f + 0.07f * i) * k, way * Random.Range(0.7f, 1.9f) * k + Rnd(0.3f), size * 0.35f, size * 1.25f, Random.Range(0.9f, 1.7f), DustColour(s, own, 0.32f * d * wide), at, normal, lit, 3.4f, 0.05f, 8f);
            }
        }
        if (s == Surf.Metal)
        {
            int n = Mathf.RoundToInt((OnQuest ? 7 : 16) * k);
            for (int i = 0; i < n; i++) SparkOff(at + normal * 0.01f, (off * 0.8f + normal * 0.45f + Rnd(0.6f)) * Random.Range(2.5f, 9f), Random.Range(0.25f, 0.8f));
            SparkBurst(at + normal * 0.07f * k, 0.15f * k);
            if (Random.value < 0.7f) Play(Sfx.Ping, at, 0.5f * Mathf.Sqrt(k));
        }
        else if (s == Surf.Stone && Random.value < 0.45f)
            for (int i = 0; i < 4; i++) SparkOff(at + normal * 0.01f, (off * 0.7f + normal * 0.6f + Rnd(0.6f)) * Random.Range(2f, 6f), Random.Range(0.12f, 0.35f));
        if (near && s != Surf.Metal && s != Surf.Cloth) Chips(at, normal, way, s, own, Mathf.RoundToInt((s == Surf.Wood ? 8 : 7) * k * Random.Range(0.7f, 1.2f)), Mathf.Lerp(0.75f, 1.2f, k - 0.3f));
        if (FxCanMark(on)) BulletHole(at, normal, s, own, k, on);
    }

    static readonly Color kSpark = new Color(1f, 0.78f, 0.42f, 1f);
    void SparkOff(Vector3 at, Vector3 v, float life, float big = 1f) => Emit(fx.Sparks, P(at, v, Random.Range(0.006f, 0.013f) * big, life, Color.Lerp(kSpark, Color.white, Random.value * 0.5f)));
    void SparkBurst(Vector3 at, float size) => Emit(fx.Flash, P(at, Vector3.zero, size, 0.045f, new Color(1f, 0.85f, 0.6f, 0.9f)));

    // ------------------------------------------------------------------ the mark it leaves (Tools/fx/marks.py)
    void BulletHole(Vector3 at, Vector3 normal, Surf s, Color own, float k, Collider on)
    {
        if (!holeTried)
        {
            holeTried = true;
            var sh = Shader.Find("Hidden/Delirium/Hole");
            var t = Resources.Load<Texture2D>("Fx/Marks");
            if (sh != null && t != null) holeMat = new Material(sh) { mainTexture = t };
            else Debug.LogWarning("[Fx] no bullet marks");
        }
        if (holeMat == null) return;
        int row = s == Surf.Metal || s == Surf.Glass ? 1 : s == Surf.Wood ? 2 : s == Surf.Earth || s == Surf.Cloth ? 3 : 0;
        float size = (row == 0 ? Random.Range(0.13f, 0.20f) : row == 1 ? Random.Range(0.12f, 0.16f) : row == 2 ? Random.Range(0.17f, 0.23f) : Random.Range(0.14f, 0.20f)) * Mathf.Lerp(0.6f, 1.25f, Mathf.InverseLerp(0.4f, 1.6f, k));
        var g = FxMark(holeMat, at, normal, size, own, on);
        if (g == null) return;
        // wood: torn along its grain, upright; the rest any way round
        if (row == 2 && Mathf.Abs(normal.y) < 0.7f) g.transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
        var r = g.GetComponent<MeshRenderer>();
        r.receiveShadows = true;
        var b = new MaterialPropertyBlock();
        b.SetColor("_Color", own);
        b.SetColor("_Fresh", row == 1 ? new Color(0.86f, 0.87f, 0.88f) : row == 2 ? new Color(0.87f, 0.70f, 0.47f) : row == 3 ? Color.Lerp(own, new Color(0.40f, 0.31f, 0.22f), 0.6f) : Color.Lerp(own, new Color(0.87f, 0.84f, 0.79f), 0.7f));
        b.SetVector("_Cell", new Vector4(Random.Range(0, 4) * 0.25f, 0.75f - row * 0.25f, 0.25f, 0.25f));
        b.SetFloat("_Metal", row == 1 ? 1f : 0f);
        r.SetPropertyBlock(b);
    }

    // ------------------------------------------------------------------ into water
    // where the line from `from` to `to` goes under a map's water, if it does
    bool WaterCrossed(Vector3 from, Vector3 to, out Vector3 at)
    {
        at = default;
        if (waterTri.Count == 0 || to.y >= from.y - 0.01f) return false;
        float lvl = WaterLevel(to, 0.05f, 60f);
        // (the ray went on past the water's floor: look where it ended, then nearer)
        for (int i = 1; float.IsNaN(lvl) && i < 6; i++) lvl = WaterLevel(Vector3.Lerp(to, from, i / 6f), 0.05f, 60f);
        if (float.IsNaN(lvl) || lvl >= from.y || lvl <= to.y) return false;
        at = Vector3.Lerp(from, to, (from.y - lvl) / (from.y - to.y));
        return !float.IsNaN(WaterLevel(at, 0.3f, 0.3f));
    }

    void FxWaterShot(Vector3 at, float k)
    {
        FxMake();
        float lit = SunAt(at + Vector3.up * 0.2f);
        var white = DustColour(Surf.Water, Color.white, 0.8f);
        JetAdd(at, Vector3.up, Vector3.up + Rnd(0.1f), Random.Range(0.8f, 1.15f) * k, 0.75f, white, lit);
        white.a = 0.3f;
        PuffAdd(at + Vector3.up * 0.2f, Vector3.up * 0.8f, 0.2f, 0.6f * k, 0.9f, white, at, Vector3.up, lit, 2f, -0.8f);
        if (fx.Splash != null)
            for (int i = 0; i < (OnQuest ? 8 : 18); i++)
                Emit(fx.Splash, P(at, (Vector3.up * Random.Range(1.5f, 4.5f) + Rnd(1.1f)) * Mathf.Sqrt(k), Random.Range(0.015f, 0.04f), Random.Range(0.4f, 0.9f), new Color(0.9f, 0.96f, 1f, 0.8f)));
        Play(Sfx.Splash, at, 0.22f * k);
    }
}
