// Grenades: hold the button (G on a keyboard) and he draws his arm back, the way it'll fly drawn from his hand to where
// it comes down; the camera turns under the same finger; let go and he throws. It bounces, rolls, rings on the floor,
// smokes a little and goes off after its fuse as the sandbox's blast (Game.Blast), which also hurts here. Hostile men run
// from it; the others look round at it.
//
// The pin, the hold and the throws are GTA V's out of Grand Theft Gmod (GtaGren.cs: over the shoulder, under the arm when
// you look down, others on the move), as the addon plays them; without them his arms are turned by hand (GrenArms). A gun in his hands is put away for it and is back after.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class Grenade { public Vector3 P, V, W; public Quaternion Q; public float Age, Smoke, Rang; public bool Down, Seen, Molo, Smashed; }
    readonly List<Grenade> grenades = new List<Grenade>();
    const string kPrefFuse = "delirium.fuse";
    float grenFuse = 3f;
    const float kGrenR = 0.045f, kGrenHurt = 210f;
    int grPhase;                 // 0 no, 1 arm back (held), 2 throwing
    float grT, grNext;
    bool grAimWas, grLet, grGone, grKey;
    bool grMolo;                 // this throw is a molotov (Molotov.cs)
    // what the hero has picked in the menu's weapons (Menu.cs): 0 a gun or his fists, 1 grenades, 2 molotovs. Held, his
    // hands are empty (the fists' weapon) and the right button (Punch's place) is Throw
    int heroThrow;
    static readonly string[] kThrowLabels = { "Grenade", "Molotov" };
    int hGrenId = kNone;
    Vector2 hGrenLast;
    BitShape grBody, grLever;
    Mesh grMesh, grArc;
    Material grArcMat;
    const float kGrLen = 0.082f * 1.35f;


    bool CanThrow => heroOn && hero != null && !hero.Killed && !hero.Rising && heroMode == 0 && !vrOn && !riding && !climbing && clAir == null
        && !heroSwim && !heroDiving && !diveDoll && !heroNoclip && kcOn == 0;

    // the throw's times (s): his arm back to the hand letting go, and all of it
    float GrenGo => grSet != null ? grSet.Fire : 0.17f;
    float GrenLen => grSet != null ? grSet.Done + 0.12f : 0.64f; // (done as the addon has it; up out of his stance over it)
    GtaAnim.ThrowSet grSet;      // GTA V's throw, picked as he lets go (null: the sandbox's own)
    float grUp, grLiveT, grStand; // how steep; the live hold's clock; 1 standing still (his whole body's the clip's)
    GtaAnim.Frame[] grA, grB;
    bool grPosed;

    // how far up he looks, as the addon has it: level at 0 (from 18 degrees down), steep at 1 (60 up)
    float GrenUp => Mathf.Clamp01(1f - 1.66858792f * (1f - Mathf.Clamp01((-hCamPitch + 70f) / 130f)));

    // the clips of this throw: a molotov's own where the addon has them, else the grenade's
    GtaAnim.Clip GPin => grMolo ? GtaAnim.MoloPin : GtaAnim.GrenPin;
    GtaAnim.Clip[] GLive => grMolo && GtaAnim.MoloLive[0].Ok ? GtaAnim.MoloLive : GtaAnim.GrenLive;
    GtaAnim.ThrowSet GOver => grMolo && GtaAnim.MoloOver.Ok ? GtaAnim.MoloOver : GtaAnim.GrenOver;
    GtaAnim.ThrowSet GUnder => grMolo && GtaAnim.MoloUnder.Ok ? GtaAnim.MoloUnder : GtaAnim.GrenUnder;
    GtaAnim.ThrowSet GMove(int i) => grMolo && GtaAnim.MoloMove[i].Ok ? GtaAnim.MoloMove[i] : GtaAnim.GrenMove[i];

    void GrenPick()
    {
        grSet = null;
        if (!GtaAnim.GrenOk) return;
        grUp = GrenUp;
        Vector3 v = new Vector3(heroVel.x, 0f, heroVel.z);
        if (-hCamPitch <= -18f && GUnder.Ok) grSet = GUnder;
        else if (v.magnitude > 0.5f)
        {
            float a = Vector3.SignedAngle(Quaternion.Euler(0f, hCamYaw, 0f) * Vector3.forward, v, Vector3.up); // (+ to his right)
            grSet = GMove(Mathf.Abs(a) <= 45f ? 0 : Mathf.Abs(a) >= 135f ? 1 : a < 0f ? 2 : 3);
        }
        if (grSet == null || !grSet.Ok) grSet = GOver;
    }

    void GrenPress(int finger, Vector2 at, bool molo = false)
    {
        hGrenId = finger;
        hGrenLast = at;
        GrenBegin(molo);
    }

    void GrenBegin(bool molo = false)
    {
        if (grPhase != 0 || !CanThrow || Time.time < grNext) return;
        grMolo = molo;
        grPhase = 1;
        grT = grLiveT = 0f;
        grSet = null;
        grLet = grGone = false;
        grAimWas = heroAim;
        mel = null;
        heroPunchAt = -1f;
        if (molo) Play(Sfx.Flick, heroPos + Vector3.up * 1.3f, 0.5f); // (a lighter to the rag)
        else Play(Sfx.Pin, heroPos + Vector3.up * 1.3f, 0.5f);
    }

    void GrenStop()
    {
        if (grPhase == 0) return;
        grPhase = 0;
        heroAim = grAimWas && heroMode == 0;
        hGrenId = kNone;
    }

    // (each frame, after the hero's own)
    void GrenadeUpdate(float dt)
    {
        if (weapon % kGuns.Length != 0) heroThrow = 0; // (a gun picked some other way: the gun's)
        // (a keyboard: F, as the gun's Fire, while a grenade or a molotov is the weapon)
        if (heroThrow != 0 && Input.GetKeyDown(KeyCode.F)) { grKey = true; GrenBegin(heroThrow == 2); }
        if (!Input.GetKey(KeyCode.F)) grKey = false;
        if (grPhase != 0 && (!CanThrow && kcOn == 0)) GrenStop();
        if (grPhase != 0)
        {
            grT += dt;
            // square to where you look, stepping sideways and back as with a gun up
            heroAim = grPhase == 1 || grT < GrenLen - 0.25f || grAimWas;
            if (grPhase == 1)
            {
                if (hGrenId == kNone && !grKey) grLet = true;
                if (grLet && grT >= 0.24f) { grPhase = 2; grT = 0f; GrenPick(); }
            }
            else
            {
                if (!grGone && grT >= GrenGo) GrenGoes();
                if (grT >= GrenLen) { grPhase = 0; heroAim = grAimWas; grNext = Time.time + 0.1f; }
            }
        }
        for (int i = grenades.Count - 1; i >= 0; i--)
        {
            var g = grenades[i];
            g.Age += dt;
            if (g.Molo)
            {
                // (no fuse: it breaks on what it meets: Molotov.cs)
                if (g.Smashed || g.Age > 20f || g.P.y < -500f) { grenades.RemoveAt(i); continue; }
                if (dt > 0f) GrenFly(g, dt);
                if (g.Smashed) grenades.RemoveAt(i);
                continue;
            }
            if (g.Age >= grenFuse)
            {
                grenades.RemoveAt(i);
                Blast(g.P + Vector3.up * 0.05f, kGrenHurt);
                continue;
            }
            if (g.P.y < -500f) { grenades.RemoveAt(i); continue; }
            if (dt > 0f) GrenFly(g, dt);
        }
    }

    Transform GrenHand => hero.Body.Bone("RightHand");

    Vector3 GrenAt()
    {
        var hand = GrenHand;
        var fore = hand.parent != null ? hand.parent.position : hand.position - Vector3.up;
        return hand.position + (hand.position - fore).normalized * 0.075f;
    }

    void GrenGoes()
    {
        grGone = true;
        // (never let go inside a wall his arm's gone through)
        Vector3 chest = heroPos + Vector3.up * 1.35f, at = KcClear(chest, GrenAt(), kGrenR + 0.02f);
        var g = new Grenade { P = at, V = GrenWay(at), Q = Random.rotationUniform, W = Random.onUnitSphere * 14f, Molo = grMolo };
        if (grenades.Count >= 8) grenades.RemoveAt(0);
        grenades.Add(g);
        Play(Sfx.Jump, at, 0.5f); // (the arm's air)
        if (g.Molo) { g.Q = MoloHeld(); g.W = Random.onUnitSphere * 8f; return; } // (a bottle: no lever)
        // its lever flies off
        BitAdd(BitKind.Chip0, at, g.V * 0.45f + Vector3.up * 1.6f + cam.transform.right * 1.2f + Rnd(0.6f), new Vector3(0.014f, 0.004f, 0.085f), new Color(0.62f, 0.63f, 0.60f, 1f), 12f);
    }

    // thrown so as to come down where the crosshair is (as far as an arm can)
    Vector3 GrenWay(Vector3 from)
    {
        Vector3 eye = cam.transform.position, look = cam.transform.forward, to = eye + look * 34f;
        float start = Mathf.Max(0f, Vector3.Dot(from - eye, look)); // (not something between the camera and him)
        if (Physics.Raycast(eye + look * start, look, out var h, 34f - Mathf.Min(start, 10f), VrWorldMask(), QueryTriggerInteraction.Ignore)) to = h.point + h.normal * kGrenR;
        Vector3 d = to - from;
        float far = new Vector3(d.x, 0f, d.z).magnitude, t = Mathf.Clamp(0.30f + far * 0.052f, 0.34f, 1.75f);
        return Vector3.ClampMagnitude(d / t - Physics.gravity * (0.5f * t), 21f);
    }

    // a step of its way: true if it touched something (`n` there, `into` how hard)
    static bool GrenStep(ref Vector3 p, ref Vector3 v, float dt, out Vector3 n, out float into)
    {
        n = Vector3.up;
        into = 0f;
        Vector3 was = v;
        v += Physics.gravity * dt;
        Vector3 step = (was + v) * (0.5f * dt);
        float far = step.magnitude;
        if (far < 1e-6f) return false;
        if (!Physics.SphereCast(p, kGrenR, step / far, out var h, far + 0.002f, VrWorldMask(), QueryTriggerInteraction.Ignore) || h.collider is CharacterController) { p += step; return false; }
        n = h.normal;
        p += step / far * Mathf.Max(0f, h.distance - 0.002f) + n * 0.001f;
        into = -Vector3.Dot(v, n);
        Vector3 along = v + n * into;
        if (into > 0.8f) v = along * 0.62f + n * (into * 0.34f);
        else
        {
            // rolling: slower and slower
            float s = along.magnitude;
            v = s > 1e-4f ? along * (Mathf.Max(0f, s - 4.2f * dt) / s) : Vector3.zero;
        }
        return true;
    }

    void GrenFly(Grenade g, float dt)
    {
        Vector3 was = g.P, wasV = g.V;
        bool hit = GrenStep(ref g.P, ref g.V, dt, out Vector3 n, out float into);
        if (g.Molo && WaterCrossed(was, g.P, out Vector3 wetAt)) { MoloInWater(g, wetAt); return; }
        if (hit && g.Molo) { MoloSmash(g, g.P, wasV, n, null); return; } // (glass: it breaks on whatever it meets)
        if (hit)
        {
            Vector3 along = Vector3.ProjectOnPlane(g.V, n);
            g.W = Vector3.Cross(n, along) / kGrenR + (into > 0.8f ? Rnd(into * 1.2f) : Vector3.zero);
            g.W = Vector3.ClampMagnitude(g.W, 40f);
            if (into > 0.7f && Time.time > g.Rang)
            {
                g.Rang = Time.time + 0.05f;
                Play(Sfx.Clunk, g.P, Mathf.Clamp(into * 0.12f, 0.12f, 0.8f));
                if (into > 3f)
                {
                    float lit = SunAt(g.P + n * 0.1f);
                    for (int i = 0; i < 3; i++) PuffAdd(g.P - n * 0.03f, n * 0.35f + Vector3.ProjectOnPlane(Rnd(0.8f), n), 0.05f, Random.Range(0.18f, 0.30f), Random.Range(0.5f, 0.9f), new Color(0.80f, 0.76f, 0.70f, 0.20f), g.P - n * kGrenR, n, lit, 3f, 0.05f, 10f);
                }
            }
            g.Down = true;
            if (!g.Seen) { g.Seen = true; GrenSeen(g.P); }
        }
        else if (g.V.sqrMagnitude > 4f && g.Age > 0.08f) { GrenMen(g, was); if (g.Smashed) return; }
        if (WaterCrossed(was, g.P, out Vector3 wet)) { FxWaterShot(wet, 1.3f); Play(Sfx.Splash, wet, 0.5f); g.V *= 0.25f; }
        float w = g.W.magnitude;
        if (w > 0.01f) g.Q = Quaternion.AngleAxis(w * dt * Mathf.Rad2Deg, g.W / w) * g.Q;
        if (g.Molo) { MoloSmoke(g, dt); return; } // (its rag's flame and smoke: Molotov.cs)
        // the fuse's thread of smoke
        g.Smoke += dt;
        if (g.Smoke > (OnQuest ? 0.08f : 0.035f))
        {
            g.Smoke = 0f;
            PuffAdd(g.P + g.Q * Vector3.forward * 0.05f, Vector3.up * 0.25f + Rnd(0.05f), 0.025f, Random.Range(0.11f, 0.19f), Random.Range(0.6f, 1.1f), new Color(0.90f, 0.90f, 0.92f, 0.20f), g.P - Vector3.up * 50f, Vector3.up, 1f, 1.2f, 0.2f, 4f);
        }
    }

    // off a man: it drops at his feet
    void GrenMen(Grenade g, Vector3 was)
    {
        foreach (var m in men)
        {
            if (m.Hero || m.Body == null) continue;
            if ((m.Body.Hips.position - g.P).sqrMagnitude > 2.5f) continue;
            foreach (var part in kGrenParts)
            {
                var b = m.Body.Bone(part);
                if (b == null) continue;
                Vector3 off = g.P - b.position;
                if (off.sqrMagnitude > 0.17f * 0.17f || Vector3.Dot(off, g.V) > 0f) continue;
                Vector3 n = off.normalized;
                if (g.Molo) { MoloSmash(g, g.P, g.V, n, m); return; } // (on him: he's alight)
                Play(Sfx.Punch, g.P, 0.3f);
                g.V = Vector3.Reflect(g.V, n) * 0.22f;
                g.P = was;
                if (!m.Rising && !m.Killed && nm.State(m.Body.transform).Ragdolled) nm.Ragdoll(m.Body.transform, -n * 14f);
                return;
            }
        }
    }
    static readonly string[] kGrenParts = { "Head", "Spine3", "Spine1", "Hips", "LeftLeg", "RightLeg" };

    // down among them: whoever's near and on his feet turns to look
    void GrenSeen(Vector3 at)
    {
        foreach (var x in men)
        {
            if (x.Hero || x.Rising || x.Killed || x.Body == null || (x.Body.Hips.position - at).sqrMagnitude > 36f) continue;
            var st = nm.State(x.Body.transform);
            if (!st.Ragdolled || st.Fallen) continue;
            nm.React(x.Body.transform, "headLook start=true alwaysLook=true pos=" + V(at));
            x.FlinchUntil = Time.time + 1.5f; // (let go then: Mind)
        }
    }

    // a live one near `p`: the nearest (the hostile men's: Bots.cs)
    bool GrenNear(Vector3 p, float reach, out Vector3 at)
    {
        at = default;
        float best = reach * reach;
        bool any = false;
        foreach (var g in grenades)
        {
            float d = (g.P - p).sqrMagnitude;
            if (g.Molo || !g.Down || d > best) continue;
            best = d;
            at = g.P;
            any = true;
        }
        return any;
    }

    // what a grenade does to a man beside being thrown: most of it close by, a wall between takes three quarters
    void GrenHurt(Man m, Vector3 at, float radius, float hurt)
    {
        Vector3 to = m.Body.Hips.position - at;
        float d = to.magnitude, reach = radius * 0.8f;
        if (d >= reach || m.Killed) return;
        float k = 1f - d / reach;
        hurt *= Mathf.Min(1f, k * 1.35f);
        if (d > 0.3f && BlockedByWorld(at + Vector3.up * 0.15f, to / d, d)) hurt *= 0.25f;
        m.HurtAt = Time.time;
        if (Immortal(m)) return;
        m.Health = Mathf.Max(0f, m.Health - hurt);
        if (m.Health <= 0f) m.Killed = true; // (a plain ragdoll from now on: Mind)
    }

    // ------------------------------------------------------------------ his arms
    // how much of him the throw has
    float GrenWeight => grPhase == 0 ? 0f : grPhase == 1 ? Ease(0f, 0.22f, grT) : 1f - Ease(GrenLen - (grSet != null ? 0.38f : 0.25f), GrenLen, grT);

    // (HeroPose, first) this frame's pose out of GTA V's clips into grA; standing, his whole body goes with it
    void GrenFrames(GtaAnim.Frame[] his)
    {
        grPosed = false;
        if (grPhase == 0 || !GtaAnim.GrenOk) return;
        if (grA == null) { grA = new GtaAnim.Frame[Mannequin.BoneCount]; grB = new GtaAnim.Frame[Mannequin.BoneCount]; }
        float dt = Time.deltaTime, w = GrenWeight;
        grStand = Mathf.MoveTowards(grPhase == 1 && grT < 0.02f ? 0f : grStand, new Vector3(heroVel.x, 0f, heroVel.z).magnitude < 0.4f && heroGround ? 1f : 0f, dt / 0.2f);
        if (grPhase == 1 || grT < 0.1f)
        {
            // the pin, then held live
            if (grPhase == 1) grLiveT += dt;
            var pinC = GPin; // (a molotov has none: straight to holding it live)
            float pin = pinC.Ok ? pinC.Dur : 0f, live = pinC.Ok ? Ease(pin - 0.12f, pin + 0.13f, grLiveT) : 1f;
            if (!GrenLivePose(grA)) return;
            if (live < 1f && GtaAnim.Pose(pinC, Mathf.Clamp01(grLiveT / pin), grB)) GtaAnim.Blend(grA, grB, 1f - live);
        }
        if (grPhase == 2 && grSet != null)
        {
            // (into the throw over a tenth of a second)
            var into = grT < 0.1f ? grB : grA;
            var c = grSet.C[0];
            if (!GtaAnim.Pose(c, Mathf.Clamp01(grT / c.Dur), into)) return;
            if (grUp > 0.01f && grSet.C[1] != c)
            {
                if (grC == null) grC = new GtaAnim.Frame[Mannequin.BoneCount];
                if (GtaAnim.Pose(grSet.C[1], Mathf.Clamp01(grT / grSet.C[1].Dur), grC)) GtaAnim.Blend(into, grC, grUp);
            }
            if (grT < 0.1f) GtaAnim.Blend(grA, grB, Ease(0f, 0.1f, grT));
        }
        grPosed = true;
        if (grStand > 0f) GtaAnim.Blend(his, grA, w * grStand);
    }
    GtaAnim.Frame[] grC;

    // held live: level blended to up or down with where he looks
    bool GrenLivePose(GtaAnim.Frame[] into)
    {
        var lives = GLive;
        var c = lives[0];
        if (!GtaAnim.Pose(c, Mathf.Repeat(grLiveT / c.Dur, 1f), into)) return false;
        float up = -hCamPitch, k = up > 0f ? Mathf.Clamp01(up / 60f) : Mathf.Clamp01(-up / 70f);
        var d = lives[up > 0f ? 1 : 2];
        if (k > 0.01f && d.Ok)
        {
            if (grC == null) grC = new GtaAnim.Frame[Mannequin.BoneCount];
            if (GtaAnim.Pose(d, Mathf.Repeat(grLiveT / d.Dur, 1f), grC)) GtaAnim.Blend(into, grC, k);
        }
        return true;
    }

    // (HeroPose, after the clips and the gun's aim) the throw on his upper body; walking, his legs go on as they were
    void GrenPose(Mannequin body)
    {
        if (grPhase == 0) return;
        float w = GrenWeight;
        if (!grPosed) { GrenArms(body, w); return; }
        foreach (int i in upperBones)
            if (i >= 0) body.Bones[i].rotation = Quaternion.Slerp(body.Bones[i].rotation, body.World(grA, i, heroYaw), w);
    }

    // the sandbox's own throw: turned from the throwing side and back, then through and over
    void GrenArms(Mannequin body, float w)
    {
        Vector3 r = body.transform.right, f = body.transform.forward, u = Vector3.up;
        float go = 0f, on = 0f, sway = Mathf.Sin(Time.time * 2.1f) * 1.2f;
        if (grPhase == 2) { go = Ease(0f, 0.19f, grT); on = Ease(0.16f, 0.40f, grT); }
        float twist = Mathf.Lerp(Mathf.Lerp(34f + sway, -16f, go), -34f, on), bend = Mathf.Lerp(Mathf.Lerp(-9f, 8f, go), 20f, on);
        int n = bendBones.Length;
        var turn = Quaternion.AngleAxis(twist * w / n, u) * Quaternion.AngleAxis(bend * w / n, r);
        foreach (int i in bendBones)
            if (i >= 0) body.Bones[i].rotation = turn * body.Bones[i].rotation;
        // (his head stays on where you look)
        var neck = body.Bone("Neck");
        if (neck != null) neck.rotation = Quaternion.AngleAxis(-twist * w * 0.8f, u) * neck.rotation;
        // the throwing arm: cocked by his ear, over the top with the elbow leading, down across him
        GrenArm(body, "Right", Slerp3(r * 0.72f + u * 0.22f - f * 0.62f, r * 0.42f + u * 0.62f + f * 0.62f, r * 0.02f - u * 0.30f + f * 0.92f, go, on),
            Slerp3(r * 0.10f + u * 0.92f - f * 0.34f, r * 0.10f + u * 0.60f + f * 0.78f, -r * 0.42f - u * 0.62f + f * 0.62f, go, on), w);
        // the other one points the way, then is pulled in as he turns
        GrenArm(body, "Left", Slerp3(-r * 0.30f + u * 0.12f + f * 0.92f, -r * 0.62f - u * 0.30f + f * 0.55f, -r * 0.55f - u * 0.78f - f * 0.10f, go, on),
            Slerp3(-r * 0.05f + u * 0.30f + f * 0.92f, r * 0.15f + u * 0.05f + f * 0.95f, r * 0.25f - u * 0.05f + f * 0.90f, go, on), w);
    }

    static Vector3 Slerp3(Vector3 a, Vector3 b, Vector3 c, float ab, float bc) => Vector3.Slerp(Vector3.Slerp(a.normalized, b.normalized, ab), c.normalized, bc);

    static void GrenArm(Mannequin body, string side, Vector3 upper, Vector3 lower, float w)
    {
        Transform up = body.Bone(side + "Arm"), fore = body.Bone(side + "ForeArm"), hand = body.Bone(side + "Hand");
        if (up == null || fore == null || hand == null) return;
        up.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fore.position - up.position, upper), w) * up.rotation;
        fore.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(hand.position - fore.position, lower), w) * fore.rotation;
    }

    // ------------------------------------------------------------------ drawn (LateUpdate, once he's posed)
    bool GrenReady()
    {
        if (!BitsReady()) return false;
        if (grBody != null) return true;
        // an M67: a steel ball in olive paint, a yellow band, its fuse on top (lengths over its 82 mm)
        Color olive = new Color(0.27f, 0.32f, 0.18f, 0.10f), steel = new Color(0.55f, 0.56f, 0.54f, 0.85f);
        grBody = BitLathe(new[] { V2(0f, 0f), V2(.15f, .003f), V2(.26f, .04f), V2(.34f, .12f), V2(.385f, .24f), V2(.397f, .36f), V2(.385f, .48f), V2(.345f, .585f), V2(.29f, .665f), V2(.255f, .70f), V2(.20f, .735f), V2(.165f, .75f), V2(.165f, .80f),
            V2(.135f, .805f), V2(.135f, .95f), V2(.10f, 1f), V2(0f, 1f) }, 12, olive, steel, 1f, 18);
        for (int i = 0; i < grBody.V.Length; i++)
        {
            float z = grBody.V[i].z + 0.5f;
            Vector3 d = new Vector3(grBody.V[i].x, grBody.V[i].y, (z - 0.36f) * 1.05f);
            if (z < 0.70f && d.sqrMagnitude > 1e-4f) grBody.N[i] = d.normalized; // (round, not in bands)
            if (z > 0.60f && z < 0.69f) grBody.C[i] = new Color(0.86f, 0.70f, 0.14f, 0.05f);
        }
        // the lever: over the fuse and down its side
        var v = new List<Vector3>(); var no = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
        GrenBox(v, no, c, t, new Vector3(0.07f, 0f, 0.515f), new Vector3(0.36f, 0.13f, 0.03f), 0f, steel);
        GrenBox(v, no, c, t, new Vector3(0.335f, 0f, 0.36f), new Vector3(0.03f, 0.13f, 0.34f), 25f, steel);
        GrenBox(v, no, c, t, new Vector3(0.435f, 0f, 0.02f), new Vector3(0.03f, 0.12f, 0.40f), 3f, steel);
        grLever = new BitShape { V = v.ToArray(), N = no.ToArray(), C = c.ToArray(), T = t.ToArray() };
        BitOutward(grLever);
        grMesh = new Mesh { name = "grenades" };
        grMesh.MarkDynamic();
        return true;
    }

    static void GrenBox(List<Vector3> v, List<Vector3> n, List<Color32> c, List<int> t, Vector3 at, Vector3 size, float tilt, Color col)
    {
        var q = Quaternion.AngleAxis(tilt, Vector3.up);
        for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 d = a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward, e = a == 0 ? Vector3.up : a == 1 ? Vector3.forward : Vector3.right, g = Vector3.Cross(d, e);
                int o = v.Count;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 p = (d * s + e * ((k & 1) * 2 - 1) + g * ((k >> 1) * 2 - 1)) * 0.5f;
                    v.Add(at + q * Vector3.Scale(p, size));
                    n.Add(q * (d * s));
                    c.Add(col);
                }
                t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o + 2); t.Add(o + 1); t.Add(o + 3);
            }
    }

    void GrenadesDraw()
    {
        bool inHand = grPhase == 1 || (grPhase == 2 && !grGone);
        if ((grenades.Count == 0 && !inHand) || !GrenReady()) return;
        kcV.Clear(); kcN.Clear(); kcC.Clear(); kcI.Clear();
        var asIs = new Color(1f, 1f, 1f, 0f);
        foreach (var g in grenades)
        {
            if (g.Molo) { MoloAdd(g.P, g.Q, 1f); continue; }
            KcAdd(grBody, g.P, g.Q, kGrLen, asIs);
        }
        if (inHand && grMolo) MoloAdd(MoloInHand(), MoloHeld(), Ease(0f, 0.12f, grPhase == 1 ? grT : 1f));
        else if (inHand)
        {
            var hand = GrenHand;
            Vector3 at = GrenAt(), along = (at - hand.position).normalized, side = Vector3.Cross(along, hero.Body.transform.forward);
            var q = Quaternion.LookRotation(side.sqrMagnitude > 1e-3f ? side.normalized : Vector3.up, along);
            float k = Ease(0f, 0.12f, grPhase == 1 ? grT : 1f);
            KcAdd(grBody, at, q, kGrLen * k, asIs);
            KcAdd(grLever, at, q, kGrLen * k, asIs);
        }
        grMesh.Clear();
        grMesh.SetVertices(kcV);
        grMesh.SetNormals(kcN);
        grMesh.SetColors(kcC);
        grMesh.SetTriangles(kcI, 0, true);
        Graphics.DrawMesh(grMesh, Matrix4x4.identity, bitMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.On, true);
    }

    // the way it'd go if he let go now, to where it first comes down (once the camera's placed: a ribbon turned to it)
    void GrenArc()
    {
        if (grPhase != 1 || kcOn != 0) return;
        if (grArc == null)
        {
            var sh = Shader.Find("Hidden/Delirium/Arc");
            if (sh == null) { Debug.LogWarning("[Fx] no Hidden/Delirium/Arc shader"); return; }
            grArcMat = new Material(sh);
            grArc = new Mesh { name = "grenade's way" };
            grArc.MarkDynamic();
        }
        // from where he'll let go (over his shoulder, or low by his side), not where his hand is now
        var way = Quaternion.Euler(0f, hCamYaw, 0f);
        bool under = GtaAnim.GrenOk && -hCamPitch <= -18f && GUnder.Ok;
        Vector3 p = heroPos + way * (under ? new Vector3(0.53f, 0.38f, 0.44f) : new Vector3(0.24f, 2.0f, 0.30f)), v = GrenWay(p), eye = cam.transform.position, last = p, n = Vector3.up;
        kcV.Clear(); kcC.Clear(); kcU.Clear(); kcI.Clear();
        float gone = 0f, show = Ease(0.05f, 0.25f, grT);
        bool down = false;
        Vector3 across = cam.transform.right;
        for (int i = 0; i <= 90; i++)
        {
            Vector3 dir = v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.down, a = Vector3.Cross(dir, eye - p);
            if (a.sqrMagnitude > 1e-6f) across = a.normalized;
            float wide = Mathf.Max(0.012f, 0.0062f * Vector3.Distance(eye, p));
            var c = new Color(0f, Mathf.Clamp01(i / 22f), 0f, 0.95f * show * Mathf.Clamp01(gone / 0.8f));
            kcV.Add(p - across * wide); kcV.Add(p + across * wide);
            kcC.Add(c); kcC.Add(c);
            kcU.Add(new Vector2(-1f, gone)); kcU.Add(new Vector2(1f, gone));
            if (i > 0) { int o = kcV.Count - 4; kcI.Add(o); kcI.Add(o + 1); kcI.Add(o + 2); kcI.Add(o + 2); kcI.Add(o + 1); kcI.Add(o + 3); }
            if (down) break;
            last = p;
            down = GrenStep(ref p, ref v, 0.03f, out n, out _);
            gone += Vector3.Distance(last, p);
        }
        if (down)
        {
            Vector3 x = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(n, x), mid = p - n * (kGrenR - 0.012f);
            float beat = 1f + 0.05f * Mathf.Sin(Time.unscaledTime * 5f), wide = Mathf.Max(0.018f, 0.0058f * Vector3.Distance(eye, mid));
            for (int ring = 0; ring < 2; ring++)
            {
                float r = ring == 0 ? Mathf.Max(0.34f, 0.030f * Vector3.Distance(eye, mid)) * beat : wide * 1.2f, half = ring == 0 ? wide : wide * 1.2f;
                int o = kcV.Count;
                for (int j = 0; j <= 32; j++)
                {
                    float th = j * Mathf.PI / 16f;
                    Vector3 d = x * Mathf.Cos(th) + y * Mathf.Sin(th);
                    var c = new Color(1f, 1f, 0f, 0.95f * show);
                    kcV.Add(mid + d * (r - half)); kcV.Add(mid + d * (r + half));
                    kcC.Add(c); kcC.Add(c);
                    kcU.Add(new Vector2(-1f, 0f)); kcU.Add(new Vector2(1f, 0f));
                    if (j == 32) continue;
                    int q = o + j * 2;
                    kcI.Add(q); kcI.Add(q + 1); kcI.Add(q + 2); kcI.Add(q + 2); kcI.Add(q + 1); kcI.Add(q + 3);
                }
            }
        }
        grArcMat.SetFloat("_Run", Mathf.Repeat(Time.unscaledTime * 1.1f, 1f));
        grArc.Clear();
        grArc.SetVertices(kcV);
        grArc.SetColors(kcC);
        grArc.SetUVs(0, kcU);
        grArc.SetTriangles(kcI, 0, true);
        Graphics.DrawMesh(grArc, Matrix4x4.identity, grArcMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }

    // the right button while a grenade or a molotov is the weapon (Punch's and Aim's place)
    void GrenGui(float w, float h)
    {
        if (heroThrow == 0 || heroMode != 0) return;
        Disc(BtnAim(w, h), kBtnR, grPhase != 0 ? new Color(0.35f, 0.75f, 1f, 0.7f) : heroThrow == 2 ? new Color(0.92f, 0.52f, 0.20f, 0.6f) : new Color(0.62f, 0.78f, 0.38f, 0.6f), "Throw");
    }
}
