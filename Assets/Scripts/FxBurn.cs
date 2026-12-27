// A burning man, cartoon style, in 3D (the stylized-vfx-master look; Hidden/Delirium/Burn3D draws the fire,
// Hidden/Delirium/Burn the soft glow). On his parts, round flames of a few tongues; each flame's tip is a point on a
// soft spring that the air pushes: it trails behind him when he moves, stretches long and thin when he's fast,
// ripples harder, and when he stops it swings back past upright and settles. Drops of flame break off the tips and
// rise cooling and eaten away; little diamond embers; round smoke puffs with a warm underside; a warm glow round him
// and on the floor under him. It catches whenever a man's FireLeft is above 0 (the Fire tool, a blast's fireball:
// Game.Blast), spreading from his middle out with a soft overshoot; when it ends each flame shrinks away gently and
// leaves a little puff; in water it goes out at once in white steam. Many shapes to a mesh: a few draws for every burning man.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    // where the flames sit: round a point between two bones (at), on his surface (the limb's thickness out from the
    // bone), so many flames round it (turning with the limb), their size. The torso's first flame is the biggest: one
    // main shape, the limbs' smaller.
    static readonly (string a, string b, float at, float thick, int count, float size)[] kBurnSites =
    {
        ("Spine2", "Neck", .3f, .13f, 4, 1f),
        ("Hips", "Spine1", .2f, .13f, 3, .8f),
        ("Head", null, 0f, .11f, 3, .62f),
        ("LeftArm", "LeftForeArm", .5f, .055f, 2, .5f),
        ("RightArm", "RightForeArm", .5f, .055f, 2, .5f),
        ("LeftForeArm", "LeftHand", .6f, .045f, 2, .42f),
        ("RightForeArm", "RightHand", .6f, .045f, 2, .42f),
        ("LeftUpLeg", "LeftLeg", .45f, .075f, 3, .55f),
        ("RightUpLeg", "RightLeg", .45f, .075f, 3, .55f),
        ("LeftLeg", "LeftFoot", .5f, .055f, 2, .45f),
        ("RightLeg", "RightFoot", .5f, .055f, 2, .45f),
    };
    const float kBurnFlameH = .44f, kBurnFlameR = .18f; // a size 1 flame on a 1.75 m man: its height, its radius
    // the flame's tip on its spring: stiffness, damping (under critical: it swings past and settles), how the air leans it
    const float kBurnK = 70f, kBurnD = 8.5f, kBurnWind = .38f;
    // the parts that catch fire when they're in a blast's fireball
    static readonly string[] kBurnTouch = { "Hips", "Spine2", "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLeg", "RightLeg" };

    class BurnSite
    {
        public Transform A, B;
        public float At, Size, Thick, Ang, Seed, Delay, OutAt, NextLick, H, R, Face = 1f;
        public Vector3 Pos, Vel, Tip, TipV;
        public bool Moved, Gone;
    }
    class Burner
    {
        public Man M;
        public float T, OutT = -1f, Scale = 1f, NextEmber, NextPuff;
        public bool Steam;
        public readonly List<BurnSite> Sites = new List<BurnSite>();
    }
    struct BurnBit { public int Kind; public Vector3 P0, V; public float Born, Life, Size, Seed, Buoy, Heat; }

    // one shape's copies this frame: 32 of them in one mesh, their numbers in the shader's arrays. (Not GPU instancing:
    // Unity strips those variants from a build when only materials made in code want them; the first try drew nothing.)
    const int kBurnCopies = 32;
    class BurnSet
    {
        public Mesh Mesh;
        public Material Mat;
        public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        public readonly List<Vector4> P = new List<Vector4>(), A = new List<Vector4>(), B = new List<Vector4>(), C = new List<Vector4>();
        public readonly Vector4[] p = new Vector4[kBurnCopies], a = new Vector4[kBurnCopies], b = new Vector4[kBurnCopies], c = new Vector4[kBurnCopies];
        public void Clear() { P.Clear(); A.Clear(); B.Clear(); C.Clear(); }
        public void Add(Vector3 at, float w, Vector4 aa, Vector4 bb, Vector4 cc) { P.Add(new Vector4(at.x, at.y, at.z, w)); A.Add(aa); B.Add(bb); C.Add(cc); }
        // a solid thing: where, turned, how wide and how long
        public void Add(Vector3 at, Quaternion q, float wide, float tall, Vector4 cc) { Add(at, tall, new Vector4(q.x, q.y, q.z, q.w), new Vector4(wide, 0f, 0f, 0f), cc); }
    }

    readonly List<Burner> burners = new List<Burner>();
    readonly List<BurnBit> burnBits = new List<BurnBit>();
    BurnSet burnFlames, burnDrops, burnPuffs, burnEmbers;
    readonly List<Vector3> burnV = new List<Vector3>();
    readonly List<Vector4> burnU0 = new List<Vector4>(), burnU1 = new List<Vector4>();
    readonly List<int> burnI = new List<int>();
    readonly RaycastHit[] burnHits = new RaycastHit[12];
    static readonly int kIdA = Shader.PropertyToID("_A"), kIdB = Shader.PropertyToID("_B"), kIdC = Shader.PropertyToID("_C"),
        kIdP = Shader.PropertyToID("_P"), kIdN = Shader.PropertyToID("_N");
    Mesh burnGlowMesh;
    Material burnGlowMat;
    bool burnMade, burnNoShader;
    bool blastFire = true; // a blast's fireball sets the men in it alight (Settings > Blast)

    // ------------------------------------------------------------------ catching fire
    /// Sets him alight (Delirium's burning reaction, 7 s of fire); the flames come by themselves (BurnUpdate).
    void Ignite(Man m)
    {
        if (m == null || m.Body == null || m.Killed) return;
        if (m.FireLeft <= 0f) nm.OnFire(m.Body.transform, true, m.Health);
        m.FireLeft = 7f;
        m.FireTick = 1f;
    }

    /// Whether any of his parts is in a fireball: a round column on c, r wide each way, top high.
    bool InFireball(Man m, Vector3 c, float r, float top)
    {
        foreach (var name in kBurnTouch)
        {
            var b = m.Body.Bone(name);
            if (b == null) continue;
            Vector3 d = b.position - c;
            if (d.y > -.6f && d.y < top && d.x * d.x + d.z * d.z < r * r) return true;
        }
        return false;
    }

    /// Put out by water: every flame out at once, in steam.
    void BurnDouse(Man m)
    {
        var b = BurnerOf(m);
        if (b == null || b.OutT >= 0f) return;
        b.Steam = true;
        b.OutT = 0f;
        foreach (var s in b.Sites) s.OutAt = UnityEngine.Random.Range(0f, .12f);
    }

    Burner BurnerOf(Man m)
    {
        foreach (var b in burners) if (b.M == m) return b;
        return null;
    }

    void BurnStart(Man m)
    {
        var body = m.Body;
        var b = new Burner { M = m, NextEmber = Time.time + .25f, NextPuff = Time.time + .3f };
        Transform hips = body.Hips, head = body.Bone("Head");
        if (hips != null && head != null) b.Scale = Mathf.Clamp(Vector3.Distance(hips.position, head.position) / .58f, .5f, 3f);
        foreach (var k in kBurnSites)
        {
            var a = body.Bone(k.a);
            var c = k.b != null ? body.Bone(k.b) : null;
            if (a == null || (k.b != null && c == null)) continue;
            bool torso = k.a == "Spine2" || k.a == "Hips";
            float turn = UnityEngine.Random.value * 6.283f;
            for (int i = 0; i < k.count; i++)
                b.Sites.Add(new BurnSite
                {
                    A = a, B = c, At = Mathf.Clamp01(k.at + UnityEngine.Random.Range(-.12f, .12f)), Thick = k.thick, Seed = UnityEngine.Random.value,
                    // round the limb, a little uneven; the head's first on top
                    Ang = k.b == null && i == 0 ? -1f : turn + (i + UnityEngine.Random.Range(-.2f, .2f)) * 6.283f / k.count,
                    Size = k.size * (i == 0 ? (k.a == "Spine2" ? 1.25f : 1f) : UnityEngine.Random.Range(.72f, .9f)),
                    // it catches across him: his middle first, then out along the limbs
                    Delay = torso ? UnityEngine.Random.Range(0f, .1f) : UnityEngine.Random.Range(.08f, .4f),
                    NextLick = Time.time + UnityEngine.Random.Range(.35f, 1f),
                });
        }
        burners.Add(b);
        // the moment it catches: a little burst of sparks
        var hp = hips != null ? hips.position : body.transform.position;
        for (int i = 0; i < 7; i++)
        {
            var v = UnityEngine.Random.insideUnitSphere * 1.4f + Vector3.up * 1.6f;
            BurnBitAdd(3, hp + UnityEngine.Random.insideUnitSphere * .25f * b.Scale, v * b.Scale, UnityEngine.Random.Range(.014f, .024f) * b.Scale,
                UnityEngine.Random.Range(.6f, 1.1f), .3f * b.Scale, 1f);
        }
    }

    void BurnRelight(Burner b)
    {
        b.OutT = -1f;
        b.Steam = false;
        b.T = 0f;
        foreach (var s in b.Sites) { s.Gone = false; s.Delay = UnityEngine.Random.Range(0f, .25f); }
    }

    void BurnOut(Burner b)
    {
        b.OutT = 0f;
        foreach (var s in b.Sites) s.OutAt = UnityEngine.Random.Range(0f, .45f);
    }

    // ------------------------------------------------------------------ every frame (end of LateUpdate: bones placed)
    void BurnUpdate()
    {
        float dt = Time.deltaTime, now = Time.time;
        foreach (var m in men)
            if (m.FireLeft > 0f && m.Body != null && !m.Broken && BurnerOf(m) == null) BurnStart(m);
        bool molo = MoloLit(); // (molotovs: the rag's flame, the fire on the ground: Molotov.cs)
        if (burners.Count == 0 && burnBits.Count == 0 && !molo) return;
        if (!BurnMake()) return;
        burnFlames.Clear(); burnDrops.Clear(); burnPuffs.Clear(); burnEmbers.Clear();
        burnV.Clear(); burnU0.Clear(); burnU1.Clear(); burnI.Clear();
        for (int i = burners.Count - 1; i >= 0; i--)
        {
            var b = burners[i];
            if (b.M.Body == null || !men.Contains(b.M)) { burners.RemoveAt(i); continue; }
            if (b.M.FireLeft > 0f && b.OutT >= 0f && !b.Steam) BurnRelight(b);
            else if (b.M.FireLeft <= 0f && b.OutT < 0f) BurnOut(b);
            b.T += dt;
            if (b.OutT >= 0f) b.OutT += dt;
            if (!BurnMan(b, dt, now)) burners.RemoveAt(i);
        }
        if (molo) MoloFlames(now);
        BurnBits(now);
        BurnDraw(burnFlames); BurnDraw(burnDrops); BurnDraw(burnPuffs); BurnDraw(burnEmbers);
        BurnDrawGlow();
    }

    static float BurnBack(float x) // ease out with a soft overshoot: a flame pops up a touch too big and settles
    {
        const float c1 = 1.25f, c3 = c1 + 1f;
        x -= 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    // One burning man's flames, his drops, embers and puffs, his glow. False once all is out.
    bool BurnMan(Burner b, float dt, float now)
    {
        float S = b.Scale, total = 0f;
        bool any = false;
        BurnSite top = null;
        foreach (var s in b.Sites)
        {
            if (s.Gone) continue;
            if (s.A == null || s.A.lossyScale.x < .01f) { s.Gone = true; continue; } // a cut-off limb
            // on his surface: round the limb (turning with it), or on and round his head
            Vector3 p, dir;
            if (s.B != null)
            {
                Vector3 ax = s.B.position - s.A.position;
                p = s.A.position + ax * s.At;
                ax.Normalize();
                Vector3 e1 = Vector3.ProjectOnPlane(s.A.rotation * Vector3.forward, ax);
                if (e1.sqrMagnitude < 1e-4f) e1 = Vector3.ProjectOnPlane(s.A.rotation * Vector3.right, ax);
                e1.Normalize();
                dir = e1 * Mathf.Cos(s.Ang) + Vector3.Cross(ax, e1) * Mathf.Sin(s.Ang);
            }
            else
            {
                p = s.A.position + Vector3.up * (.09f * S);
                dir = s.Ang < 0f ? Vector3.up : new Vector3(Mathf.Cos(s.Ang), .45f, Mathf.Sin(s.Ang)).normalized;
            }
            p += dir * (s.Thick * S * .8f);
            // the flames on his underside (lying, tumbling) dwindle, those on top grow back
            float face = dir.y < -.35f ? Mathf.Clamp01(1f + (dir.y + .35f) * 1.6f) : 1f;
            s.Face = s.Moved ? Mathf.Lerp(s.Face, face, 1f - Mathf.Exp(-dt * 5f)) : face;
            if (s.Moved && dt > 1e-5f)
            {
                var v = Vector3.ClampMagnitude((p - s.Pos) / dt, 25f);
                s.Vel = Vector3.Lerp(s.Vel, v, 1f - Mathf.Exp(-dt * 12f));
            }
            s.Pos = p;

            float g = s.Delay < b.T ? BurnBack(Mathf.Clamp01((b.T - s.Delay) / .5f)) * s.Face : 0f, er = 0f;
            if (b.OutT >= 0f)
            {
                if (g <= .001f) { s.Gone = true; continue; }
                float k = Mathf.Clamp01((b.OutT - s.OutAt) / (b.Steam ? .25f : .75f));
                if (k >= 1f)
                {
                    s.Gone = true;
                    BurnPuffAdd(s.Tip, (b.Steam ? .2f : .13f) * S * Mathf.Sqrt(s.Size), b.Steam ? 0f : .8f, S);
                    continue;
                }
                g *= 1f - k * k;
                er = k * .45f;
            }
            any = true;

            // its shape in the air: long and thin when he's fast (the same body of flame), breathing slowly
            float speed = s.Vel.magnitude, stretch = Mathf.Clamp01(speed / 12f) * .9f;
            float breathe = .07f * Mathf.Sin(now * 2.6f + s.Seed * 6.3f) + .035f * Mathf.Sin(now * 4.3f + s.Seed * 2f);
            s.H = kBurnFlameH * s.Size * S * (1f + breathe) * (1f + stretch);
            s.R = kBurnFlameR * s.Size * S * (1f - breathe * .6f) / Mathf.Sqrt(1f + stretch);
            // where the air pushes it: up (it rises), and back from his motion, the tip more than the root
            Vector3 wind = -Vector3.ClampMagnitude(s.Vel, 12f);
            Vector3 toTip = (Vector3.up * 2.4f + wind * kBurnWind).normalized, toBend = (Vector3.up * 2.4f + wind * (kBurnWind * .3f)).normalized;
            Vector3 want = p + toTip * s.H;
            if (!s.Moved) { s.Tip = want; s.TipV = s.Vel; }
            else
            {
                // the tip on its spring (damped against his own motion: it lags when he speeds up, swings on when he stops)
                int n = Mathf.Clamp(Mathf.CeilToInt(dt / .011f), 1, 6);
                float h = dt / n;
                for (int j = 0; j < n; j++)
                {
                    Vector3 acc = (want - s.Tip) * kBurnK - (s.TipV - s.Vel) * kBurnD;
                    s.TipV += acc * h;
                    s.Tip += s.TipV * h;
                }
                Vector3 off = s.Tip - p;
                float L = off.magnitude;
                if (L > 1.8f * s.H) s.Tip = p + off * (1.8f * s.H / L);          // a teleport, a wild tumble
                else if (L < .35f * s.H) s.Tip = p + (L > 1e-4f ? off / L : Vector3.up) * (.35f * s.H);
            }
            s.Moved = true;
            if (g <= .001f) continue;

            Vector3 tipOff = (s.Tip - p) * g, bend = toBend * (s.H * .45f * g);
            burnFlames.Add(p, 0f, new Vector4(tipOff.x, tipOff.y, tipOff.z, s.R * g), new Vector4(bend.x, bend.y, bend.z, s.Seed),
                new Vector4(1f, er, stretch, 0f));
            total += g;
            if (top == null || s.Tip.y > top.Tip.y) top = s;
            // a drop breaks off its tip now and then
            if (b.OutT < 0f && g > .8f && now >= s.NextLick)
            {
                s.NextLick = now + UnityEngine.Random.Range(.5f, 1.2f) / Mathf.Max(.6f, s.Size);
                var v = Vector3.up * (UnityEngine.Random.Range(.65f, 1.05f) * S) + s.Vel * .5f + Flat(UnityEngine.Random.insideUnitSphere) * (.15f * S);
                BurnBitAdd(1, Vector3.Lerp(p, s.Tip, .8f), v, s.R * UnityEngine.Random.Range(.4f, .55f), UnityEngine.Random.Range(.45f, .75f), .6f * S, 1f, s.Seed);
            }
        }
        if (b.OutT >= 0f && !any) return false;

        if (b.OutT < 0f && b.T > .3f && b.Sites.Count > 0)
        {
            // embers: here and there, rising and drifting
            if (now >= b.NextEmber)
            {
                b.NextEmber = now + UnityEngine.Random.Range(.08f, .17f);
                var s = b.Sites[UnityEngine.Random.Range(0, b.Sites.Count)];
                if (!s.Gone && s.H > 0f)
                {
                    var v = Vector3.up * (UnityEngine.Random.Range(1f, 1.7f) * S) + s.Vel * .5f + UnityEngine.Random.insideUnitSphere * (.35f * S);
                    BurnBitAdd(3, Vector3.Lerp(s.Pos, s.Tip, .35f) + UnityEngine.Random.insideUnitSphere * (s.Thick * S), v,
                        UnityEngine.Random.Range(.012f, .022f) * S, UnityEngine.Random.Range(.8f, 1.5f), .2f * S, 1f);
                }
            }
            // smoke: a puff now and then off his highest flame
            if (now >= b.NextPuff && top != null)
            {
                b.NextPuff = now + UnityEngine.Random.Range(.32f, .55f);
                var v = Vector3.up * (UnityEngine.Random.Range(.55f, .85f) * S) + top.Vel * .3f + Flat(UnityEngine.Random.insideUnitSphere) * (.12f * S);
                BurnBitAdd(2, top.Tip + Vector3.up * (.05f * S), v, UnityEngine.Random.Range(.11f, .16f) * S, UnityEngine.Random.Range(1.6f, 2.3f), .1f * S, 1f);
            }
        }

        // the glow: round his middle, and on the floor under him (the ground takes part)
        float amount = b.Sites.Count > 0 ? total / b.Sites.Count : 0f;
        if (amount > .01f)
        {
            float flicker = .9f + .07f * Mathf.Sin(now * 5.3f) * Mathf.Sin(now * 2.2f + 1f) + .03f * Mathf.Sin(now * 9.7f);
            var hips = b.M.Body.Hips;
            var chest = b.M.Body.Bone("Spine2");
            Vector3 mid = chest != null ? Vector3.Lerp(hips.position, chest.position, .5f) : hips.position;
            int hits = Physics.RaycastNonAlloc(hips.position + Vector3.up * .1f, Vector3.down, burnHits, 2.6f * S, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 floor = Vector3.zero;
            for (int i = 0; i < hits; i++)
            {
                var h = burnHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(b.M.Body.transform)) continue;
                if (h.distance < best) { best = h.distance; floor = h.point; }
            }
            if (best < float.MaxValue) BurnGlowQuad(floor + Vector3.up * .025f, 1f, 1.4f * S, .55f * amount * flicker * (1f - best / (2.6f * S)));
            BurnGlowQuad(mid, 0f, .95f * S, .4f * amount * flicker);
        }
        return true;
    }

    void BurnBitAdd(int kind, Vector3 p, Vector3 v, float size, float life, float buoy, float heat, float seed = -1f)
    {
        if (burnBits.Count >= (OnQuest ? 220 : 400)) return;
        burnBits.Add(new BurnBit { Kind = kind, P0 = p, V = v, Born = Time.time, Life = life, Size = size, Buoy = buoy, Heat = heat,
            Seed = seed >= 0f ? Mathf.Repeat(seed + UnityEngine.Random.Range(.2f, .8f), 1f) : UnityEngine.Random.value });
    }

    // a puff where a flame went out (steam: white, bigger, quicker)
    void BurnPuffAdd(Vector3 p, float size, float heat, float S)
    {
        var v = Vector3.up * (UnityEngine.Random.Range(.4f, .7f) * S) + Flat(UnityEngine.Random.insideUnitSphere) * (.15f * S);
        BurnBitAdd(2, p, v, size, heat > 0f ? UnityEngine.Random.Range(1.1f, 1.6f) : UnityEngine.Random.Range(.9f, 1.3f), .05f * S, heat);
    }

    // The drops, embers and puffs: each a function of its age (where it is, how big, how eaten, how hot).
    void BurnBits(float now)
    {
        for (int i = burnBits.Count - 1; i >= 0; i--)
        {
            var p = burnBits[i];
            float a = now - p.Born;
            if (a >= p.Life || a < 0f) { burnBits.RemoveAt(i); continue; }
            float u = a / p.Life;
            Vector3 pos = p.P0 + p.V * a + Vector3.up * (.5f * p.Buoy * a * a);
            Vector3 vel = p.V + Vector3.up * (p.Buoy * a);
            switch (p.Kind)
            {
                case 1: // a drop of flame: rises, its tip trailing back from its flight, shrinks a little, cools, eaten away
                {
                    float r = p.Size * (1f - .35f * u), stretch = Mathf.Clamp01(vel.magnitude / 12f) * .9f;
                    float len = r * 2.6f * (1f + stretch);
                    r /= Mathf.Sqrt(1f + stretch);
                    Vector3 dir = (Vector3.up * 1.4f - vel * .35f).normalized;
                    Vector3 tip = dir * len, bend = dir * (len * .45f);
                    burnDrops.Add(pos, 0f, new Vector4(tip.x, tip.y, tip.z, r), new Vector4(bend.x, bend.y, bend.z, p.Seed),
                        new Vector4(1f - .6f * u, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.3f, 1f, u)), stretch, 0f));
                    break;
                }
                case 2: // a puff: puffs up quickly, keeps growing slowly as it rises, cools, eaten open at the end
                {
                    float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(a / .35f), 3f);
                    float s = p.Size * (.35f + .65f * grow) * (1f + .9f * u);
                    pos = p.P0 + p.V * (a * (1f - .3f * u));
                    var rot = Quaternion.Euler(p.Seed * 360f, p.Seed * 1270f + a * 20f, p.Seed * 830f);
                    burnPuffs.Add(pos, rot, s, s,
                        new Vector4(Mathf.Max(0f, p.Heat - a * 1.1f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, u)), p.Seed, 0f));
                    break;
                }
                default: // an ember: a little diamond along its flight, twinkling softly, drifting, cooling, gone small
                {
                    float s = p.Size * (.8f + .2f * Mathf.Sin(a * 14f + p.Seed * 9f)) * (u > .75f ? 1f - (u - .75f) * 4f : 1f);
                    pos += new Vector3(Mathf.Sin(a * 6f + p.Seed * 7f), 0f, Mathf.Cos(a * 5f + p.Seed * 3f)) * (.05f * p.Size / .017f);
                    var rot = Quaternion.FromToRotation(Vector3.up, vel.sqrMagnitude > 1e-4f ? vel.normalized : Vector3.up);
                    burnEmbers.Add(pos, rot, s, s * 2.4f, new Vector4(1f - .7f * u, 0f, p.Seed, 0f));
                    break;
                }
            }
        }
    }

    // ------------------------------------------------------------------ drawing
    bool BurnMake()
    {
        if (burnMade) return !burnNoShader;
        burnMade = true;
        var fire = Shader.Find("Hidden/Delirium/Burn3D");
        var glow = Shader.Find("Hidden/Delirium/Burn");
        if (fire == null || glow == null) { burnNoShader = true; Debug.LogWarning("[Sandbox] fire: no Hidden/Delirium/Burn3D or Burn shader"); return false; }
        burnFlames = new BurnSet { Mesh = BurnCopies(BurnFlameMesh(true)), Mat = BurnMat(fire, 0f) };
        burnDrops = new BurnSet { Mesh = BurnCopies(BurnFlameMesh(false)), Mat = burnFlames.Mat };
        burnPuffs = new BurnSet { Mesh = BurnCopies(BurnPuffMesh()), Mat = BurnMat(fire, 1f) };
        burnEmbers = new BurnSet { Mesh = BurnCopies(BurnEmberMesh()), Mat = BurnMat(fire, 2f) };
        burnGlowMat = new Material(glow) { hideFlags = HideFlags.DontSave };
        burnGlowMesh = new Mesh { name = "Burning glow", hideFlags = HideFlags.DontSave };
        burnGlowMesh.MarkDynamic();
        return true;
    }

    static Material BurnMat(Shader sh, float mode)
    {
        var m = new Material(sh) { hideFlags = HideFlags.DontSave };
        m.SetFloat("_Mode", mode);
        return m;
    }

    void BurnDraw(BurnSet s)
    {
        for (int o = 0; o < s.P.Count; o += kBurnCopies)
        {
            int n = Mathf.Min(kBurnCopies, s.P.Count - o);
            s.P.CopyTo(o, s.p, 0, n);
            s.A.CopyTo(o, s.a, 0, n);
            s.B.CopyTo(o, s.b, 0, n);
            s.C.CopyTo(o, s.c, 0, n);
            s.Block.SetFloat(kIdN, n);
            s.Block.SetVectorArray(kIdP, s.p);
            s.Block.SetVectorArray(kIdA, s.a);
            s.Block.SetVectorArray(kIdB, s.b);
            s.Block.SetVectorArray(kIdC, s.c);
            Graphics.DrawMesh(s.Mesh, Matrix4x4.identity, s.Mat, 0, null, 0, s.Block, false, false);
        }
    }

    // 32 of a mesh in one, each vertex told which it's of (uv3.x)
    static Mesh BurnCopies(Mesh one)
    {
        var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector4>();
        one.GetVertices(pos); one.GetNormals(nrm);
        int n = pos.Count;
        int[] tri = one.GetTriangles(0);
        var allP = new List<Vector3>(n * kBurnCopies); var allN = new List<Vector3>(n * kBurnCopies);
        var which = new List<Vector4>(n * kBurnCopies); var allT = new List<int>(tri.Length * kBurnCopies);
        for (int k = 0; k < kBurnCopies; k++)
        {
            allP.AddRange(pos);
            allN.AddRange(nrm);
            for (int i = 0; i < n; i++) which.Add(new Vector4(k, 0f, 0f, 0f));
            foreach (int t in tri) allT.Add(t + k * n);
        }
        var m = new Mesh { name = one.name, hideFlags = HideFlags.DontSave };
        m.SetVertices(allP);
        m.SetNormals(allN);
        for (int c = 0; c < 3; c++)
        {
            one.GetUVs(c, uv);
            var all = new List<Vector4>(n * kBurnCopies);
            for (int k = 0; k < kBurnCopies; k++)
                for (int i = 0; i < n; i++) all.Add(i < uv.Count ? uv[i] : Vector4.zero);
            m.SetUVs(c, all);
        }
        m.SetUVs(3, which);
        m.SetTriangles(allT, 0, false);
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 20000f); // the shader places them anywhere
        UnityEngine.Object.Destroy(one);
        return m;
    }

    // a soft glow quad: kind 0 round him facing the eye, 1 on the floor
    void BurnGlowQuad(Vector3 p, float kind, float radius, float strength)
    {
        if (strength <= .003f) return;
        int o = burnV.Count;
        for (int c = 0; c < 4; c++)
        {
            burnV.Add(p);
            burnU0.Add(new Vector4(c == 1 || c == 2 ? 1f : -1f, c < 2 ? -1f : 1f, kind, 0f));
            burnU1.Add(new Vector4(radius, 0f, strength, 0f));
        }
        burnI.Add(o); burnI.Add(o + 1); burnI.Add(o + 2);
        burnI.Add(o); burnI.Add(o + 2); burnI.Add(o + 3);
    }

    void BurnDrawGlow()
    {
        if (burnV.Count == 0) return;
        Vector3 lo = burnV[0], hi = lo;
        foreach (var v in burnV) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
        burnGlowMesh.Clear();
        burnGlowMesh.SetVertices(burnV);
        burnGlowMesh.SetUVs(0, burnU0);
        burnGlowMesh.SetUVs(1, burnU1);
        burnGlowMesh.SetTriangles(burnI, 0, false);
        burnGlowMesh.bounds = new Bounds((lo + hi) * .5f, hi - lo + Vector3.one * 6f);
        Graphics.DrawMesh(burnGlowMesh, Matrix4x4.identity, burnGlowMat, 0, null, 0, null, false, false);
    }

    // ------------------------------------------------------------------ the meshes (made once)
    static float BurnProfile(float yy)
    {
        if (yy < .12f) return Mathf.Sqrt(Mathf.Clamp01(1f - (.12f - yy) * (.12f - yy) / (.42f * .42f)));
        float u = Mathf.Clamp01((yy - .12f) / .88f);
        return Mathf.Pow(Mathf.Max(1f - u, 1e-5f), 1.15f) * (1f + .18f * Mathf.Sin(u * Mathf.PI));
    }

    // A flame: a tall middle tongue and three shorter ones round it leaning out (three = false: one, for a drop).
    // Only the lathe's numbers matter (the shader shapes and bends it); the positions are for its bounds.
    static Mesh BurnFlameMesh(bool three)
    {
        var pos = new List<Vector3>(); var nrm = new List<Vector3>();
        var u0 = new List<Vector4>(); var u1 = new List<Vector4>(); var u2 = new List<Vector4>(); var tri = new List<int>();
        if (three)
        {
            BurnLathe(pos, nrm, u0, u1, u2, tri, Vector2.zero, 1f, Vector2.zero, .64f, 0f, 0f);
            float[] hf = { .72f, .6f, .52f }, rw = { .46f, .43f, .4f };
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.0944f + .5f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                BurnLathe(pos, nrm, u0, u1, u2, tri, d * .34f, hf[k], d * .2f, rw[k], 2.1f * (k + 1), k + 1);
            }
        }
        else BurnLathe(pos, nrm, u0, u1, u2, tri, Vector2.zero, 1f, Vector2.zero, 1f, 0f, 0f);
        var m = new Mesh { name = three ? "Burning flame" : "Burning drop", hideFlags = HideFlags.DontSave };
        m.SetVertices(pos); m.SetNormals(nrm);
        m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetUVs(2, u2);
        m.SetTriangles(tri, 0, false);
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 8f);
        return m;
    }

    static void BurnLathe(List<Vector3> pos, List<Vector3> nrm, List<Vector4> u0, List<Vector4> u1, List<Vector4> u2, List<int> tri,
        Vector2 off, float hf, Vector2 lean, float rw, float phase, float id)
    {
        const int R = 14, S = 12;
        int o = pos.Count;
        for (int i = 0; i <= R; i++)
        {
            float yy = Mathf.Lerp(-.3f, 1f, i / (float)R);
            float hw = BurnProfile(yy), dh = (BurnProfile(yy + .01f) - BurnProfile(yy - .01f)) / .02f;
            // the normal's parts out and along (the flame about .41 as wide as tall)
            float nr = 1f, ny = -dh * rw * .41f / hf, l = Mathf.Sqrt(nr * nr + ny * ny);
            nr /= l; ny /= l;
            for (int j = 0; j <= S; j++)
            {
                float a = j / (float)S * 2f * Mathf.PI, c = Mathf.Cos(a), s = Mathf.Sin(a);
                pos.Add(new Vector3(off.x + c * hw * rw, yy * hf * 2.4f, off.y + s * hw * rw));
                nrm.Add(new Vector3(c * nr, ny, s * nr));
                u0.Add(new Vector4(yy, a, off.x, off.y));
                u1.Add(new Vector4(hf, lean.x, lean.y, rw));
                u2.Add(new Vector4(nr, ny, phase, id));
            }
        }
        for (int i = 0; i < R; i++)
            for (int j = 0; j < S; j++)
            {
                int a = o + i * (S + 1) + j, b = a + S + 1;
                tri.Add(a); tri.Add(b); tri.Add(a + 1);
                tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
            }
    }

    // A smoke puff: a big ball and three smaller round it.
    static Mesh BurnPuffMesh()
    {
        var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tri = new List<int>();
        BurnBall(pos, nrm, tri, new Vector3(0f, -.12f, 0f), .58f);
        float[] r = { .4f, .44f, .36f }, y = { .1f, -.02f, .14f };
        for (int k = 0; k < 3; k++)
        {
            float a = k * 2.0944f + .3f;
            BurnBall(pos, nrm, tri, new Vector3(Mathf.Cos(a) * .38f, y[k], Mathf.Sin(a) * .38f), r[k]);
        }
        var m = new Mesh { name = "Burning puff", hideFlags = HideFlags.DontSave };
        m.SetVertices(pos); m.SetNormals(nrm); m.SetTriangles(tri, 0, false);
        m.RecalculateBounds();
        return m;
    }

    static void BurnBall(List<Vector3> pos, List<Vector3> nrm, List<int> tri, Vector3 c, float r)
    {
        const int R = 9, S = 14;
        int o = pos.Count;
        for (int i = 0; i <= R; i++)
        {
            float th = i / (float)R * Mathf.PI;
            for (int j = 0; j <= S; j++)
            {
                float ph = j / (float)S * 2f * Mathf.PI;
                var n = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                pos.Add(c + n * r);
                nrm.Add(n);
            }
        }
        for (int i = 0; i < R; i++)
            for (int j = 0; j < S; j++)
            {
                int a = o + i * (S + 1) + j, b = a + S + 1;
                tri.Add(a); tri.Add(a + 1); tri.Add(b);
                tri.Add(a + 1); tri.Add(b + 1); tri.Add(b);
            }
    }

    // An ember: a little diamond (an octahedron, flat faces).
    static Mesh BurnEmberMesh()
    {
        Vector3[] v = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        int[] f = { 2, 4, 0, 2, 1, 4, 2, 5, 1, 2, 0, 5, 3, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0 };
        var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i < f.Length; i += 3)
        {
            Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]], n = Vector3.Cross(b - a, c - a).normalized;
            int o = pos.Count;
            pos.Add(a); pos.Add(b); pos.Add(c);
            nrm.Add(n); nrm.Add(n); nrm.Add(n);
            tri.Add(o); tri.Add(o + 1); tri.Add(o + 2);
        }
        var m = new Mesh { name = "Burning ember", hideFlags = HideFlags.DontSave };
        m.SetVertices(pos); m.SetNormals(nrm); m.SetTriangles(tri, 0, false);
        m.RecalculateBounds();
        return m;
    }
}
