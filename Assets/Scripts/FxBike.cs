// The motorbike's: tyres that slide smoke and leave rubber on the road, dust and dirt off the wheels where there is any,
// a landing's dust; the bike on its side throws sparks as it scrapes along and leaves a scratch.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    struct SkidQuad { public Vector3 A0, A1, B0, B1; public float A, B, V0, V1; }
    class SkidLine { public bool On; public Vector3 P, L, R; public float A, V; }
    readonly List<SkidQuad> skids = new List<SkidQuad>();
    readonly SkidLine[] skidLines = { new SkidLine(), new SkidLine(), new SkidLine() }; // front wheel, rear, the wreck
    int SkidMax => OnQuest ? 220 : 520;
    Mesh skidMesh;
    Material skidMat;
    bool skidDirty;
    readonly List<Vector3> skV = new List<Vector3>();
    readonly List<Vector2> skU = new List<Vector2>();
    readonly List<Color32> skC = new List<Color32>();
    readonly List<int> skI = new List<int>();
    Vector3 bikeFxWas;
    bool bikeFxHas;
    readonly float[] tyreSmoke = new float[2], tyreDust = new float[2];
    float bikeFxAir, scrapeSpark, scrapeRun, scrapeSound;

    void BikeFx(float dt)
    {
        if (bikeGo == null) { bikeFxHas = false; SkidsDraw(); return; }
        if (dt > 0f && cam != null)
        {
            Vector3 pos = bikeGo.transform.position, vel = bikeFxHas ? (pos - bikeFxWas) / dt : Vector3.zero;
            bool jumped = vel.sqrMagnitude > 90f * 90f; // (put somewhere else)
            bikeFxWas = pos;
            bikeFxHas = true;
            if (!jumped && (pos - cam.transform.position).sqrMagnitude < 70f * 70f)
            {
                if (bikeWreck != null) { skidLines[0].On = skidLines[1].On = false; WreckScrapes(dt); }
                else { skidLines[2].On = false; TyresFx(dt, vel); }
            }
        }
        SkidsDraw();
    }

    void TyresFx(float dt, Vector3 vel)
    {
        var t = bikeGo.transform;
        float along = Vector3.Dot(vel, t.forward), side = Mathf.Abs(Vector3.Dot(vel, t.right)), fast = vel.magnitude;
        bool any = false;
        for (int w = 0; w < 2; w++)
        {
            int g = w * 7;
            if (!riding || bikeGround[g] < 0.5f || bikeOut[23 + w] < 0.5f) { skidLines[w].On = false; continue; }
            any = true;
            Vector3 p = FromGta(bikeGround, g + 1), n = FromGta(bikeGround, g + 4);
            n = n.sqrMagnitude > 0.1f ? n.normalized : Vector3.up;
            // how much it slides: sideways, spinning up or held by the brake (the tyre's own slip: lib.rs), a hard start
            float slide = Mathf.Clamp01((side - 1.3f) / 3.5f);
            slide = Mathf.Max(slide, Mathf.Clamp01((Mathf.Abs(bikeOut[28 + w]) - 0.16f) * 2.6f) * Mathf.Clamp01(fast / 3f + bikeIn[0]));
            if (bikeIn[1] > 0.5f && fast > 6f) slide = Mathf.Max(slide, (w == 1 ? 0.62f : 0.3f) * Mathf.Clamp01((fast - 6f) / 6f));
            if (w == 1 && bikeIn[0] > 0.5f && along < 7f && along > -1f) slide = Mathf.Max(slide, 0.75f * (1f - Mathf.Clamp01(along / 7f)));
            var hitOn = GroundUnder(p + n * 0.1f, 0.5f, out var under) ? under.collider : null;
            var s = SurfOf(hitOn, hitOn != null ? under.triangleIndex : -1, out Color own);
            float soft = s == Surf.Earth ? 1f : 0f, lit = 1f;
            // rubber smoke
            tyreSmoke[w] = slide > 0.18f && soft < 0.5f && s != Surf.Water ? tyreSmoke[w] + slide * dt * (OnQuest ? 10f : 26f) : 0f;
            for (int tries = 0; tyreSmoke[w] >= 1f && tries < 3; tries++)
            {
                tyreSmoke[w] -= 1f;
                lit = SunAt(p + n * 0.3f);
                float size = Mathf.Lerp(0.55f, 1.5f, slide) * Random.Range(0.75f, 1.25f);
                PuffAdd(p + n * 0.08f - t.forward * Random.Range(0.05f, 0.3f), vel * Random.Range(0.06f, 0.22f) - t.forward * (w == 1 ? bikeIn[0] * 1.4f : 0f) + n * Random.Range(0.25f, 0.8f) + Rnd(0.35f), size * 0.25f, size, Random.Range(0.9f, 1.9f),
                    new Color(0.90f, 0.90f, 0.92f, Mathf.Lerp(0.08f, 0.31f, slide)), p, n, lit, 2.2f, 0.4f, Random.Range(8f, 18f));
            }
            // what the wheel throws up: a lot off earth, a breath of it off a road
            float throwUp = soft > 0f ? Mathf.Clamp01((fast - 2f) / 10f) + slide : Mathf.Clamp01((fast - 11f) / 25f) * 0.35f * Mathf.Min(Dusty(s), 1f);
            tyreDust[w] = Mathf.Min(tyreDust[w] + throwUp * dt * (OnQuest ? 8f : 20f), 3f);
            if (tyreDust[w] >= 1f)
            {
                tyreDust[w] -= 1f;
                float size = Random.Range(0.5f, 1.0f) * Mathf.Lerp(0.7f, 1.5f, throwUp);
                PuffAdd(p + n * 0.06f, vel * 0.18f - t.forward * 0.6f + n * Random.Range(0.3f, 0.9f) + Rnd(0.3f), size * 0.35f, size, Random.Range(0.8f, 1.7f), DustColour(s, own, soft > 0f ? 0.42f : 0.16f), p, n, SunAt(p + n * 0.3f), 2.4f, 0.12f, Random.Range(10f, 20f));
                if (soft > 0f && w == 1 && Random.value < 0.7f) Chips(p + n * 0.03f, n, n * 1.2f - t.forward * (1f + bikeIn[0]), s, own, 2, 0.9f);
            }
            // rubber on the road
            if (slide > 0.2f && s != Surf.Water && FxCanMark(hitOn)) SkidAdd(w, p + n * 0.012f, n, 0.055f, Mathf.Lerp(0.25f, 0.85f, slide) * (soft > 0f ? 0.5f : 1f));
            else skidLines[w].On = false;
        }
        // down from a jump
        if (!any) bikeFxAir += riding ? dt : 0f;
        else
        {
            if (bikeFxAir > 0.3f) { FxLanded(bikeGo.transform.position, 1f + bikeFxAir * 1.6f); Kick(bikeGo.transform.position, Mathf.Clamp01(bikeFxAir * 0.45f), 14f); }
            bikeFxAir = 0f;
        }
    }

    // on its side, sliding
    void WreckScrapes(float dt)
    {
        Vector3 v = bikeWreck.linearVelocity;
        float fast = v.magnitude;
        if (fast < 1f || bikeBox == null) { skidLines[2].On = false; return; }
        // its lowest corner: that's what scrapes
        Vector3 low = Vector3.zero;
        float y = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            var c = bikeBox.center + Vector3.Scale(bikeBox.size * 0.5f, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1));
            Vector3 p = bikeGo.transform.TransformPoint(c);
            if (p.y < y) { y = p.y; low = p; }
        }
        if (!BikeGround(low, 0.3f, out var g)) { skidLines[2].On = false; return; }
        var s = SurfOf(g.collider, g.triangleIndex, out Color own);
        float k = Mathf.Clamp01(fast / 14f);
        FxMake();
        if (s != Surf.Earth && s != Surf.Cloth && s != Surf.Water && fx.Sparks != null)
        {
            scrapeSpark += dt * Mathf.Lerp(20f, OnQuest ? 80f : 340f, k);
            for (int i = 0; scrapeSpark >= 1f && i < 16; i++)
            {
                scrapeSpark -= 1f;
                SparkOff(g.point + g.normal * 0.02f + Rnd(0.05f), v * Random.Range(0.25f, 0.95f) + g.normal * Random.Range(0.8f, 3.8f) + Rnd(1.4f), Random.Range(0.3f, 0.95f), 2.1f);
            }
            SkidAdd(2, g.point + g.normal * 0.011f, g.normal, 0.018f, 0.55f * Mathf.Clamp01(k * 2f));
        }
        else skidLines[2].On = false;
        scrapeRun += fast * dt;
        if (scrapeRun > 0.3f)
        {
            scrapeRun = 0f;
            float size = Mathf.Lerp(0.5f, 1.2f, k) * Random.Range(0.8f, 1.2f);
            PuffAdd(g.point + g.normal * 0.1f + Rnd(0.15f), v * 0.2f + g.normal * 0.5f + Rnd(0.3f), size * 0.4f, size, Random.Range(0.8f, 1.5f), DustColour(s, own, Mathf.Max(Dusty(s), 0.4f) * Mathf.Lerp(0.2f, 0.45f, k)), g.point, g.normal, SunAt(g.point + g.normal * 0.3f), 2.6f, 0.1f, Random.Range(10f, 20f));
        }
        if (Time.time >= scrapeSound)
        {
            scrapeSound = Time.time + 0.16f;
            Play(Sfx.Scrape, g.point, Mathf.Lerp(0.12f, 0.6f, k));
        }
    }

    // the world under the bike, not the bike
    bool BikeGround(Vector3 p, float reach, out RaycastHit hit)
    {
        hit = default;
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.25f, Vector3.down, dustHits, reach + 0.25f, VrWorldMask(), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = dustHits[i];
            if (h.distance >= best || bikeOwn.Contains(h.collider) || (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic)) continue;
            best = h.distance;
            hit = h;
        }
        return best < float.MaxValue;
    }

    // ------------------------------------------------------------------ the marks: strips, joined point to point
    void SkidAdd(int line, Vector3 p, Vector3 n, float half, float alpha)
    {
        var l = skidLines[line];
        if (!l.On) { l.On = true; l.P = p; l.L = l.R = Vector3.zero; l.A = 0f; return; }
        Vector3 go = p - l.P;
        float far = go.magnitude;
        if (far < 0.11f) return;
        if (far > 3f) { l.On = false; return; }
        Vector3 across = Vector3.Cross(n, go / far).normalized * half, a = p - across, b = p + across;
        if (l.L == Vector3.zero) { l.L = l.P - across; l.R = l.P + across; }
        if (skids.Count >= SkidMax) skids.RemoveAt(0);
        skids.Add(new SkidQuad { A0 = l.L, A1 = l.R, B0 = a, B1 = b, A = l.A, B = alpha, V0 = l.V, V1 = l.V + far });
        l.V += far;
        l.P = p; l.L = a; l.R = b; l.A = alpha;
        skidDirty = true;
    }

    void SkidsDraw()
    {
        if (skids.Count == 0) return;
        if (skidMat == null)
        {
            var sh = Shader.Find("Hidden/Delirium/Fx");
            if (sh == null) { skids.Clear(); return; }
            // a tread's rubber: ribs along it, worn, soft at the sides
            var tex = FxTex(64, (x, y) => Mathf.Clamp01((1f - Mathf.Abs(x)) * 5f) * (0.62f + 0.38f * Mathf.Abs(Mathf.Sin(x * 7.5f))) * (0.72f + 0.5f * (Mathf.PerlinNoise(x * 6f + 4f, y * 3f + 2f) - 0.5f)), false);
            tex.wrapMode = TextureWrapMode.Repeat;
            skidMat = FxMat(sh, tex, false, -2f);
            skidMat.renderQueue = 2480;
            skidMesh = new Mesh { name = "skids" };
            skidMesh.MarkDynamic();
            skidDirty = true;
        }
        if (skidDirty)
        {
            skidDirty = false;
            skV.Clear(); skU.Clear(); skC.Clear(); skI.Clear();
            int n = skids.Count;
            for (int i = 0; i < n; i++)
            {
                var q = skids[i];
                float old = Mathf.Clamp01((i + SkidMax - n) / (SkidMax * 0.2f)); // (the first of them fade as room runs out)
                int o = skV.Count;
                skV.Add(q.A0); skV.Add(q.A1); skV.Add(q.B1); skV.Add(q.B0);
                skU.Add(new Vector2(0.03f, q.V0 * 1.4f)); skU.Add(new Vector2(0.97f, q.V0 * 1.4f)); skU.Add(new Vector2(0.97f, q.V1 * 1.4f)); skU.Add(new Vector2(0.03f, q.V1 * 1.4f));
                Color32 a = new Color(0.035f, 0.032f, 0.035f, q.A * old), b = new Color(0.035f, 0.032f, 0.035f, q.B * old);
                skC.Add(a); skC.Add(a); skC.Add(b); skC.Add(b);
                skI.Add(o); skI.Add(o + 1); skI.Add(o + 2); skI.Add(o); skI.Add(o + 2); skI.Add(o + 3);
            }
            skidMesh.Clear();
            skidMesh.SetVertices(skV);
            skidMesh.SetUVs(0, skU);
            skidMesh.SetColors(skC);
            skidMesh.SetTriangles(skI, 0, true);
        }
        Graphics.DrawMesh(skidMesh, Matrix4x4.identity, skidMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }
}
