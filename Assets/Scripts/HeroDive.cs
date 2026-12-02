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
    // the roll the camera asks for, unwound: turned round and round one way he rolls over and over (the user: not
    // back the way he came once the camera passed behind him); the camera's yaw last frame
    float diveRollWant, diveCamYaw;

    void DiveRollFromCamera(float dt, float rate)
    {
        diveRollWant -= Mathf.DeltaAngle(diveCamYaw, hCamYaw);
        diveCamYaw = hCamYaw;
        diveRoll = Mathf.Lerp(diveRoll, diveRollWant, 1f - Mathf.Exp(-rate * dt));
        // (both kept near each other, far from huge numbers)
        if (Mathf.Abs(diveRoll) > 3600f) { float k = Mathf.Round(diveRoll / 360f) * 360f; diveRoll -= k; diveRollWant -= k; diveBodyRoll -= k; }
    }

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
        // (Max Payne 3's shootdodge) he faces where you look and dives the stick's way: ahead face first, back on his
        // back, to the side across his flight; the gun on where you look all the way
        float face = hCamYaw;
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
        diveRoll = diveRollWant = 0f;
        diveCamYaw = hCamYaw;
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
        DiveRollFromCamera(dt, 12f);
        DiveFire();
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
            // a moment into the flight (off the ground): Delirium's, the pose driving him
            if (diveT > 0.12f && DiveDoll("in the air")) return true;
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
        // (the rifle's poses whatever he holds: the arms out ahead, as the user saw the addon in GMod; its pistol
        // poses keep the hands at the belly, GMod's aim layers putting them out)
        int p = 0;
        int baseI = diveWay * 4;
        // the camera straight ahead: on his belly, face down (the user: not on his back); turned 90: on his side, 180:
        // on his back (the addon's middle)
        float r = Mathf.DeltaAngle(0f, diveRoll), a = 180f - Mathf.Abs(r);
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

// The dive on Delirium, physics-driven (the user: "the animation in the ragdoll, still looking like the animation,
// meeting the floor by physics; a hit: our usual physics"): a moment into the flight NM has him, his joints held
// stiff (nm_agent_hold, a floor under whatever the behaviours set) and aimed at the addon's pose fed every frame
// (nm_agent_follow, after the behaviours), the take-off's pose fading into it, rolled with the camera, his body
// following its arc. His whole body is turned toward the pose's own turn (a spin about his centre of mass each frame,
// by the gap, less what he already turns): in the air all of it, lying only about his length (the camera's roll),
// the ground having the rest. Touching down his joints soften (an arm over an edge hangs, a leg off a bench drops,
// his chest over it with his legs on the floor tips him off). A hard hit (his speed along the ground gone at once: a
// wall, a man) lets go: his own reactions (Balance). He lies till you move, jump, sprint or press Get up: GTA IV's
// get-up from the ragdoll.
public partial class Game
{
    bool diveDoll, diveDollLying, diveDollPrevSet;
    float diveDollT, diveDollAirT, diveArc;
    Quaternion diveDollPrevHips;
    GtaAnim.Frame[] dA, dB, dC, dS;
    readonly System.Collections.Generic.List<(float t, Vector3 v)> diveDollVels = new System.Collections.Generic.List<(float, Vector3)>();
    static readonly string[] kDiveTouch = { "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLeg", "RightLeg" };
    // his joints' floor flying and lying, and how much of gravity they hold off (the user: plainly the animation, flying
    // and lying both; lying a little give: an arm over an edge hangs some)
    const float kDiveFlyStiff = 15f, kDiveLieStiff = 12f, kDiveFlyGrav = 1f, kDiveLieGrav = 0.6f;
    Vector3 diveDollSpin;   // his turn as his hips have it, smoothed (the steering's own measure: raw, it shook him)
    float diveDollFallV;    // his speed down before touching (a landing from high lets the pose go)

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

    // Into NM, the pose driving him; false when Delirium wouldn't take him (the animated dive goes on then).
    bool DiveDoll(string why)
    {
        if (heroMode != 0 || hero == null) return false;
        var owner = hero.Body.transform;
        int n = Mannequin.BoneCount;
        if (dA == null) { dA = new GtaAnim.Frame[n]; dB = new GtaAnim.Frame[n]; dC = new GtaAnim.Frame[n]; dS = new GtaAnim.Frame[n]; }
        // the pose drawn last (the take-off's, part faded into the dive): the fade goes on from it
        if (fA != null) System.Array.Copy(fA, dS, Mathf.Min(n, fA.Length));
        else dS = null;
        DiveEnd();
        act = null;
        ClimbStop();
        if (!HeroRagdoll()) { if (dS == null) dS = new GtaAnim.Frame[n]; return false; }
        if (dS == null) dS = new GtaAnim.Frame[n];
        heroMode = 1;
        heroAim = false;
        heroKnocked = 0f;
        diveDoll = true;
        diveDollLying = false;
        diveDollPrevSet = false;
        diveDollPrevChest = Vector3.zero;
        diveDollRollRate = 0f;
        diveDollT = diveDollAirT = 0f;
        diveDollVels.Clear();
        nm.React(owner, "stopAllBehaviours");
        nm.HoldJoints(owner, "fb", kDiveFlyStiff, 1f, kDiveFlyGrav);
        diveDollSpin = Vector3.zero;
        diveDollFallV = 0f;
        nm.FollowPose(owner, "fb", 1f);
        DiveDollFeed(nm.State(owner), 0f);
        Debug.Log("[Hero] the dive on Delirium: " + why);
        return true;
    }

    // The pose he's driven to (the addon's, rolled as the camera has it, turned along his arc, faded in from the
    // take-off's) onto his bones for the bridge's Feed (NM's pose is drawn over them after); his body turned toward it.
    void DiveDollFeed(Delirium.Ragdoll.DeliriumRagdolls.DollState st, float dt)
    {
        var c = DiveClip(out _, out var b, out float w);
        if (c == null || !GtaAnim.Pose(c, 0f, dA)) return;
        if (b != null && w > 0f && GtaAnim.Pose(b, 0f, dB)) GtaAnim.Blend(dA, dB, w);
        Vector3 v = st.Velocity, flat = new Vector3(v.x, 0f, v.z);
        if (!diveDollLying) DiveArc(dA, flat, v.y, dt > 0f ? dt : Time.deltaTime);
        float s = Mathf.Clamp01((diveDollT + 0.05f) / 0.3f);
        s = s * s * (3f - 2f * s);
        System.Array.Copy(dS, dC, dC.Length);
        GtaAnim.Blend(dC, dA, s);
        var body = hero.Body;
        Quaternion now = body.Hips.rotation; // NM's, drawn last frame
        Vector3 was = body.Hips.position;
        body.Apply(dC, was, heroYaw);
        body.Hips.position = was;
        DiveAimArms();
        if (dt > 0f) DiveDollSteer(now, body.Hips.rotation, dt);
    }

    // His whole body turned toward the pose's turn: a spin about his centre of mass (Spin), by the gap, less the turn
    // he has (from his hips last frame); lying, only about his length (his roll; the floor has the rest).
    void DiveDollSteer(Quaternion now, Quaternion want, float dt)
    {
        Vector3 has = Vector3.zero;
        if (diveDollPrevSet)
        {
            var turned = now * Quaternion.Inverse(diveDollPrevHips);
            turned.ToAngleAxis(out float a, out Vector3 ax);
            if (a > 180f) a -= 360f;
            if (!float.IsNaN(ax.x) && !float.IsInfinity(ax.x)) has = ax * (a * Mathf.Deg2Rad / dt);
        }
        diveDollPrevHips = now;
        diveDollPrevSet = true;
        var off = want * Quaternion.Inverse(now);
        off.ToAngleAxis(out float e, out Vector3 eax);
        if (e > 180f) e -= 360f;
        Vector3 gap = float.IsNaN(eax.x) || float.IsInfinity(eax.x) ? Vector3.zero : eax * (e * Mathf.Deg2Rad);
        // (smoothed, a part of the gap a frame: all at once each frame it shook him)
        diveDollSpin = Vector3.Lerp(diveDollSpin, has, 0.3f);
        if (gap.magnitude < 5f * Mathf.Deg2Rad) gap = Vector3.zero;
        Vector3 aim = Vector3.ClampMagnitude(gap * 5f, 5f); // rad/s: 90 degrees off, turning at about 5
        Vector3 dw = (aim - diveDollSpin) * 0.35f;
        if (diveDollLying) { DiveDollRoll(dt); return; }
        dw = Vector3.ClampMagnitude(dw, 0.6f); // a little each frame
        if (dw.sqrMagnitude > 1e-4f) nm.Spin(hero.Body.transform, dw);
    }

    // Lying: turned about his own length (where his head is from his hips, not the dive's) so his chest goes where
    // the camera's roll says: belly down looking along him, his chest toward where you look as you turn the camera,
    // on his back looking back at him. From his chest's way (his hips' left-right line across his length) as NM drew
    // him; spun by the gap (much harder than flying: the floor holds him), less the roll he has (smoothed).
    float diveDollRollRate, diveBodyRoll;
    Vector3 diveDollPrevChest;

    void DiveDollRoll(float dt)
    {
        var body = hero.Body;
        Transform head = body.Bone("Head"), hips = body.Hips, l = body.Bone("LeftUpLeg"), r = body.Bone("RightUpLeg");
        if (head == null || hips == null || l == null || r == null) return;
        Vector3 len = head.position - hips.position, right = r.position - l.position;
        if (len.magnitude < 0.1f || right.magnitude < 0.05f) return;
        len.Normalize();
        Vector3 fwd = Vector3.ProjectOnPlane(len, Vector3.up);
        if (fwd.magnitude < 0.3f) { diveDollPrevChest = Vector3.zero; return; } // (head up or down: no length to roll about)
        fwd.Normalize();
        // his heading is his body's now (slid, turned): the camera's roll is taken from it, the pose fed along it
        if (diveWay == 0) heroYaw = diveYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
        Vector3 chest = Vector3.ProjectOnPlane(Vector3.Cross(right, len), len).normalized;
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, len).normalized;
        // his roll (degrees; + his chest toward his left, as the camera's), unwound: counted on from the last frame's
        if (diveDollPrevChest == Vector3.zero)
        {
            float now = -Vector3.SignedAngle(down, chest, len);
            diveBodyRoll = diveRoll + Mathf.DeltaAngle(diveRoll, now);
            diveDollRollRate = 0f;
        }
        else
        {
            float turned = -Vector3.SignedAngle(diveDollPrevChest, chest, len);
            diveBodyRoll += turned;
            diveDollRollRate = Mathf.Lerp(diveDollRollRate, turned * Mathf.Deg2Rad / Mathf.Max(dt, 1e-3f), 0.4f);
        }
        diveDollPrevChest = chest;
        float err = Mathf.Clamp(diveRoll - diveBodyRoll, -150f, 150f) * Mathf.Deg2Rad;
        if (Mathf.Abs(err) < 10f * Mathf.Deg2Rad && Mathf.Abs(diveDollRollRate) < 0.4f) return;
        float aim = Mathf.Clamp(err * 6f, -7f, 7f); // rad/s: 90 degrees off, rolling at about 7
        float dw = Mathf.Clamp((aim - diveDollRollRate) * 0.5f, -1.2f, 1.2f);
        nm.Spin(body.transform, len * -dw); // (a + roll is a turn the other way about his length)
    }

    // Lets the pose go (his own physics from here).
    void DiveDollStop()
    {
        if (diveDoll && hero != null)
        {
            var owner = hero.Body.transform;
            if (nm.State(owner).Ragdolled)
            {
                nm.FollowPose(owner, "fb", 0f);
                nm.HoldJoints(owner, "fb", 0f);
            }
        }
        diveDoll = false;
        diveDollVels.Clear();
    }

    // Each frame he's on Delirium in the dive (HeroUpdate): true while it lasts.
    bool DiveDollUpdate(Delirium.Ragdoll.DeliriumRagdolls.DollState st, float dt)
    {
        if (!diveDoll) return false;
        var owner = hero.Body.transform;
        if (hero.Killed || st.Dead || st.InWater || hero.HighFalling)
        {
            Debug.Log("[Hero] the dive let go: " + (hero.Killed || st.Dead ? "dead" : st.InWater ? "water" : "a high fall"));
            DiveDollStop();
            return false;
        }
        diveDollT += dt;
        heroPos = Feet(hero);
        Vector3 flat = new Vector3(st.Velocity.x, 0f, st.Velocity.z);
        // a hard hit: his speed along the ground gone within a tenth of a second (a wall, a man): his own reactions
        diveDollVels.Add((Time.time, flat));
        while (diveDollVels.Count > 2 && Time.time - diveDollVels[1].t >= 0.1f) diveDollVels.RemoveAt(0);
        var old = diveDollVels[0].v;
        if (diveDollT > 0.05f && old.magnitude > 4.5f && old.magnitude - flat.magnitude > 4.5f && (old - flat).magnitude > 4.5f)
        {
            Debug.Log($"[Hero] the dive hit something hard ({old.magnitude:F1} to {flat.magnitude:F1} m/s)");
            DiveDollStop();
            nm.Balance(owner);
            Play(Sfx.Land, heroPos, 1f);
            return false;
        }
        // a hostile on his clips in the way: a ragdoll (barely pushed) for his body to meet (the box he is till then
        // only stops him)
        if (flat.magnitude > 1.5f)
            foreach (var bt in bots)
            {
                var m = bt.M;
                if (m?.Body?.Hips == null || bt.Mode != 0 || m.Killed || m.Rising) continue;
                Vector3 to = m.Body.Hips.position - st.Centre;
                to.y *= 0.5f;
                if (to.magnitude < 0.6f && Vector3.Dot(to, flat) > 0f && nm.Ragdoll(m.Body.transform, flat * 8f))
                {
                    Outfit(m);
                    bt.Mode = 1;
                }
            }
        // lying (touching something, slow, a moment) or flying: his joints give lying, hold flying
        bool touching = false;
        if (st.Contacts != null) foreach (int k in st.Contacts) if (k != 0) { touching = true; break; }
        diveDollAirT = touching ? 0f : diveDollAirT + dt;
        if (!touching) diveDollFallV = Mathf.Min(st.Velocity.y, 0f);
        bool lying = diveDollLying ? diveDollAirT < 0.25f : touching && diveDollT > 0.15f;
        if (lying != diveDollLying)
        {
            // down from high (over about 3.5 m: 8.5 m/s): the pose goes, his own physics
            if (lying && diveDollFallV < -8.5f)
            {
                Debug.Log($"[Hero] the dive came down from high ({-diveDollFallV:F1} m/s)");
                DiveDollStop();
                nm.Balance(owner);
                Play(Sfx.Land, heroPos, 1f);
                return false;
            }
            diveDollLying = lying;
            nm.HoldJoints(owner, "fb", lying ? kDiveLieStiff : kDiveFlyStiff, 1f, lying ? kDiveLieGrav : kDiveFlyGrav);
            if (lying) Play(Sfx.Land, heroPos, 0.8f);
        }
        // his roll: the camera's, as in the air
        DiveRollFromCamera(dt, 8f);
        DiveDollFeed(st, dt);
        DiveFire();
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

    // The addon has only still poses (one a way, rolled: nothing for the take-off or the flight; in GMod too): his
    // body follows his flight's arc instead, the leading end up as he rises and down as he comes down (a throw, not
    // a plank), about his pelvis. Pose frames are in the library's model space, facing +X, Y up.
    void DiveArc(GtaAnim.Frame[] pose, Vector3 flat, float vy, float dt)
    {
        float t = diveDoll ? 1f : Mathf.Clamp01(diveT / 0.35f);
        float want = flat.magnitude < 0.5f ? 0f : Mathf.Clamp(Mathf.Atan2(vy, flat.magnitude) * Mathf.Rad2Deg * 0.6f, -35f, 30f);
        diveArc = Mathf.Lerp(diveArc, want * t, 1f - Mathf.Exp(-10f * dt));
        if (Mathf.Abs(diveArc) < 0.5f || flat.magnitude < 0.5f) return;
        // the way he flies in the library's space (Apply turns the library by yaw - 90 about Y)
        Vector3 travel = Quaternion.Inverse(Quaternion.Euler(0f, heroYaw - 90f, 0f)) * flat.normalized;
        Vector3 axis = Vector3.Cross(travel, Vector3.up);
        if (axis.sqrMagnitude < 1e-4f) return;
        var q = Quaternion.AngleAxis(diveArc, axis.normalized);
        for (int i = 0; i < pose.Length; i++) pose[i].R = q * pose[i].R;
    }
}

// Max Payne 3's shootdodge, as near as this goes: time slows while he flies (back to the game's speed lying or hit),
// his gun on where you look the whole dive (both arms turned at it, flying and lying; the fire button up and the
// crosshair on), firing any time.
public partial class Game
{
    float diveSlow = 1f;
    const float kDiveSlow = 0.35f;

    bool DiveFlying => (heroDiving && diveLandT < 0f) || (diveDoll && !diveDollLying);
    bool DiveArmed => (heroDiving || diveDoll) && !kGuns[weapon % kGuns.Length].Fists;

    // Each frame (Game.Update): the slow motion eased in and out (in real time); the game's own speed under it.
    void DiveTime()
    {
        float want = DiveFlying && hero != null && !hero.Killed ? kDiveSlow : 1f;
        if (want >= 1f && diveSlow >= 1f) return;
        float k = 1f - Mathf.Exp(-(want < diveSlow ? 9f : 4f) * Time.unscaledDeltaTime);
        diveSlow = Mathf.Lerp(diveSlow, want, k);
        if (Mathf.Abs(diveSlow - want) < 0.01f) diveSlow = want;
        Time.timeScale = paused ? 0f : speed * diveSlow;
    }

    void DiveFire()
    {
        if (!DiveArmed) return;
        bool firing = hFireId != kNone || Input.GetKey(KeyCode.F); // (the mouse is hFireId: kMouse)
        if (firing && Time.time >= heroNextFire) Fire();
    }

    // His arms turned so his hands point where you look (the gun's way): each upper arm by the turn from its hand's
    // way to the aim's, all of it within 100 degrees of where the pose has them, none past 150 (through his body)
    void DiveAimArms()
    {
        if (!DiveArmed || cam == null) return;
        var body = hero.Body;
        Vector3 target = cam.transform.position + cam.transform.forward * 25f;
        foreach (var side in new[] { "Right", "Left" })
        {
            Transform up = body.Bone(side + "Arm"), hand = body.Bone(side + "Hand");
            if (up == null || hand == null) continue;
            Vector3 from = hand.position - up.position, to = target - up.position;
            if (from.sqrMagnitude < 1e-4f || to.sqrMagnitude < 1e-4f) continue;
            float angle = Vector3.Angle(from, to);
            float w = 1f - Mathf.InverseLerp(100f, 150f, angle);
            if (w <= 0f) continue;
            up.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), w) * up.rotation;
        }
    }
}
