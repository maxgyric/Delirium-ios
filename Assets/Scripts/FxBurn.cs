// A burning man, cartoon style (the stylized-vfx-master look; Hidden/Delirium/Burn draws every piece): soft flames of
// three tongues on his parts, leaning away from his motion (they stream behind him when he flies) and breathing
// slowly; little drops of flame breaking off their tips and rising as they cool; tiny embers; round smoke puffs with a
// warm underside; a warm glow round him and on the floor under him. It catches whenever a man's FireLeft is above 0
// (the Fire tool, a blast's fireball: Game.Blast), spreading over his body in a moment with a soft overshoot; when it
// ends each flame shrinks away gently and leaves a little puff; in water it goes out at once in white steam.
// Every burning man is in one mesh of quads, rebuilt each frame and sorted far to near: one draw.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    // where the flames sit: a point between two bones (at), the flame's size, the limb's thickness (a flame stands just
    // in front of it, toward the eye). The back's flame is the biggest: one main shape, the limbs' smaller.
    static readonly (string a, string b, float at, float size, float thick)[] kBurnSites =
    {
        ("Spine2", "Neck", .3f, 1.25f, .13f),
        ("Hips", "Spine1", .2f, .95f, .13f),
        ("Head", null, 0f, .8f, .11f),
        ("LeftArm", "LeftForeArm", .5f, .55f, .055f),
        ("RightArm", "RightForeArm", .5f, .55f, .055f),
        ("LeftForeArm", "LeftHand", .6f, .45f, .045f),
        ("RightForeArm", "RightHand", .6f, .45f, .045f),
        ("LeftUpLeg", "LeftLeg", .45f, .65f, .075f),
        ("RightUpLeg", "RightLeg", .45f, .65f, .075f),
        ("LeftLeg", "LeftFoot", .5f, .5f, .055f),
        ("RightLeg", "RightFoot", .5f, .5f, .055f),
    };
    const float kBurnFlameH = .44f, kBurnFlameW = .18f; // a size 1 flame on a 1.75 m man: its height, half its width
    // the parts that catch fire when they're in a blast's fireball
    static readonly string[] kBurnTouch = { "Hips", "Spine2", "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLeg", "RightLeg" };

    class BurnSite
    {
        public Transform A, B;
        public float At, Size, Thick, Seed, Delay, OutAt, NextLick, H, W;
        public Vector3 Pos, Vel, Lean = Vector3.up;
        public bool Moved, Gone;
    }
    class Burner
    {
        public Man M;
        public float T, OutT = -1f, Scale = 1f, NextEmber, NextPuff;
        public bool Steam;
        public readonly List<BurnSite> Sites = new List<BurnSite>();
    }
    struct BurnBit { public int Kind; public Vector3 P0, V; public float Born, Life, Size, Seed, Buoy, Push, Heat; }
    struct BurnQuad { public Vector3 P; public Vector4 B, C; public float Kind, Seed, Lo, Hi, Key; }

    readonly List<Burner> burners = new List<Burner>();
    readonly List<BurnBit> burnBits = new List<BurnBit>();
    readonly List<BurnQuad> burnQuads = new List<BurnQuad>();
    readonly List<Vector3> burnV = new List<Vector3>();
    readonly List<Vector4> burnU0 = new List<Vector4>(), burnU1 = new List<Vector4>(), burnU2 = new List<Vector4>();
    readonly List<int> burnI = new List<int>();
    readonly RaycastHit[] burnHits = new RaycastHit[12];
    static readonly Comparison<BurnQuad> kBurnFarFirst = (x, y) => y.Key.CompareTo(x.Key);
    Mesh burnMesh;
    Material burnMat;
    bool burnNoShader;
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
            b.Sites.Add(new BurnSite
            {
                A = a, B = c, At = k.at, Size = k.size, Thick = k.thick, Seed = UnityEngine.Random.value,
                // it catches across him: his middle first, then out along the limbs
                Delay = torso ? UnityEngine.Random.Range(0f, .08f) : UnityEngine.Random.Range(.08f, .38f),
                NextLick = Time.time + UnityEngine.Random.Range(.35f, .7f),
            });
        }
        burners.Add(b);
        // the moment it catches: a little burst of sparks
        var hp = hips != null ? hips.position : body.transform.position;
        for (int i = 0; i < 7; i++)
        {
            var v = UnityEngine.Random.insideUnitSphere * 1.4f + Vector3.up * 1.6f;
            BurnBitAdd(3, hp + UnityEngine.Random.insideUnitSphere * .25f * b.Scale, v * b.Scale, UnityEngine.Random.Range(.014f, .024f) * b.Scale,
                UnityEngine.Random.Range(.6f, 1.1f), .3f * b.Scale, .15f * b.Scale, 1f);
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
        burnQuads.Clear();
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
        BurnBits(now);
        BurnDraw();
    }

    static float BurnBack(float x) // ease out with a soft overshoot: a flame pops up a touch too big and settles
    {
        const float c1 = 1.25f, c3 = c1 + 1f;
        x -= 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    // One burning man's flames, his licks, embers and puffs, his glow. False once all is out.
    bool BurnMan(Burner b, float dt, float now)
    {
        float S = b.Scale, total = 0f;
        bool any = false;
        BurnSite top = null;
        foreach (var s in b.Sites)
        {
            if (s.Gone) continue;
            if (s.A == null || s.A.lossyScale.x < .01f) { s.Gone = true; continue; } // a cut-off limb
            Vector3 p = s.B != null ? Vector3.Lerp(s.A.position, s.B.position, s.At) : s.A.position + Vector3.up * (.09f * S);
            if (s.Moved && dt > 1e-5f)
            {
                var v = Vector3.ClampMagnitude((p - s.Pos) / dt, 20f);
                s.Vel = Vector3.Lerp(s.Vel, v, 1f - Mathf.Exp(-dt * 8f));
            }
            s.Pos = p;
            s.Moved = true;
            // the flame leans away from his motion, gently
            Vector3 want = Vector3.up * 2.4f - Vector3.ClampMagnitude(s.Vel, 9f) * .32f;
            want.Normalize();
            if (want.y < .15f) { want.y = .15f; want.Normalize(); }
            s.Lean = Vector3.Slerp(s.Lean, want, 1f - Mathf.Exp(-dt * 10f));

            float g = s.Delay < b.T ? BurnBack(Mathf.Clamp01((b.T - s.Delay) / .5f)) : 0f, er = 0f;
            if (b.OutT >= 0f)
            {
                if (g <= .001f) { s.Gone = true; continue; }
                float k = Mathf.Clamp01((b.OutT - s.OutAt) / (b.Steam ? .25f : .75f));
                if (k >= 1f)
                {
                    s.Gone = true;
                    BurnPuffAdd(p + s.Lean * (s.H * .35f), (b.Steam ? .2f : .13f) * S * Mathf.Sqrt(s.Size), b.Steam ? 0f : .8f, s.Thick * S, S);
                    continue;
                }
                g *= 1f - k * k;
                er = k * .45f;
            }
            any = true;
            if (g <= .001f) continue;
            // it breathes: a little taller and thinner, then shorter and rounder
            float breathe = .07f * Mathf.Sin(now * 2.6f + s.Seed * 6.3f) + .035f * Mathf.Sin(now * 4.3f + s.Seed * 2f);
            s.H = kBurnFlameH * s.Size * S * g * (1f + breathe);
            s.W = kBurnFlameW * s.Size * S * g * (1f - breathe * .6f);
            float push = s.Thick * S * 1.05f + .02f;
            burnQuads.Add(new BurnQuad { P = p - s.Lean * (s.H * .04f), Kind = 0f, Seed = s.Seed, Lo = -.32f, Hi = 1.04f,
                B = new Vector4(s.W, s.H, 1f, er), C = new Vector4(s.Lean.x, s.Lean.y, s.Lean.z, push) });
            total += g;
            if (top == null || p.y + s.H > top.Pos.y + top.H) top = s;
            // a drop breaks off its tip now and then
            if (b.OutT < 0f && g > .8f && now >= s.NextLick)
            {
                s.NextLick = now + UnityEngine.Random.Range(.3f, .65f) / Mathf.Max(.6f, s.Size);
                var v = Vector3.up * (UnityEngine.Random.Range(.65f, 1.05f) * S) + s.Vel * .35f + Flat(UnityEngine.Random.insideUnitSphere) * (.15f * S);
                BurnBitAdd(1, p + s.Lean * (s.H * .74f), v, s.W * UnityEngine.Random.Range(.4f, .55f), UnityEngine.Random.Range(.45f, .75f), .6f * S, push * .8f, 1f, s.Seed);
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
                    var v = Vector3.up * (UnityEngine.Random.Range(1f, 1.7f) * S) + s.Vel * .3f + UnityEngine.Random.insideUnitSphere * (.35f * S);
                    BurnBitAdd(3, s.Pos + s.Lean * (s.H * .35f) + UnityEngine.Random.insideUnitSphere * (s.Thick * S), v,
                        UnityEngine.Random.Range(.012f, .022f) * S, UnityEngine.Random.Range(.8f, 1.5f), .2f * S, s.Thick * S + .03f, 1f);
                }
            }
            // smoke: a puff now and then off his highest flame
            if (now >= b.NextPuff && top != null)
            {
                b.NextPuff = now + UnityEngine.Random.Range(.32f, .55f);
                var v = Vector3.up * (UnityEngine.Random.Range(.55f, .85f) * S) + top.Vel * .25f + Flat(UnityEngine.Random.insideUnitSphere) * (.12f * S);
                BurnBitAdd(2, top.Pos + top.Lean * (top.H * .95f), v, UnityEngine.Random.Range(.11f, .16f) * S, UnityEngine.Random.Range(1.6f, 2.3f), .1f * S, .05f, 1f);
            }
        }

        // the glow: round his middle, and on the floor under him (law 7: the ground takes part)
        float amount = b.Sites.Count > 0 ? total / b.Sites.Count : 0f;
        if (amount > .01f)
        {
            float flicker = .9f + .07f * Mathf.Sin(now * 5.3f) * Mathf.Sin(now * 2.2f + 1f) + .03f * Mathf.Sin(now * 9.7f);
            var hips = b.M.Body.Hips;
            var chest = b.M.Body.Bone("Spine2");
            Vector3 mid = chest != null ? Vector3.Lerp(hips.position, chest.position, .5f) : hips.position;
            burnQuads.Add(new BurnQuad { P = mid, Kind = 4f, Lo = -1f, Hi = 1f, Key = 1e6f,
                B = new Vector4(.95f * S, .95f * S, .4f * amount * flicker, 0f), C = new Vector4(0f, 1f, 0f, 0f) });
            int hits = Physics.RaycastNonAlloc(hips.position + Vector3.up * .1f, Vector3.down, burnHits, 2.6f * S, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; Vector3 floor = Vector3.zero;
            for (int i = 0; i < hits; i++)
            {
                var h = burnHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(b.M.Body.transform)) continue;
                if (h.distance < best) { best = h.distance; floor = h.point; }
            }
            if (best < float.MaxValue)
            {
                float near = 1f - best / (2.6f * S);
                burnQuads.Add(new BurnQuad { P = floor + Vector3.up * .025f, Kind = 5f, Lo = -1f, Hi = 1f, Key = 2e6f,
                    B = new Vector4(1.4f * S, 1.4f * S, .55f * amount * flicker * near, 0f), C = new Vector4(0f, 1f, 0f, 0f) });
            }
        }
        return true;
    }


    void BurnBitAdd(int kind, Vector3 p, Vector3 v, float size, float life, float buoy, float push, float heat, float seed = -1f)
    {
        if (burnBits.Count >= (OnQuest ? 220 : 400)) return;
        burnBits.Add(new BurnBit { Kind = kind, P0 = p, V = v, Born = Time.time, Life = life, Size = size, Buoy = buoy, Push = push, Heat = heat,
            Seed = seed >= 0f ? Mathf.Repeat(seed + UnityEngine.Random.Range(.2f, .8f), 1f) : UnityEngine.Random.value });
    }

    // a puff where a flame went out (steam: white, bigger, quicker)
    void BurnPuffAdd(Vector3 p, float size, float heat, float push, float S)
    {
        var v = Vector3.up * (UnityEngine.Random.Range(.4f, .7f) * S) + Flat(UnityEngine.Random.insideUnitSphere) * (.15f * S);
        BurnBitAdd(2, p, v, size, heat > 0f ? UnityEngine.Random.Range(1.1f, 1.6f) : UnityEngine.Random.Range(.9f, 1.3f), .05f * S, push, heat);
    }

    // The licks, embers and puffs: each a function of its age (where it is, how big, how eaten, how hot).
    void BurnBits(float now)
    {
        for (int i = burnBits.Count - 1; i >= 0; i--)
        {
            var p = burnBits[i];
            float a = now - p.Born;
            if (a >= p.Life || a < 0f) { burnBits.RemoveAt(i); continue; }
            float u = a / p.Life;
            var q = new BurnQuad { Kind = p.Kind, Seed = p.Seed, Lo = -1f, Hi = 1f };
            Vector3 pos = p.P0 + p.V * a + Vector3.up * (.5f * p.Buoy * a * a);
            Vector3 dir = (p.V + Vector3.up * (p.Buoy * a)).normalized;
            switch (p.Kind)
            {
                case 1: // a drop of flame: rises, shrinks a little, cools, eaten away from a third of its life
                {
                    float s = p.Size * (1f - .35f * u);
                    q.B = new Vector4(s, s * 1.25f, 1f - .6f * u, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.3f, 1f, u)));
                    q.C = new Vector4(dir.x, dir.y, dir.z, p.Push);
                    break;
                }
                case 2: // a puff: puffs up quickly, keeps growing slowly as it rises, cools, eaten open at the end
                {
                    float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(a / .35f), 3f);
                    float s = p.Size * (.35f + .65f * grow) * (1f + .9f * u);
                    pos = p.P0 + p.V * (a * (1f - .3f * u));
                    q.B = new Vector4(s, s, Mathf.Max(0f, p.Heat - a * 1.1f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, u)));
                    q.C = new Vector4(0f, 1f, 0f, p.Push);
                    break;
                }
                default: // an ember: twinkles softly, drifts side to side, cools
                {
                    float s = p.Size * (.8f + .2f * Mathf.Sin(a * 14f + p.Seed * 9f));
                    pos += new Vector3(Mathf.Sin(a * 6f + p.Seed * 7f), 0f, Mathf.Cos(a * 5f + p.Seed * 3f)) * (.05f * p.Size / .017f);
                    q.B = new Vector4(s, s * 2.2f, 1f - .7f * u, u > .75f ? (u - .75f) * 4f : 0f);
                    q.C = new Vector4(dir.x, dir.y, dir.z, p.Push);
                    break;
                }
            }
            q.P = pos;
            burnQuads.Add(q);
        }
    }

    void BurnDraw()
    {
        if (burnQuads.Count == 0) return;
        if (burnMat == null)
        {
            if (burnNoShader) return;
            var sh = Shader.Find("Hidden/Delirium/Burn");
            if (sh == null) { burnNoShader = true; Debug.LogWarning("[Sandbox] fire: no Hidden/Delirium/Burn shader"); return; }
            burnMat = new Material(sh) { hideFlags = HideFlags.DontSave };
            burnMesh = new Mesh { name = "Burning", hideFlags = HideFlags.DontSave };
            burnMesh.MarkDynamic();
        }
        var cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
        for (int i = 0; i < burnQuads.Count; i++)
        {
            var q = burnQuads[i];
            if (q.Kind < 3.5f) { q.Key = (q.P - eye).sqrMagnitude; burnQuads[i] = q; }
        }
        burnQuads.Sort(kBurnFarFirst); // the glows first (their keys are huge), then far to near
        burnV.Clear(); burnU0.Clear(); burnU1.Clear(); burnU2.Clear(); burnI.Clear();
        Vector3 lo = burnQuads[0].P, hi = lo;
        foreach (var q in burnQuads)
        {
            int o = burnV.Count;
            for (int c = 0; c < 4; c++)
            {
                burnV.Add(q.P);
                burnU0.Add(new Vector4(c == 1 || c == 2 ? 1f : -1f, c < 2 ? q.Lo : q.Hi, q.Kind, q.Seed));
                burnU1.Add(q.B);
                burnU2.Add(q.C);
            }
            burnI.Add(o); burnI.Add(o + 1); burnI.Add(o + 2);
            burnI.Add(o); burnI.Add(o + 2); burnI.Add(o + 3);
            lo = Vector3.Min(lo, q.P);
            hi = Vector3.Max(hi, q.P);
        }
        burnMesh.Clear();
        burnMesh.SetVertices(burnV);
        burnMesh.SetUVs(0, burnU0);
        burnMesh.SetUVs(1, burnU1);
        burnMesh.SetUVs(2, burnU2);
        burnMesh.SetTriangles(burnI, 0, false);
        burnMesh.bounds = new Bounds((lo + hi) * .5f, hi - lo + Vector3.one * 5f);
        Graphics.DrawMesh(burnMesh, Matrix4x4.identity, burnMat, 0, null, 0, null, false, false);
    }
}
