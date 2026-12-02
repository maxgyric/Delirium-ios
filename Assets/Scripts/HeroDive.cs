// Diving (the "Spinning Diving" addon's, GtaDive.cs): Dive (its button above Drunk, C or Left Ctrl on a PC) throws
// him off his feet the way the stick points, or the way he runs (aiming: forward, back, left or right of where he
// aims, as the addon has it), with a jump's lift and at least a sprint's speed; in the air a second push up. He flies
// lying in the addon's pose; aiming, he rolls with your aim ("spinning": on his back looking ahead, on a side, on his
// belly) as you turn the camera (aiming or not). What he hits on the way (a wall, an edge he catches, a man, the
// ground too hard) is Delirium's: a ragdoll with his speed. A clean landing slides him to a stop on the floor; he lies
// there, rolling over with the camera as in the air, until you move, jump, sprint or press Get up (the same button),
// then gets up with GTA IV's get-up from where he lies (no ragdoll: the user saw the ragdoll's flop on every landing).
using UnityEngine;

public partial class Game
{
    bool heroDiving;
    int diveWay;          // 0 forward, 1 back, 2 left, 3 right (GtaAnim.DiveWays)
    float diveYaw, diveT, diveLandT = -1f, diveRoll;

    // (not "no GTA V start / stop / turn playing": running, one nearly always is, and Dive did nothing; it's cut short)
    bool CanDive() => GtaAnim.DiveOk && heroOn && hero != null && !hero.Killed && heroMode == 0 && !heroNoclip && !heroSwim
        && !climbing && !riding && !vrOn && !heroDiving;

    void DivePress()
    {
        if (diveDoll) { if (diveDollT > 0.4f) DiveDollGetUp(); return; } // (lying on Delirium: Get up)
        if (heroDiving && diveLandT >= 0f) { if (diveLandT > 0.3f) DiveGetUp(); return; } // (lying: Get up)
        if (!CanDive()) return;
        Vector3 stick = Quaternion.Euler(0f, hCamYaw, 0f) * new Vector3(hStick.x, 0f, hStick.y);
        Vector3 flat = new Vector3(heroVel.x, 0f, heroVel.z);
        Vector3 dir = stick.magnitude > 0.2f ? stick.normalized : flat.magnitude > 1f ? flat.normalized : Quaternion.Euler(0f, heroYaw, 0f) * Vector3.forward;
        float dirYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        // aiming he faces where he aims and dives any of four ways from it; else he dives the way he goes, face first
        float face = heroAim ? hCamYaw : dirYaw;
        float rel = Mathf.DeltaAngle(face, dirYaw);
        diveWay = Mathf.Abs(rel) <= 45f ? 0 : Mathf.Abs(rel) >= 135f ? 1 : rel > 0f ? 3 : 2;
        diveYaw = face;
        heroYaw = face;
        heroYawVel = 0f;
        float along = Vector3.Dot(flat, dir);
        heroVel = dir * Mathf.Max(along, 5f);
        heroVy = heroGround ? 4.2f : Mathf.Max(heroVy, 0f) + 1.9f; // (the addon: a jump plus 76 units/s; in the air the push alone)
        heroGround = false;
        heroDiving = true;
        diveT = 0f;
        diveArc = 0f;
        diveLandT = -1f;
        diveRoll = 0f;
        mel = null;
        act = null;
        hNextFade = 0.38f; // (into the dive's pose over the take-off, eased: it snapped in at 0.12 s)
        hFadeSmooth = true;
        heroJumped = true;
        hJumpReq = false;
        // a lying man's mover: low (no ceiling stops his flight that wouldn't stop him)
        var cc = HeroMover();
        cc.height = 0.6f;
        cc.center = new Vector3(0f, 0.3f + cc.skinWidth, 0f);
        Play(Sfx.Jump, heroPos, 0.9f);
    }

    void DiveEnd()
    {
        if (!heroDiving) return;
        heroDiving = false;
        diveLandT = -1f;
        if (heroCC != null)
        {
            heroCC.height = 1.7f;
            heroCC.center = new Vector3(0f, 0.85f + heroCC.skinWidth, 0f);
        }
    }

    // He hit something: Delirium has him, flying on as he was (the wall, the edge, the man do the rest).
    void DiveHit(string what, bool hard)
    {
        Debug.Log("[Hero] the dive hit " + what);
        DiveEnd();
        Knock(hard);
    }

    // Lying after the dive, he gets up: GTA IV's get-up (from his back or front) from the pose he lies in, as from a
    // ragdoll but without one (BeginRise; HeroUp puts him back on his clips at its end).
    void DiveGetUp()
    {
        DiveEnd();
        heroVel = Vector3.zero;
        heroVy = 0f;
        heroGround = true;
        HeroPose(); // (his bones as he lies, for the get-up to start from)
        BeginRise(hero);
    }

    // A wall really there (not the floor's edge the low mover brushed on landing): steep, at his body's height.
    bool DiveWallAhead(Vector3 dir, float reach)
    {
        if (dir.sqrMagnitude < 1e-4f) return false;
        return Physics.SphereCast(heroPos + Vector3.up * 0.35f, 0.18f, dir.normalized, out var h, reach, VrWorldMask(), QueryTriggerInteraction.Ignore)
            && h.normal.y < 0.5f && h.collider.attachedRigidbody == null;
    }

    // Each frame of a dive (from Walk): true while he dives.
    bool DiveWalk(float dt)
    {
        if (!heroDiving) return false;
        if (heroMode != 0 || hero == null) { DiveEnd(); return false; }
        diveT += dt;
        // his roll with where you look (the addon's omni_roll: eye yaw less the dive's, + looking left): the camera's,
        // aiming or not
        // (as the addon's poses have it: looking left he lies on his right side, chest to the left. The user saw it
        // turn the wrong ways, either sign: the pose lay across his way, the addon's model space turned from GMod's;
        // extra_onto turns it now)
        float roll = -Mathf.DeltaAngle(diveYaw, hCamYaw);
        diveRoll = Mathf.LerpAngle(diveRoll, roll, 1f - Mathf.Exp(-12f * dt));
        // into deep water: he swims (Water.cs)
        float lvl = WaterLevel(heroPos + Vector3.up * 0.3f, 1f, 30f);
        if (!float.IsNaN(lvl) && heroPos.y < lvl - 0.3f)
        {
            if (heroVy < -2f) FxSplash(new Vector3(heroPos.x, lvl, heroPos.z), -heroVy);
            DiveEnd();
            return false;
        }
        var cc = HeroMover();
        PlaceMover();
        Vector3 flat = new Vector3(heroVel.x, 0f, heroVel.z);
        if (diveLandT < 0f)
        {
            // flying
            heroVy -= 9.81f * dt;
            Vector3 v = flat + Vector3.up * heroVy;
            // his head reaches past his mover (the pose lies along the dive): a wall ahead of it stops him
            Vector3 ahead = flat.sqrMagnitude > 0.01f ? flat.normalized : Quaternion.Euler(0f, diveYaw, 0f) * Vector3.forward;
            // (0.2 m sooner than his head would touch, and a frame's flight more: else a jerk as the ragdoll met the wall)
        // (low over the ground too: a dive along the floor into a wall, or onto a box with a wall behind it, is a hit)
        if (diveT > 0.05f && flat.magnitude > 0.8f && DiveWallAhead(ahead, flat.magnitude * dt * 2f + 0.75f))
            {
                DiveHit("a wall", false);
                return true;
            }
            // a man in his way: he's a ragdoll a little before reaching him, and it's his body that hits the man (they
            // share Delirium's world: they push each other), not a blow (it threw the man far off)
            foreach (var m in men)
            {
                if (m == hero || m?.Body?.Hips == null || m.Killed) continue;
                // his body's line (hips to head, along the dive) against the man's middle, 0.2 m and a frame's flight
                // before they'd touch (a ragdoll made inside him went through him)
                Vector3 from = heroPos + Vector3.up * 0.3f, mid = m.Body.Hips.position + Vector3.up * 0.25f;
                float along = Mathf.Clamp(Vector3.Dot(mid - from, ahead), 0f, 0.8f);
                Vector3 to = mid - (from + ahead * along);
                to.y *= 0.6f;
                if (to.magnitude < 0.35f + 0.2f + flat.magnitude * dt * 2f)
                {
                    // a hostile man on his clips isn't a ragdoll yet: made one, barely pushed, for the body to meet
                    if (m.BotOf != null && m.BotOf.Mode == 0 && nm.Ragdoll(m.Body.transform, ahead * flat.magnitude * 8f))
                    {
                        Outfit(m);
                        m.BotOf.Mode = 1;
                    }
                    // and a light shove from the hit (his ragdoll meets the man's only in the world they share)
                    else nm.MeleeHit(m.Body.transform, mid, ahead * flat.magnitude * 10f, heroPos + Vector3.up * 0.3f);
                    DiveHit(m.Body.name, false);
                    return true;
                }
            }
            // a foot, a hand, his head or a knee in something (a bench he flies over, the floor he skims): his body's
            if (diveT > 0.2f && DiveTouching() && DiveDoll("a part of him touched something")) return true;
            var flags = cc.Move(v * dt);
            heroPos = cc.transform.position;
            bool down = (flags & CollisionFlags.Below) != 0 && heroVy < 0f && diveT > 0.1f;
            // (touching down, the low mover brushes the floor's edges: a landing, not a hit)
            if (!down && diveT > 0.05f)
            {
                if ((flags & CollisionFlags.Sides) != 0 && DiveWallAhead(ahead, 0.45f)) { if (!DiveDoll("an edge")) DiveHit("an edge", false); return true; }
                if ((flags & CollisionFlags.Above) != 0 && heroVy > 0f && Physics.Raycast(heroPos + Vector3.up * 0.3f, Vector3.up, 0.6f, VrWorldMask(), QueryTriggerInteraction.Ignore))
                {
                    DiveHit("something over him", false);
                    return true;
                }
            }
            if (down)
            {
                if (heroVy < -8f) { DiveHit("the ground, hard", true); return true; } // (a long fall: Delirium's high fall)
                // landing: his body on the floor, sliding, tipping off what he lands on (Delirium, the pose held)
                Play(Sfx.Land, heroPos, 1f);
                if (DiveDoll("landed")) return true;
                diveLandT = 0f;
                heroVy = 0f;
                Play(Sfx.Land, heroPos, 1f);
            }
        }
        else
        {
            // down: sliding to a stop on the floor, then lying there till you move
            diveLandT += dt;
            flat = Vector3.MoveTowards(flat, Vector3.zero, 7f * dt);
            heroVel = flat;
            var flags = cc.Move(flat * dt + Vector3.down * 0.06f);
            heroPos = cc.transform.position;
            // sliding into a wall (or a box's side) at his body's height: a hit, as in the air
            if (flat.magnitude > 0.8f && DiveWallAhead(flat, flat.magnitude * dt * 2f + 0.75f)) { DiveHit("a wall, sliding", false); return true; }
            if ((flags & CollisionFlags.Below) == 0) { diveLandT = -1f; heroVy = 0f; } // (slid off an edge: falling again)
            // lying there, rolling with the camera, till he moves, jumps, sprints or Get up (the button: DivePress)
            bool wants = hStick.magnitude > 0.3f || hJumpReq || heroSprint;
            if (diveLandT > 0.5f && wants && flat.magnitude < 1.5f)
            {
                hJumpReq = false;
                DiveGetUp();
                return true;
            }
        }
        heroGround = false;
        heroAir = 0f;
        heroFallFrom = heroPos.y;
        heroIntent = heroVelSlid = heroVel;
        return true;
    }

    // His pose while he dives: the way he dives, rolled with your aim (two of the addon's poses blended).
    GtaAnim.Clip DiveClip(out float rate, out GtaAnim.Clip b, out float w)
    {
        var gun = kGuns[weapon % kGuns.Length];
        int p = !gun.Fists && !gun.Long ? 1 : 0;
        int baseI = diveWay * 4;
        // the camera straight ahead: on his belly, face down (the user: not on his back); turned 90: on his side, 180:
        // on his back (the addon's middle)
        float r = diveRoll, a = 180f - Mathf.Abs(r);
        int side = r > 0f ? 2 : 1; // looking left: on his right side (his chest to the left); right: on his left
        GtaAnim.Clip c;
        if (a <= 90f) { c = GtaAnim.Dive[p, baseI]; b = GtaAnim.Dive[p, baseI + side]; w = a / 90f; }
        else { c = GtaAnim.Dive[p, baseI + side]; b = GtaAnim.Dive[p, baseI + 3]; w = (a - 90f) / 90f; }
        if (b == null || !b.Ok) { b = null; w = 0f; }
        if (c == null || !c.Ok) c = GtaAnim.Dive[0, 0];
        rate = 0f;
        return c;
    }

    Vector2 BtnDive(float w, float h) => new Vector2(w - 75f, h - 300f); // (above Drunk: out of the thumbs' way)
    const float kDiveR = 30f;
}

// The dive on Delirium (the user: "procedural": his chest over a bench with his legs on the floor tips him off it, an
// arm over an edge hangs): once his body touches anything (he lands, a foot or a hand catches a box or the floor, he
// slides into a wall) NM has him, his muscles holding the addon's pose (TaskNMPose, the pose fed every frame as the
// camera rolls him) and gravity, friction and what he lies on doing the rest. He rolls with the camera (a spin about
// his length, helped toward where the camera says); a hard hit (his speed gone at once: a wall, a man) lets the pose
// go to his own reactions; he lies there till you move, jump, sprint or press Get up: GTA IV's get-up from the ragdoll.
public partial class Game
{
    bool diveDoll;
    float diveDollT;
    Vector3 diveDollPrevChest;
    GtaAnim.Frame[] dA, dB;
    readonly System.Collections.Generic.List<(float t, Vector3 v)> diveDollVels = new System.Collections.Generic.List<(float, Vector3)>();
    static readonly string[] kDiveTouch = { "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLeg", "RightLeg" };

    // A part of his drawn body (head, hands, feet, knees) in the level: what the low mover can't feel
    bool DiveTouching()
    {
        var body = hero.Body;
        foreach (var n in kDiveTouch)
        {
            var t = body.Bone(n);
            if (t == null) continue;
            foreach (var c in Physics.OverlapSphere(t.position, 0.08f, VrWorldMask(), QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(body.transform) || (heroCC != null && c.transform.IsChildOf(heroCC.transform))) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                return true;
            }
        }
        return false;
    }

    // Into NM holding the pose; false when Delirium wouldn't take him (the old way then).
    bool DiveDoll(string why)
    {
        if (heroMode != 0 || hero == null) return false;
        var owner = hero.Body.transform;
        DiveEnd();
        act = null;
        ClimbStop();
        if (!HeroRagdoll()) return false;
        heroMode = 1;
        heroAim = false;
        heroKnocked = 0f;
        diveDoll = true;
        diveDollT = 0f;
        diveDollVels.Clear();
        diveDollPrevChest = Vector3.zero;
        DiveDollFeed();
        nm.Pose(owner);
        Debug.Log("[Hero] the dive on Delirium: " + why);
        return true;
    }

    // The addon's pose (rolled as the camera has it) on his bones for NM to aim his muscles at (Feed reads them in
    // the bridge's LateUpdate; NM's pose is drawn over them after)
    void DiveDollFeed()
    {
        int n = Mannequin.BoneCount;
        if (dA == null) { dA = new GtaAnim.Frame[n]; dB = new GtaAnim.Frame[n]; }
        var c = DiveClip(out _, out var b, out float w);
        if (c == null || !GtaAnim.Pose(c, 0f, dA)) return;
        if (b != null && w > 0f && GtaAnim.Pose(b, 0f, dB)) GtaAnim.Blend(dA, dB, w);
        var body = hero.Body;
        Vector3 was = body.Hips.position;
        body.Apply(dA, was, diveYaw);
        body.Hips.position = was;
    }

    void DiveDollStop()
    {
        diveDoll = false;
        diveDollVels.Clear();
    }

    // Each frame he's on Delirium in the dive (HeroUpdate): true while it lasts.
    bool DiveDollUpdate(Delirium.Ragdoll.DeliriumRagdolls.DollState st, float dt)
    {
        if (!diveDoll) return false;
        var owner = hero.Body.transform;
        if (hero.Killed || st.Dead || st.InWater || hero.HighFalling) { DiveDollStop(); return false; }
        diveDollT += dt;
        heroPos = Feet(hero);
        // a hard hit: his speed along the ground gone within a tenth of a second (a wall, a man): his own reactions
        Vector3 flat = new Vector3(st.Velocity.x, 0f, st.Velocity.z);
        diveDollVels.Add((Time.time, flat));
        while (diveDollVels.Count > 2 && Time.time - diveDollVels[1].t >= 0.1f) diveDollVels.RemoveAt(0);
        var old = diveDollVels[0].v;
        if (diveDollT > 0.05f && old.magnitude - flat.magnitude > 3f && (old - flat).magnitude > 3f)
        {
            Debug.Log($"[Hero] the dive hit something hard ({old.magnitude:F1} to {flat.magnitude:F1} m/s)");
            DiveDollStop();
            nm.Balance(owner);
            Play(Sfx.Land, heroPos, 1f);
            return false;
        }
        // his roll: the camera's, as in the air
        float roll = -Mathf.DeltaAngle(diveYaw, hCamYaw);
        diveRoll = Mathf.LerpAngle(diveRoll, roll, 1f - Mathf.Exp(-8f * dt));
        DiveDollRoll(dt);
        DiveDollFeed();
        // lying: up when you move, jump, sprint (or Get up: DivePress)
        bool wants = hStick.magnitude > 0.3f || hJumpReq || heroSprint;
        if (diveDollT > 0.6f && wants && st.Velocity.magnitude < 1.5f) { hJumpReq = false; DiveDollGetUp(); }
        return true;
    }

    void DiveDollGetUp()
    {
        DiveDollStop();
        BeginRise(hero); // (lets the ragdoll go: GTA IV's get-up from how he lies)
    }

    // Turning him about his length toward the camera's roll: belly down looking ahead, chest to where you look as
    // you turn (as in the air). From the bones NM drew last frame (before the pose is fed over them).
    void DiveDollRoll(float dt)
    {
        var body = hero.Body;
        Transform head = body.Bone("Head"), hips = body.Hips, l = body.Bone("LeftUpLeg"), r = body.Bone("RightUpLeg");
        if (head == null || hips == null || l == null || r == null || dt <= 0f) return;
        Vector3 axis = head.position - hips.position, right = r.position - l.position;
        if (axis.magnitude < 0.1f || right.magnitude < 0.05f) return;
        axis.Normalize();
        Vector3 chest = Vector3.Cross(right, axis).normalized;
        chest = Vector3.ProjectOnPlane(chest, axis).normalized;
        // the chest's way for the roll: down (belly) turned toward his left by the roll
        Vector3 fwd = Vector3.ProjectOnPlane(axis, Vector3.up);
        if (fwd.magnitude < 0.2f) { diveDollPrevChest = chest; return; } // (head up or down: no length to roll about)
        fwd.Normalize();
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, axis).normalized;
        Vector3 left = Vector3.ProjectOnPlane(Vector3.Cross(fwd, Vector3.up), axis).normalized;
        float th = diveRoll * Mathf.Deg2Rad;
        Vector3 want = (down * Mathf.Cos(th) + left * Mathf.Sin(th)).normalized;
        float err = Vector3.SignedAngle(chest, want, axis);
        float rate = diveDollPrevChest == Vector3.zero ? 0f : Vector3.SignedAngle(diveDollPrevChest, chest, axis) * Mathf.Deg2Rad / dt;
        diveDollPrevChest = chest;
        float target = Mathf.Clamp(err * 0.06f, -4f, 4f); // rad/s (90 degrees off: about 4)
        if (Mathf.Abs(err) < 12f) target = 0f;
        float dw = Mathf.Clamp(target - rate, -0.6f, 0.6f); // a little each frame
        if (Mathf.Abs(err) < 12f && Mathf.Abs(rate) < 0.5f) return;
        nm.Spin(hero.Body.transform, axis * dw);
    }
}

public partial class Game
{
    float diveArc;

    // The addon has only still poses (one a way, rolled: nothing for the take-off or the flight; in GMod too): his
    // body follows his flight's arc instead, the leading end up as he rises and down as he comes down (a throw, not
    // a plank), about his pelvis. Pose frames are in the library's model space, facing +X, Y up.
    void DiveArc(GtaAnim.Frame[] pose)
    {
        Vector3 flat = new Vector3(heroVel.x, 0f, heroVel.z);
        float want = flat.magnitude < 0.5f ? 0f : Mathf.Clamp(Mathf.Atan2(heroVy, flat.magnitude) * Mathf.Rad2Deg * 0.6f, -35f, 30f);
        diveArc = Mathf.Lerp(diveArc, want * Mathf.Clamp01(diveT / 0.35f), 1f - Mathf.Exp(-10f * Time.deltaTime));
        if (Mathf.Abs(diveArc) < 0.5f || flat.magnitude < 0.5f) return;
        // the way he flies in the library's space (Apply turns the library by yaw - 90 about Y)
        Vector3 travel = Quaternion.Inverse(Quaternion.Euler(0f, heroYaw - 90f, 0f)) * flat.normalized;
        Vector3 axis = Vector3.Cross(travel, Vector3.up);
        if (axis.sqrMagnitude < 1e-4f) return;
        var q = Quaternion.AngleAxis(diveArc, axis.normalized);
        for (int i = 0; i < pose.Length; i++) pose[i].R = q * pose[i].R;
    }
}
