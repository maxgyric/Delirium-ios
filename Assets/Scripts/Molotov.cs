// Molotov cocktails: thrown as the grenade is (Grenade.cs: hold Molo, or H on a keyboard, aim, let go), a bottle with a
// burning rag. It breaks on whatever it meets: glass, a whump, a burst of flame, and the fuel spreads on the ground
// along the way it was going: a pool of flames that burns some nine seconds and dies down, its floor scorched under it
// (FxBlast.ScorchPlace). Whoever it lands on, and whoever stands or lies in the fire, catches fire: the sandbox's own
// burning (FxBurn.cs, Mind's FireLeft) with its reaction, its damage, and water putting it out. Into water, it's out.
// The flames are the burning men's own (FxBurn's flames, drops, embers, puffs and glow), drawn with theirs.
// The throw's clips: GTA V's molotov where the addon has them (GtaGren.cs: LoadMolotov), else the grenade's, no pin.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class Tongue { public Vector3 P; public float Size, Seed, Delay, End, NextLick; }
    class FirePool { public Vector3 At, N; public float R, Born, Life, NextEmber, NextPuff, NextSmoke, NextCatch, NextCrackle; public readonly List<Tongue> T = new List<Tongue>(); }
    readonly List<FirePool> firePools = new List<FirePool>();
    const float kMoloLen = 0.27f, kFireLife = 9f;
    BitShape moBottle, moRag;

    // ------------------------------------------------------------------ the bottle
    bool MoloReady()
    {
        if (!BitsReady()) return false;
        if (moBottle != null) return true;
        // a brown beer bottle (its length 1: some 27 cm), dark with the fuel in it, and a rag stuffed in its neck
        Color glass = new Color(0.30f, 0.17f, 0.06f, 0.9f), fuel = new Color(0.16f, 0.09f, 0.03f, 0.9f);
        moBottle = BitLathe(new[] { V2(0f, 0f), V2(.11f, 0f), V2(.125f, .02f), V2(.13f, .06f), V2(.13f, .52f), V2(.12f, .58f), V2(.08f, .66f), V2(.05f, .72f),
            V2(.045f, .78f), V2(.045f, .95f), V2(.05f, .96f), V2(.05f, .99f), V2(.04f, 1f), V2(0f, 1f) }, 99, glass, fuel, 1f, 12);
        for (int i = 0; i < moBottle.V.Length; i++)
            if (moBottle.V[i].z + 0.5f < 0.45f) moBottle.C[i] = fuel; // (the fuel shows through its lower half)
        Color cloth = new Color(0.74f, 0.66f, 0.52f, 0.04f);
        moRag = BitLathe(new[] { V2(0f, .80f), V2(.062f, .80f), V2(.068f, .86f), V2(.06f, .96f), V2(.045f, 1.03f), V2(.02f, 1.08f), V2(0f, 1.09f) }, 99, cloth, cloth, 1f, 9);
        // (sooty at its top, where it burns)
        for (int i = 0; i < moRag.V.Length; i++)
            if (moRag.V[i].z + 0.5f > 0.98f) moRag.C[i] = new Color(0.18f, 0.15f, 0.12f, 0.02f);
        return true;
    }

    // how it sits in his hand: along his forearm, the rag up past his fingers
    Quaternion MoloHeld()
    {
        var hand = GrenHand;
        Vector3 fore = hand.parent != null ? hand.parent.position : hand.position - Vector3.up, along = hand.position - fore;
        along = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.up;
        Vector3 side = Vector3.Cross(along, hero.Body.transform.forward);
        return Quaternion.LookRotation(along, side.sqrMagnitude > 1e-3f ? side.normalized : Vector3.up);
    }

    Vector3 MoloInHand() => GrenAt();

    // (GrenadesDraw: into the same mesh as the grenades)
    void MoloAdd(Vector3 at, Quaternion q, float k)
    {
        if (!MoloReady() || k <= 0.001f) return;
        var asIs = new Color(1f, 1f, 1f, 0f);
        KcAdd(moBottle, at, q, kMoloLen * k, asIs);
        KcAdd(moRag, at, q, kMoloLen * k, asIs);
    }

    static Vector3 MoloRag(Vector3 at, Quaternion q) => at + q * Vector3.forward * (kMoloLen * 0.58f);

    // in the air: a dark thread of smoke off its rag (the flame: MoloFlames)
    void MoloSmoke(Grenade g, float dt)
    {
        g.Smoke += dt;
        if (g.Smoke < (OnQuest ? 0.08f : 0.04f)) return;
        g.Smoke = 0f;
        PuffAdd(MoloRag(g.P, g.Q), Vector3.up * 0.3f + Rnd(0.05f), 0.03f, Random.Range(0.12f, 0.2f), Random.Range(0.6f, 1f), new Color(0.13f, 0.12f, 0.11f, 0.28f), g.P - Vector3.up * 50f, Vector3.up, 1f, 1.2f, 0.25f, 4f);
    }

    // ------------------------------------------------------------------ breaking
    // `at` where it met something (facing `n`) going `v`; `on` the man it struck, if one
    void MoloSmash(Grenade g, Vector3 at, Vector3 v, Vector3 n, Man on)
    {
        g.Smashed = true;
        Play(Sfx.Glass, at, 0.9f);
        Play(Sfx.Fireball, at, 0.75f);
        Kick(at, 0.22f, 10f);
        AirBlast(at, 3.2f); // (the grass leans off it: FxAir.cs)
        // the glass
        if (BitsReady())
            for (int i = 0; i < (OnQuest ? 6 : 12); i++)
            {
                float k = Random.Range(0.012f, 0.03f);
                Vector3 way = Vector3.Reflect(v, n) * 0.18f + n * Random.Range(0.8f, 2.6f) + Rnd(2.2f);
                BitAdd(BitKind.Chip0 + Random.Range(0, 3), at + n * 0.03f, way, new Vector3(k, k * 0.3f, k * 1.5f), new Color(0.36f, 0.21f, 0.08f, 0.9f), Random.Range(6f, 12f));
            }
        if (on != null) Ignite(on);
        MoloBurst(at, v, n);
        // the fuel: down to the ground under it (off a wall, off a man) and along the way it was going
        if (!GroundUnder(at + n * 0.12f + Vector3.up * 0.3f, 3.2f, out var gh) || Ours(gh.collider.transform)) return;
        float lvl = WaterLevel(gh.point, 0.2f, 3f);
        if (!float.IsNaN(lvl) && lvl > gh.point.y + 0.03f) { MoloHiss(new Vector3(gh.point.x, lvl, gh.point.z)); return; }
        MoloPool(gh, v);
    }

    // into water before it broke: only a splash and a hiss
    void MoloInWater(Grenade g, Vector3 at)
    {
        g.Smashed = true;
        FxWaterShot(at, 0.6f);
        MoloHiss(at);
    }

    void MoloHiss(Vector3 at)
    {
        for (int i = 0; i < 3; i++) BurnPuffAdd(at + Rnd(0.15f), Random.Range(0.18f, 0.26f), 0f, 1f);
    }

    // the fuel going up as it breaks: a ball of flame tongues and sparks, a puff of hot smoke
    void MoloBurst(Vector3 at, Vector3 v, Vector3 n)
    {
        Vector3 on = Vector3.ProjectOnPlane(v, n) * 0.12f;
        for (int i = 0; i < (OnQuest ? 8 : 16); i++)
            BurnBitAdd(1, at + Rnd(0.25f) + n * 0.1f, Vector3.up * Random.Range(1.2f, 2.8f) + n * Random.Range(0.3f, 1.2f) + Flat(Rnd(1.6f)) + on, Random.Range(0.07f, 0.15f), Random.Range(0.35f, 0.7f), 0.9f, 1f);
        for (int i = 0; i < (OnQuest ? 6 : 14); i++)
            BurnBitAdd(3, at + Rnd(0.2f), Vector3.up * Random.Range(1.5f, 3.2f) + Rnd(2.2f), Random.Range(0.012f, 0.024f), Random.Range(0.6f, 1.3f), 0.25f, 1f);
        for (int i = 0; i < 3; i++)
            BurnBitAdd(2, at + Vector3.up * Random.Range(0.3f, 0.6f) + Flat(Rnd(0.3f)), Vector3.up * Random.Range(0.8f, 1.3f) + Flat(Rnd(0.4f)), Random.Range(0.25f, 0.38f), Random.Range(1.4f, 2.1f), 0.15f, 0.9f);
    }

    // the pool of burning fuel: flames over the ground in front of where it broke, more of them in its middle
    void MoloPool(RaycastHit gh, Vector3 v)
    {
        float now = Time.time;
        var p = new FirePool { At = gh.point, N = gh.normal, Born = now, Life = kFireLife * Random.Range(0.9f, 1.1f), NextCatch = now };
        Vector3 flat = Vector3.ProjectOnPlane(v, gh.normal);
        float sp = flat.magnitude;
        Vector3 way = sp > 0.5f ? flat / sp : Vector3.ProjectOnPlane(Random.onUnitSphere, gh.normal).normalized, side = Vector3.Cross(gh.normal, way).normalized;
        p.R = Mathf.Clamp(1.25f + sp * 0.06f, 1.25f, 2.2f);
        int count = OnQuest ? 12 : 22;
        for (int i = 0; i < count; i++)
        {
            float a = Random.value * 6.2832f, rr = Mathf.Sqrt(Random.value);
            Vector3 off = i == 0 ? way * (p.R * 0.1f) : way * (Mathf.Cos(a) * rr * p.R * 1.1f + p.R * 0.25f) + side * (Mathf.Sin(a) * rr * p.R * 0.75f);
            if (!GroundUnder(p.At + off + gh.normal * 0.6f, 1.3f, out var th) || Ours(th.collider.transform)) continue;
            if (Mathf.Abs(th.point.y - p.At.y) > 0.7f) continue;          // (over a ledge: not there)
            if (!float.IsNaN(WaterLevel(th.point, 0.05f, 1f))) continue;   // (under water)
            float d = Mathf.Clamp01(off.magnitude / (p.R * 1.35f));
            p.T.Add(new Tongue
            {
                P = th.point, Size = Mathf.Lerp(1.05f, 0.55f, d) * Random.Range(0.8f, 1.15f), Seed = Random.value,
                // it runs out from where it broke, and the edges go out first
                Delay = d * 0.45f + Random.Range(0f, 0.08f), End = p.Life - Random.Range(0f, 2.2f) * (0.4f + d), NextLick = now + Random.Range(0.3f, 1f),
            });
        }
        if (p.T.Count == 0) return;
        if (firePools.Count >= 6) firePools.RemoveAt(0);
        firePools.Add(p);
        ScorchPlace(p.At, p.N, gh.collider, p.R * 0.85f, new Color(2.8f, 0.75f, 0.1f));
    }

    // how much of a tongue there is at this age: growing in as the fuel runs there, dying down at its end
    static float TongueAt(Tongue t, float age)
    {
        if (age < t.Delay) return 0f;
        float g = BurnBack(Mathf.Clamp01((age - t.Delay) / 0.4f));
        if (age > t.End) g *= 1f - Mathf.Clamp01((age - t.End) / 1.2f);
        return g;
    }

    // ------------------------------------------------------------------ burning (Update): who catches fire
    void MoloUpdate()
    {
        float now = Time.time;
        for (int i = firePools.Count - 1; i >= 0; i--)
        {
            var p = firePools[i];
            float age = now - p.Born;
            if (age > p.Life + 1.3f) { firePools.RemoveAt(i); continue; }
            if (now >= p.NextCrackle)
            {
                p.NextCrackle = now + Random.Range(0.08f, 0.35f);
                if (age < p.Life - 1f) Play(Sfx.Flick, p.At + Flat(Rnd(p.R * 0.6f)), Random.Range(0.05f, 0.14f)); // (the fire crackling)
            }
            if (now < p.NextCatch) continue;
            p.NextCatch = now + 0.2f;
            float reach = p.R * 1.4f + 1.5f;
            foreach (var m in men)
            {
                if (m.Body == null || m.Killed || m.Rising || m.Broken || (m.Body.Hips.position - p.At).sqrMagnitude > reach * reach) continue;
                if (InPool(m, p, age)) Ignite(m);
            }
        }
    }

    // any of his parts low in one of its flames
    bool InPool(Man m, FirePool p, float age)
    {
        foreach (var t in p.T)
        {
            float g = TongueAt(t, age);
            if (g < 0.35f) continue;
            float r = 0.38f * t.Size + 0.12f, up = 0.9f + 0.5f * t.Size;
            foreach (var name in kBurnTouch)
            {
                var b = m.Body.Bone(name);
                if (b == null) continue;
                Vector3 d = b.position - t.P;
                if (d.y > -0.25f && d.y < up && d.x * d.x + d.z * d.z < r * r) return true;
            }
        }
        return false;
    }

    // (the hostile men: a fire to keep away from, as a grenade on the ground: GrenNear)
    bool FireNear(Vector3 p, float reach, out Vector3 at)
    {
        at = default;
        float now = Time.time, best = float.MaxValue;
        foreach (var f in firePools)
        {
            if (now - f.Born > f.Life - 1f) continue;
            float d = (f.At - p).magnitude - f.R;
            if (d > reach || d > best) continue;
            best = d;
            at = f.At;
        }
        return best < float.MaxValue;
    }

    // ------------------------------------------------------------------ drawn (BurnUpdate, with the burning men)
    bool MoloLit()
    {
        if (firePools.Count > 0 || (grPhase != 0 && grMolo && !grGone)) return true;
        foreach (var g in grenades) if (g.Molo) return true;
        return false;
    }

    void MoloFlames(float now)
    {
        // the rag's flame: in his hand, and in the air
        if (grPhase != 0 && grMolo && !grGone && hero != null && hero.Body != null)
            MoloRagFlame(MoloRag(MoloInHand(), MoloHeld()), heroVel, Ease(0.1f, 0.35f, grPhase == 1 ? grT : 1f), now, 0.3f);
        foreach (var g in grenades)
            if (g.Molo && !g.Smashed) MoloRagFlame(MoloRag(g.P, g.Q), g.V, 1f, now, 0.7f);
        // the firePools
        foreach (var p in firePools)
        {
            float age = now - p.Born, total = 0f, flare = 1f + 0.55f * Mathf.Exp(-age * 2.2f);
            foreach (var t in p.T)
            {
                float g = TongueAt(t, age);
                if (g <= 0.001f) continue;
                float breathe = .07f * Mathf.Sin(now * 2.6f + t.Seed * 6.3f) + .035f * Mathf.Sin(now * 4.3f + t.Seed * 2f);
                float H = kBurnFlameH * t.Size * (1f + breathe) * flare, R = kBurnFlameR * t.Size * (1f - breathe * .6f) * Mathf.Sqrt(flare);
                // leaning with the air a little, each its own way
                Vector3 sway = new Vector3(Mathf.Sin(now * 1.7f + t.Seed * 9f), 0f, Mathf.Cos(now * 1.3f + t.Seed * 5f)) * 0.2f;
                Vector3 tip = (Vector3.up + sway).normalized * (H * g), bend = (Vector3.up + sway * 0.3f).normalized * (H * .45f * g);
                float er = age > t.End ? Mathf.Clamp01((age - t.End) / 1.2f) * .45f : 0f;
                burnFlames.Add(t.P + Vector3.up * 0.02f, 0f, new Vector4(tip.x, tip.y, tip.z, R * g), new Vector4(bend.x, bend.y, bend.z, t.Seed), new Vector4(1f, er, 0f, 0f));
                total += g;
                if (g > .7f && now >= t.NextLick)
                {
                    t.NextLick = now + Random.Range(.5f, 1.2f) / Mathf.Max(.6f, t.Size);
                    BurnBitAdd(1, t.P + Vector3.up * (H * .8f), Vector3.up * Random.Range(.65f, 1.05f) + Flat(Random.insideUnitSphere) * .15f, R * Random.Range(.4f, .55f), Random.Range(.45f, .75f), .6f, 1f, t.Seed);
                }
            }
            float amount = total / p.T.Count;
            if (amount <= .01f) continue;
            if (now >= p.NextEmber)
            {
                p.NextEmber = now + Random.Range(.04f, .1f) / Mathf.Max(.3f, amount);
                var t = p.T[Random.Range(0, p.T.Count)];
                BurnBitAdd(3, t.P + Vector3.up * Random.Range(.1f, .35f) + Flat(Rnd(.2f)), Vector3.up * Random.Range(1f, 1.8f) + Rnd(.4f), Random.Range(.012f, .022f), Random.Range(.8f, 1.5f), .2f, 1f);
            }
            if (now >= p.NextPuff)
            {
                p.NextPuff = now + Random.Range(.22f, .38f);
                var t = p.T[Random.Range(0, p.T.Count)];
                BurnBitAdd(2, t.P + Vector3.up * (kBurnFlameH * t.Size * 1.1f), Vector3.up * Random.Range(.6f, .9f) + Flat(Rnd(.15f)), Random.Range(.14f, .22f), Random.Range(1.6f, 2.3f), .1f, .45f);
            }
            // fuel smoke: thick and black over it
            if (now >= p.NextSmoke && amount > .3f)
            {
                p.NextSmoke = now + (OnQuest ? .35f : .18f);
                float size = Random.Range(.9f, 1.5f) * Mathf.Sqrt(p.R / 1.6f);
                var t = p.T[Random.Range(0, p.T.Count)];
                PuffAdd(t.P + Vector3.up * (0.9f + .4f * Random.value), Vector3.up * Random.Range(.7f, 1.2f) + Rnd(.12f), size * .3f, size * 1.7f, Random.Range(2.2f, 3.4f),
                    new Color(.07f, .065f, .06f, .42f * amount), p.At, p.N, SunAt(p.At + Vector3.up), .8f, .45f, Random.Range(6f, 16f));
            }
            // its glow on the ground and in the air over it
            float flicker = .9f + .07f * Mathf.Sin(now * 5.3f) * Mathf.Sin(now * 2.2f + 1f) + .03f * Mathf.Sin(now * 9.7f);
            BurnGlowQuad(p.At + p.N * .03f, 1f, p.R * 1.7f, .75f * amount * flicker);
            BurnGlowQuad(p.At + Vector3.up * .55f, 0f, p.R * 1.15f, .45f * amount * flicker);
        }
    }

    // the rag alight: a small flame streaming back from the way it goes
    void MoloRagFlame(Vector3 at, Vector3 vel, float k, float now, float glow)
    {
        if (k <= .001f) return;
        float speed = vel.magnitude, stretch = Mathf.Clamp01(speed / 12f) * .9f;
        float breathe = .1f * Mathf.Sin(now * 9f) + .05f * Mathf.Sin(now * 15f + 1f);
        float H = .15f * (1f + breathe) * (1f + stretch) * k, R = .045f * (1f - breathe * .5f) / Mathf.Sqrt(1f + stretch) * k;
        Vector3 wind = -Vector3.ClampMagnitude(vel, 12f);
        Vector3 tip = (Vector3.up * 2.4f + wind * kBurnWind).normalized * H, bend = (Vector3.up * 2.4f + wind * (kBurnWind * .3f)).normalized * (H * .45f);
        burnFlames.Add(at, 0f, new Vector4(tip.x, tip.y, tip.z, R), new Vector4(bend.x, bend.y, bend.z, .37f), new Vector4(1f, 0f, stretch, 0f));
        if (Random.value < .12f) BurnBitAdd(3, at + tip * .5f, Vector3.up * Random.Range(.6f, 1.2f) + vel * .3f + Rnd(.25f), Random.Range(.008f, .014f), Random.Range(.4f, .8f), .15f, 1f);
        BurnGlowQuad(at, 0f, .5f, glow * k * (.9f + .1f * Mathf.Sin(now * 13f)));
    }
}
