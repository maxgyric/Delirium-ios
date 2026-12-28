// Effects: blood (a spray and a mist where a bullet or a hard punch goes in, drops that fall and leave splats, a
// splat on the wall behind), tracers, sparks, the marks things leave. The blood itself: FxBlood.cs, FxPools.cs,
// Resources/Blood; a bullet meeting the world: FxHits.cs; the gun's end: FxGun.cs; dust and smoke: FxDust.cs. The rest made here (textures drawn in code, Hidden/Delirium/Fx in Resources): one
// particle system each, emitted into by hand (each particle its own place, speed, size), and a pool of marks
// (quads on the walls and floors, the oldest reused).
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class FxSet
    {
        public ParticleSystem Mist, Drops, Micro, Sparks, Dust, Flash, Tracer, Splash, Sweat;
        public Material Splat, Pool, Run;
        public Light Light;
    }
    FxSet fx;
    Vector3 fxMuzzlePos;
    int fxMuzzleFrame = -1;
    readonly List<GameObject> fxMarks = new List<GameObject>();
    int fxMarkNext;
    Mesh fxQuad;
    float fxLightT;
    static bool OnQuest => Application.platform == RuntimePlatform.Android;
    int FxMaxMarks => OnQuest ? 90 : 160;

    // ------------------------------------------------------------------ made once
    void FxMake()
    {
        if (fx != null) return;
        var sh = Shader.Find("Hidden/Delirium/Fx");
        if (sh == null) { Debug.LogWarning("[Sandbox] effects: no Hidden/Delirium/Fx shader"); fx = new FxSet(); return; }
        var blob = FxTex(64, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r); }, false);
        var soft = FxTex(64, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); float n = Mathf.PerlinNoise(x * 3f + 5f, y * 3f + 9f); return Mathf.Clamp01((1f - r) * (0.55f + 0.7f * n)) * Mathf.Clamp01(1f - r * r); }, false);
        var star = FxTex(64, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
            float rays = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 6f);
            return Mathf.Clamp01((1f - r) * (0.45f + rays * 0.8f) * 1.6f - r * 0.3f);
        }, false);
        var root = new GameObject("Effects");
        DontDestroyOnLoad(root);
        fx = new FxSet
        {
            Mist = FxSystem(root, "Blood mist", BloodMat("BloodDrop", 1f) ?? FxMat(sh, soft, false), 0.15f, OnQuest ? 80 : 200, false, 0f),
            Drops = FxSystem(root, "Blood drops", BloodMat("BloodDrop", 0f) ?? FxMat(sh, blob, false), 1f, OnQuest ? 160 : 400, true, 0.007f),
            Micro = FxSystem(root, "Blood specks", BloodMat("BloodDrop", 0f) ?? FxMat(sh, blob, false), 1f, OnQuest ? 80 : 220, true, 0.006f),
            Sparks = FxSystem(root, "Sparks", FxMat(sh, blob, false), 0.9f, OnQuest ? 120 : 300, true, 0.006f),
            Dust = FxSystem(root, "Dust", FxMat(sh, soft, false), -0.05f, OnQuest ? 80 : 200, false, 0f),
            Flash = FxSystem(root, "Muzzle flash", FxMat(sh, star, true), 0f, 40, false, 0f),
            Tracer = FxSystem(root, "Tracers", FxMat(sh, blob, true), 0f, 60, true, 0.0035f),
            Sweat = FxSystem(root, "Sweat", FxMat(sh, blob, false), 1f, OnQuest ? 40 : 140, true, 0.008f), // (FxFeel.cs)
            Splash = FxSystem(root, "Splash", FxMat(sh, soft, false), 1f, OnQuest ? 80 : 200, true, 0.02f), // (Water.cs)
            // (what blood leaves: FxPools.cs)
            Splat = BloodMat("BloodMark", 0f),
            Pool = BloodMat("BloodMark", 1f),
            Run = BloodMat("BloodMark", 2f),
        };
        // the drops and shells land; a drop leaves a splat where it does
        FxCollide(fx.Drops, 0.05f, 1f, true);
        FxSolid(fx.Drops, 1.15f);
        FxSolid(fx.Micro, 1.1f);
        BloodLoad(); // (FxBlood.cs)
        // sparks: brighter than white (they glow: Look.cs), thin, they bounce and die. Laid over what's behind, not added to
        // it: added to a sunlit floor they were lost
        FxCollide(fx.Sparks, 0.42f, 0.25f, false);
        FxSolid(fx.Sparks, 1.4f);
        fx.Sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial.renderQueue = 3015; // (over the dust they fly out of)
        if (!OnQuest)
        {
            fx.Sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_Color", new Color(6.5f, 3.1f, 1.1f, 1f));
            fx.Flash.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_Color", new Color(3.5f, 2.6f, 1.7f, 1f));
            fx.Tracer.GetComponent<ParticleSystemRenderer>().sharedMaterial.SetColor("_Color", new Color(3f, 2.1f, 1.2f, 1f));
        }
        FxSolid(fx.Sweat, 1.1f);
        var lgo = new GameObject("Muzzle light");
        lgo.transform.SetParent(root.transform, false);
        fx.Light = lgo.AddComponent<Light>();
        fx.Light.type = LightType.Point;
        fx.Light.color = new Color(1f, 0.75f, 0.4f);
        fx.Light.range = 5f;
        fx.Light.shadows = LightShadows.None;
        fx.Light.enabled = false;
        fxQuad = new Mesh { name = "mark" };
        fxQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        fxQuad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        fxQuad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        fxQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        fxQuad.RecalculateBounds();
    }

    static Material FxMat(Shader sh, Texture2D t, bool add, float offset = 0f)
    {
        var m = new Material(sh) { mainTexture = t, renderQueue = 3000 };
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(add ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_Offset", offset);
        return m;
    }

    static Texture2D FxTex(int n, Func<float, float, float> alpha, bool dark)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = (i + 0.5f) / n * 2f - 1f, y = (j + 0.5f) / n * 2f - 1f;
                byte a = (byte)(Mathf.Clamp01(alpha(x, y)) * 255f);
                byte c = dark ? (byte)(Mathf.Sqrt(x * x + y * y) < 0.22f ? 8 : 40) : (byte)255;
                px[j * n + i] = new Color32(c, c, c, a);
            }
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }

    static ParticleSystem FxSystem(GameObject root, string name, Material mat, float gravity, int max, bool stretch, float stretchBy)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true; // (always playing, emitting nothing by itself: Emit puts each particle in)
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.gravityModifier = gravity;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = ps.emission;
        em.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        // they fade out (and the puffs grow)
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        if (!stretch)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        }
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        if (stretch) { r.velocityScale = stretchBy; r.lengthScale = 1f; }
        r.maxParticleSize = 2f;
        ps.Play();
        return ps;
    }

    // a particle that stays whole till it dies (a drop: it goes when it lands), drawn `stretch` times its trail
    static void FxSolid(ParticleSystem ps, float stretch)
    {
        var col = ps.colorOverLifetime;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.lengthScale = stretch;
        r.minParticleSize = 0f;
    }

    void FxCollide(ParticleSystem ps, float bounce, float lifeLoss, bool tellMe)
    {
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = ParticleSystemCollisionQuality.Medium;
        c.collidesWith = VrWorldMask();
        c.bounce = bounce;
        c.dampen = 0.4f;
        c.lifetimeLoss = lifeLoss;
        c.radiusScale = 0.5f;
        c.sendCollisionMessages = tellMe;
        if (tellMe) ps.gameObject.AddComponent<FxDropLands>().G = this;
    }

    // ------------------------------------------------------------------ emitting
    static ParticleSystem.EmitParams P(Vector3 at, Vector3 v, float size, float life, Color c)
    {
        return new ParticleSystem.EmitParams
        {
            position = at, velocity = v, startSize = size, startLifetime = life, startColor = c,
            rotation = UnityEngine.Random.Range(0f, 360f), applyShapeToPosition = false,
        };
    }
    static void Emit(ParticleSystem ps, ParticleSystem.EmitParams p) { if (ps != null) ps.Emit(p, 1); }
    static Vector3 Rnd(float r) => UnityEngine.Random.insideUnitSphere * r;

    // (the blood's shaders have its colour; a mist's red and green say where in the noise it's torn from)
    static readonly Color kBlood = Color.white;
    static Color kBloodMist => new Color(UnityEngine.Random.value, UnityEngine.Random.value, 0f, UnityEngine.Random.Range(0.75f, 1f));

    // where something goes into a man, `dir` its way; amount: 1 a pistol's bullet
    void FxBlood(Vector3 at, Vector3 dir, float amount)
    {
        FxMake();
        if (fx.Mist == null) return;
        dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
        amount = Mathf.Clamp(amount, 0.2f, 3f);
        int mist = Mathf.RoundToInt(2 + amount * 2), drops = Mathf.RoundToInt((OnQuest ? 5 : 9) * amount);
        // the liquid itself: a blow's fan, or a bullet's jet on and a little back
        if (amount < 0.65f) BloodBurst(Splash.Punch, at, (dir + Vector3.up * 0.35f + Rnd(0.25f)), Vector3.zero, 0.3f + 0.45f * amount);
        else
        {
            BloodBurst(Splash.Exit, at + dir * 0.04f, dir + Rnd(0.12f), Vector3.zero, 0.42f + 0.26f * amount);
            BloodBurst(Splash.Entry, at, -dir + Rnd(0.2f), Vector3.zero, 0.45f + 0.15f * amount);
        }
        for (int i = 0; i < mist; i++)
            Emit(fx.Mist, P(at + Rnd(0.03f), dir * UnityEngine.Random.Range(0.2f, 1.6f) - dir * 0.6f * (i % 2) + Rnd(0.35f), UnityEngine.Random.Range(0.12f, 0.26f) * Mathf.Sqrt(amount), UnityEngine.Random.Range(0.3f, 0.6f), kBloodMist));
        for (int i = 0; i < drops; i++)
        {
            // most out the far side, some back toward the shooter
            Vector3 way = (i % 3 == 0 ? -dir * 0.6f : dir) + Rnd(0.55f) + Vector3.up * 0.25f;
            Emit(fx.Drops, P(at + Rnd(0.02f), way * UnityEngine.Random.Range(1.2f, 4.5f), DropSize(), UnityEngine.Random.Range(0.6f, 1.4f), kBlood));
        }
        // the wall behind him
        if (amount >= 0.6f) BloodOnWall(at + dir * 0.25f, dir, amount);
        // and a drip below
        if (amount >= 0.8f && Physics.Raycast(at, Vector3.down, out var floor, 2.5f, VrWorldMask(), QueryTriggerInteraction.Ignore) && FxCanMark(floor.collider))
            FxDropLanded(floor.point, floor.normal, floor.collider, Vector3.down * 4f, 1.8f, false);
    }

    // a drop's size: mostly small, now and then a fat one
    static float DropSize()
    {
        float u = UnityEngine.Random.value;
        return Mathf.Lerp(0.006f, 0.021f, u * u * u);
    }

    void FxTracer(Vector3 from, Vector3 to)
    {
        FxMake();
        if (fx.Tracer == null) return;
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 1.5f) return;
        WakeAdd(from, to); // (in slow motion the air stays bent where it went: FxSlow.cs)
        float speed = slowK > 0.4f ? 130f : 320f;
        Emit(fx.Tracer, P(from + d / dist * 0.6f, d / dist * speed, 0.025f, Mathf.Max(0.02f, (dist - 0.6f) / speed), new Color(1f, 0.85f, 0.55f, 0.85f)));
    }

    // (each frame) the muzzle's light goes out
    void FxUpdate()
    {
        FxRunsUpdate();
        WoundsUpdate();
        GoreUpdate();
        FallsUpdate();
        BloodUpdate();
        if (fx?.Light == null || !fx.Light.enabled) return;
        fxLightT -= Time.deltaTime;
        if (fxLightT <= 0f) fx.Light.enabled = false;
        else fx.Light.intensity *= 0.6f;
    }

    // ------------------------------------------------------------------ a bullet's way (every shot: Missed is called for each)
    // the man struck (his nearest part to the line), else the first thing of the map on it; the tracer from the
    // muzzle if one was just fired; a shotgun's pellets fanned out
    void FxBullet(Ray ray, Man struck, Gun shotWith = null)
    {
        var gun = shotWith ?? kGuns[weapon % kGuns.Length];
        if (gun.Fists) return;
        bool muzzle = fxMuzzleFrame == Time.frameCount;
        int pellets = gun.Pellets ? (OnQuest ? 5 : 8) : 1;
        float bullet = gun.Pellets ? 0.5f : Mathf.Lerp(0.78f, 1.7f, Mathf.Pow(Mathf.InverseLerp(15f, 150f, gun.Damage), 0.7f));
        for (int p = 0; p < pellets; p++)
        {
            Vector3 dir = ray.direction;
            if (p > 0) dir = (Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), ray.direction) * Quaternion.AngleAxis(UnityEngine.Random.Range(1f, 4f), Vector3.Cross(ray.direction, Vector3.up).normalized + Vector3.up * 0.001f) * ray.direction).normalized;
            Vector3 end = ray.origin + dir * 120f;
            if (p == 0 && struck != null && struck.Body != null && FxShotMan(new Ray(ray.origin, dir), struck, gun, out Vector3 at)) end = at;
            else if (p > 0 && struck != null && struck.Body != null && FxOnBody(new Ray(ray.origin, dir), struck, out Vector3 pin, out _, out Transform pbone, out _, out Vector3 pout))
            {
                // a shotgun's other pellets into him too: their holes (FxGore.cs)
                GoreShot(struck, pbone, pin, pout, dir, gun, GorePartRadius(struck, pbone), true);
                end = pin;
            }
            else if (Physics.Raycast(ray.origin, dir, out var hit, 300f, VrWorldMask(), QueryTriggerInteraction.Ignore))
            {
                var rb = hit.collider.attachedRigidbody;
                if (rb != null && hit.collider.transform.root.name.Contains("ragdoll")) FxBlood(hit.point, dir, gun.Pellets ? 0.4f : gun.Damage / 40f);
                else if ((rb == null || rb.GetComponent<VrHand>() == null) && !WaterCrossed(ray.origin, hit.point, out _)) FxImpact(hit.point, hit.normal, dir, hit.collider, hit.triangleIndex, bullet);
                end = hit.point;
            }
            if (WaterCrossed(ray.origin, end, out Vector3 wet)) FxWaterShot(wet, bullet); // (FxHits.cs)
            if (muzzle && (p == 0 || p % 2 == 1)) FxTracer(fxMuzzlePos, end);
        }
    }

    // the point on `ray` nearest a part of his (his bones' joints and their middles)
    static bool FxOnMan(Ray ray, Man m, out Vector3 at)
    {
        at = default;
        float best = 0.35f;
        bool any = false;
        foreach (var b in m.Body.Bones)
        {
            if (b == null) continue;
            for (int half = 0; half < 2; half++)
            {
                Vector3 p = half == 0 || b.parent == null ? b.position : (b.position + b.parent.position) * 0.5f;
                float along = Vector3.Dot(p - ray.origin, ray.direction);
                if (along <= 0f) continue;
                Vector3 q = ray.origin + ray.direction * along;
                float d = (q - p).magnitude;
                if (d < best) { best = d; at = q; any = true; }
            }
        }
        return any;
    }

    // ------------------------------------------------------------------ marks
    static bool FxCanMark(Collider c)
    {
        if (c == null) return false;
        var rb = c.attachedRigidbody;
        if (rb != null && (!rb.isKinematic || c.transform.root.name.Contains("ragdoll") || rb.GetComponent<VrHand>() != null)) return false;
        return c.gameObject.layer != kUiLayer && c.gameObject.layer != 2;
    }

    GameObject FxMark(Material mat, Vector3 at, Vector3 normal, float size, Color tint, Collider on)
    {
        if (mat == null || fxQuad == null) return null;
        GameObject g = null;
        if (fxMarks.Count < FxMaxMarks)
        {
            g = new GameObject("Mark");
            g.AddComponent<MeshFilter>().sharedMesh = fxQuad;
            var r = g.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            fxMarks.Add(g);
        }
        else
        {
            int n = fxMarks.Count;
            for (int tries = 0; tries < n * 2 && fxMarks.Count > 0 && g == null; tries++)
            {
                fxMarkNext = (fxMarkNext + 1) % fxMarks.Count;
                g = fxMarks[fxMarkNext];
                // (a grown pool only if there's nothing else)
                if (g != null && tries < n && fxMarkInfo.TryGetValue(g, out var old) && old.Pool && old.Size > 0.25f) { g = null; continue; }
                if (g == null) { fxMarks.RemoveAt(fxMarkNext); fxMarkNext = Mathf.Max(0, fxMarkNext - 1); }
            }
            if (g == null) return null;
        }
        if (fxMarkInfo.TryGetValue(g, out var was) && was.Pool)
            foreach (var o in pools) if (o != was && PoolsMeet(o, was)) o.Grew = true; // (those round it: it's gone)
        fxMarkInfo[g] = new MarkInfo { Normal = normal, Size = size, Pool = mat == fx.Pool, Hole = mat == holeMat };
        var mr = g.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        var mpb = new MaterialPropertyBlock();
        mpb.SetColor("_Color", tint);
        mr.SetPropertyBlock(mpb);
        // on what moves (a door, a lift): with it; else in the world
        Transform parent = on != null && on.attachedRigidbody != null && on.attachedRigidbody.isKinematic ? on.transform : null;
        g.transform.SetParent(null, false);
        g.transform.localScale = Vector3.one * size;
        g.transform.SetPositionAndRotation(at + normal * 0.006f, Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f)));
        if (parent != null) g.transform.SetParent(parent, true);
        var mk = fxMarkInfo[g];
        mk.T = g.transform; mk.On = parent; mk.At = mk.T.position;
        if (mat == fx.Pool || mat == fx.Splat) BloodMarkMade(g, fxMarkInfo[g]); // (FxPools.cs)
        return g;
    }

    // (map change) the marks go with the old map
    void FxClearMarks()
    {
        foreach (var g in fxMarks) if (g != null) Destroy(g);
        fxMarks.Clear();
        fxMarkInfo.Clear();
        FxRunsClear();
        BloodClear();
        fxMarkNext = 0;
    }

    // a blood drop that landed: a small splat (a few a second at most)
    public class FxDropLands : MonoBehaviour
    {
        public Game G;
        readonly List<ParticleCollisionEvent> events = new List<ParticleCollisionEvent>();
        float budget;
        ParticleSystem ps;

        void Update() => budget = Mathf.Min(budget + Time.deltaTime * 25f, 10f);

        void OnParticleCollision(GameObject other)
        {
            if (G == null || budget < 1f) return;
            if (ps == null) ps = GetComponent<ParticleSystem>();
            var c = other != null ? other.GetComponent<Collider>() : null;
            if (!FxCanMark(c)) return;
            int n = ps.GetCollisionEvents(other, events);
            for (int i = 0; i < n && budget >= 1f; i++)
            {
                budget -= 1f;
                G.FxDropLanded(events[i].intersection, events[i].normal, c, events[i].velocity, 1f, false);
            }
        }
    }
}
