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
            var flags = cc.Move(v * dt);
            heroPos = cc.transform.position;
            bool down = (flags & CollisionFlags.Below) != 0 && heroVy < 0f && diveT > 0.1f;
            // (touching down, the low mover brushes the floor's edges: a landing, not a hit)
            if (!down && diveT > 0.05f)
            {
                if ((flags & CollisionFlags.Sides) != 0 && DiveWallAhead(ahead, 0.45f)) { DiveHit("an edge", false); return true; }
                if ((flags & CollisionFlags.Above) != 0 && heroVy > 0f && Physics.Raycast(heroPos + Vector3.up * 0.3f, Vector3.up, 0.6f, VrWorldMask(), QueryTriggerInteraction.Ignore))
                {
                    DiveHit("something over him", false);
                    return true;
                }
            }
            if (down)
            {
                if (heroVy < -8f) { DiveHit("the ground, hard", true); return true; } // (a long fall: Delirium's high fall)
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
