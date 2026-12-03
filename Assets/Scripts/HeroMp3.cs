// The dive Max Payne 3's way, with its own clips (GtaMp3.cs, from your copy of the game): Dive throws him the
// stick's way from where you look (ahead, back, left, right, back-left, back-right: its six launches, each
// aimed up or down as the camera is), the clip carrying him over the ground (its mover) and flying him (the
// pose: his height is the clip's, the mover stays on the floor, falls off an edge with gravity). The launch
// ends with him down: the prone poses then, where the clip left him (on his back, belly or a side), aiming where
// you look all round: the poses lie the way you aim in them, so the one whose head is where his is gets blended
// in, his body kept where it lies; looking past what a side's poses reach he rolls over (onto his back, whose
// poses go all round). Get up (the button, the stick, Jump or Sprint): the get-up whose start lies most like him,
// aimed nearest where you look. Hits on the way (a wall, a man, a long fall) are Delirium's (HeroDive.cs). Fire any
// time.
using UnityEngine;

public partial class Game
{
    bool mp3Dive;
    int mp3Phase;      // 0 launching (flying), 1 down (prone), 2 getting up
    int mp3Way, mp3Gun, mp3Set;
    float mp3T, mp3Yaw, mp3Head, mp3DrawYaw, mp3GetupYaw, mp3PrevPhase;
    GtaAnim.Mp3Prone mp3Getup;
    GtaAnim.Clip mp3Clip;
    // a pose faded from (the run's at the launch, the flight's at the landing, a side's when he rolls over) and the
    // one faded out of after the get-up: frames, the yaw they were drawn at, time and length
    GtaAnim.Frame[] mp3From, mp3Last, mp3Scratch, mp3S2;
    float mp3FromYaw, mp3FromT, mp3FromLen, mp3OutT = 1f, mp3OutLen = 0.3f, mp3LastYaw;

    GtaAnim.Mp3Gun Mp3GunSet => GtaAnim.Mp3[mp3Gun];

    void Mp3Buffers()
    {
        int n = Mannequin.BoneCount;
        if (mp3From == null) { mp3From = new GtaAnim.Frame[n]; mp3Last = new GtaAnim.Frame[n]; mp3Scratch = new GtaAnim.Frame[n]; mp3S2 = new GtaAnim.Frame[n]; }
    }

    // (main thread, each frame) the poses' shapes worked out once they're in
    void Mp3Ready()
    {
        if (!GtaAnim.Mp3Ok || GtaAnim.Mp3Ready || GtaAnim.State != 2) return;
        Mp3Buffers();
        GtaAnim.Mp3Analyze(mp3Scratch);
    }

    void Mp3Snapshot(float len)
    {
        Mp3Buffers();
        if (fA != null) System.Array.Copy(fA, mp3From, Mathf.Min(fA.Length, mp3From.Length));
        mp3FromYaw = mp3Phase < 0 ? heroYaw : mp3DrawYaw;
        mp3FromT = 0f;
        mp3FromLen = len;
    }

    void Mp3DivePress()
    {
        Vector3 stick = new Vector3(hStick.x, 0f, hStick.y);
        float rel = stick.magnitude > 0.2f ? Mathf.Atan2(stick.x, stick.z) * Mathf.Rad2Deg : 0f; // (+ right of where you look)
        float a = Mathf.Abs(rel);
        mp3Way = a <= 45f ? 0 : a <= 112f ? (rel > 0f ? 3 : 2) : a < 157f ? (rel > 0f ? 5 : 4) : 1;
        mp3Gun = kGuns[weapon % kGuns.Length].Long ? 1 : 0;
        Mp3Buffers();
        System.Array.Copy(fA, mp3From, Mathf.Min(fA.Length, mp3From.Length));
        mp3FromYaw = heroYaw;
        mp3FromT = 0f;
        mp3FromLen = 0.15f;
        mp3Yaw = mp3DrawYaw = hCamYaw;
        heroYaw = mp3Yaw;
        heroYawVel = 0f;
        mp3Phase = 0;
        mp3T = mp3PrevPhase = 0f;
        mp3Clip = Mp3GunSet.Launch[mp3Way];
        mp3Dive = heroDiving = true;
        diveT = 0f;
        diveLandT = -1f;
        heroVel = Vector3.zero;
        heroVy = 0f;
        mel = null;
        act = null;
        heroJumped = true;
        hJumpReq = false;
        var cc = HeroMover();
        cc.height = 0.6f;
        cc.center = new Vector3(0f, 0.3f + cc.skinWidth, 0f);
        Play(Sfx.Jump, heroPos, 0.9f);
        Debug.Log($"[Hero] MP3 shootdodge {GtaAnim.Mp3Ways[mp3Way]} ({(mp3Gun == 1 ? "rifle" : "pistol")})");
    }

    GtaAnim.Clip Mp3PickClip(out float rate, out GtaAnim.Clip b, out float w)
    {
        rate = 0f; b = null; w = 0f;
        return mp3Clip != null && mp3Clip.Ok ? mp3Clip : Mp3GunSet.Launch[0];
    }

    // Each frame he dives this way (from DiveWalk): true while he does.
    bool Mp3Walk(float dt)
    {
        diveT += dt;
        mp3T += dt;
        DiveFire();
        var cc = HeroMover();
        PlaceMover();
        // into deep water: he swims (Water.cs)
        float lvl = WaterLevel(heroPos + Vector3.up * 0.3f, 1f, 30f);
        if (!float.IsNaN(lvl) && heroPos.y < lvl - 0.3f) { DiveEnd(); return false; }
        bool grounded = cc.isGrounded;
        if (mp3Phase == 0)
        {
            var c = Mp3GunSet.Launch[mp3Way];
            float phase = Mathf.Clamp01(mp3T / Mathf.Max(c.Dur, 0.1f));
            // the clip's travel (x ahead, y left) since last frame, in the world
            Vector3 m0 = GtaAnim.Motion(c, mp3PrevPhase), m1 = GtaAnim.Motion(c, phase);
            mp3PrevPhase = phase;
            Vector3 d = Quaternion.Euler(0f, mp3Yaw, 0f) * new Vector3(-(m1.y - m0.y), 0f, m1.x - m0.x);
            heroVy = grounded && heroVy <= 0f ? -1f : heroVy - 9.81f * dt;
            Vector3 flat = dt > 0f ? d / dt : Vector3.zero;
            // a wall ahead (his body flies a little ahead of the mover), a man in the way: Delirium's
            if (phase > 0.15f && flat.magnitude > 1f && DiveWallAhead(flat, flat.magnitude * dt * 2f + 0.6f)) { DiveHit("a wall", false); return true; }
            if (phase > 0.1f && Mp3ManAhead(flat, dt)) return true;
            var flags = cc.Move(d + Vector3.up * heroVy * dt);
            heroPos = cc.transform.position;
            heroVel = flat;
            if ((flags & CollisionFlags.Below) != 0 && heroVy < -8.5f) { DiveHit("the ground, hard", true); return true; }
            if (phase >= 1f && (cc.isGrounded || (flags & CollisionFlags.Below) != 0))
            {
                // down: the prone poses, lying as the launch left him
                Mp3Snapshot(0.25f);
                mp3Phase = 1;
                mp3T = 0f;
                mp3Set = Mp3GunSet.LandSet[mp3Way];
                mp3Head = mp3Yaw + Mp3GunSet.LandHead[mp3Way];
                heroVel = Vector3.zero;
                Play(Sfx.Land, heroPos, 1f);
            }
        }
        else if (mp3Phase == 1)
        {
            heroVy = grounded ? -1f : heroVy - 9.81f * dt;
            cc.Move(Vector3.up * heroVy * dt);
            heroPos = cc.transform.position;
            heroVel = Vector3.zero;
            bool wants = hStick.magnitude > 0.3f || hJumpReq || heroSprint;
            if (mp3T > 0.4f && wants) { hJumpReq = false; Mp3GetUp(); }
        }
        else
        {
            heroVy = grounded ? -1f : heroVy - 9.81f * dt;
            cc.Move(Vector3.up * heroVy * dt);
            heroPos = cc.transform.position;
            heroVel = Vector3.zero;
            if (mp3Getup == null || mp3T >= mp3Getup.C.Dur) Mp3Up();
        }
        heroGround = false;
        heroAir = 0f;
        heroFallFrom = heroPos.y;
        heroIntent = heroVelSlid = heroVel;
        return true;
    }

    // A man in his flight's way: a hostile on his clips made a ragdoll for him to meet, the dive Delirium's
    bool Mp3ManAhead(Vector3 flat, float dt)
    {
        if (flat.sqrMagnitude < 0.25f) return false;
        Vector3 ahead = flat.normalized;
        foreach (var m in men)
        {
            if (m == hero || m?.Body?.Hips == null || m.Killed) continue;
            Vector3 from = heroPos + Vector3.up * 0.5f, mid = m.Body.Hips.position + Vector3.up * 0.25f;
            float along = Mathf.Clamp(Vector3.Dot(mid - from, ahead), 0f, 0.9f);
            Vector3 to = mid - (from + ahead * along);
            to.y *= 0.6f;
            if (to.magnitude < 0.55f + flat.magnitude * dt * 2f)
            {
                if (m.BotOf != null && m.BotOf.Mode == 0 && nm.Ragdoll(m.Body.transform, ahead * flat.magnitude * 8f))
                {
                    Outfit(m);
                    m.BotOf.Mode = 1;
                }
                else nm.MeleeHit(m.Body.transform, mid, ahead * flat.magnitude * 10f, from);
                DiveHit(m.Body.name, false);
                return true;
            }
        }
        return false;
    }

    // Down, getting up: the get-up whose start lies most like he does now, aimed nearest where you look; drawn so
    // his head stays where it is.
    void Mp3GetUp()
    {
        Mp3Buffers();
        var gun = Mp3GunSet;
        if (gun.GetUp.Count == 0) { Mp3Up(); return; }
        GtaAnim.Mp3Shape(mp3Last, out float hc, out float cc);
        GtaAnim.Mp3Prone best = null;
        float bestD = float.MaxValue;
        foreach (var g in gun.GetUp)
        {
            float yaw = mp3Head - g.Head;
            float d = Mathf.Abs(Mathf.DeltaAngle(g.Head, hc)) / 90f + Mathf.Abs(g.Chest - cc) * 2f + Mathf.Abs(Mathf.DeltaAngle(yaw, hCamYaw)) / 120f;
            if (d < bestD) { bestD = d; best = g; }
        }
        Mp3Snapshot(0.2f);
        mp3Getup = best;
        mp3GetupYaw = mp3Head - best.Head;
        mp3Clip = best.C;
        mp3Phase = 2;
        mp3T = 0f;
        Debug.Log("[Hero] MP3 get-up " + best.Name);
    }

    // Up: his own clips again, faded from the get-up's last pose; facing the way its chest ends up.
    void Mp3Up()
    {
        float face = mp3DrawYaw;
        if (mp3Getup != null && GtaAnim.Pose(mp3Getup.C, 1f, mp3Scratch))
        {
            Vector3 up = mp3Scratch[13].P - mp3Scratch[0].P, left = mp3Scratch[1].P - mp3Scratch[5].P;
            Vector3 chest = Vector3.Cross(up.normalized, left.normalized);
            if (new Vector2(chest.x, chest.z).magnitude > 0.2f) face = mp3GetupYaw + Mathf.Atan2(-chest.z, chest.x) * Mathf.Rad2Deg;
        }
        mp3OutT = 0f;
        mp3OutLen = 0.35f;
        mp3LastYaw = mp3DrawYaw;
        DiveEnd();
        heroYaw = face;
        heroYawVel = 0f;
        heroGround = true;
        heroVel = Vector3.zero;
        heroVy = 0f;
        hCur = null; // (no fade from the dive's clip: the pose fades out of mp3Last)
        mp3Getup = null;
    }

    // The set's poses nearest the head's way wanted: the two either side of it (blended a to b by t), or the nearest;
    // how far the nearest is.
    static float Mp3Near(GtaAnim.Mp3Gun gun, int set, float want, out GtaAnim.Mp3Prone a, out GtaAnim.Mp3Prone b, out float t)
    {
        a = b = null; t = 0f;
        float dA = float.MaxValue, dB = float.MinValue, best = float.MaxValue;
        GtaAnim.Mp3Prone closest = null;
        foreach (var p in gun.Prone)
        {
            if (p.Set != set) continue;
            float d = Mathf.DeltaAngle(p.Head, want); // (+: want is clockwise of it)
            if (Mathf.Abs(d) < best) { best = Mathf.Abs(d); closest = p; }
            if (d >= 0f && d < dA) { dA = d; a = p; }
            if (d < 0f && d > dB) { dB = d; b = p; }
        }
        if (a != null && b != null && dA - dB < 160f) t = dA / (dA - dB);
        else { a = closest; b = null; t = 0f; }
        return best;
    }

    // His pose this frame (HeroPose, diving this way): into fA, drawn facing mp3DrawYaw.
    bool Mp3Pose()
    {
        var gun = Mp3GunSet;
        float aimPitch = hCamPitch - 12f; // (+ down)
        float wUp = Mathf.Clamp01(-aimPitch / 35f), wDown = Mathf.Clamp01(aimPitch / 30f);
        if (mp3Phase == 0)
        {
            var c = gun.Launch[mp3Way];
            float phase = Mathf.Clamp01(mp3T / Mathf.Max(c.Dur, 0.1f));
            if (!GtaAnim.Pose(c, phase, fA)) return false;
            var pc = wUp > 0f ? gun.LaunchUp[mp3Way] : gun.LaunchDown[mp3Way];
            float pw = wUp > 0f ? wUp : wDown;
            if (pw > 0f && pc != null && pc.Ok && GtaAnim.Pose(pc, phase, fB)) GtaAnim.Blend(fA, fB, pw);
            mp3DrawYaw = mp3Yaw;
        }
        else if (mp3Phase == 1)
        {
            // the head's way in the pose wanted (library yaw), for him aiming where you look with his head where it is
            float want = Mathf.DeltaAngle(0f, mp3Head - hCamYaw);
            float off = Mp3Near(gun, mp3Set, want, out var pa, out var pb, out float tw);
            if (off > 40f)
            {
                // past this side's poses: rolled over to the set that reaches (the back's go all round)
                int bestSet = mp3Set;
                float bestOff = off - 15f;
                for (int s = 0; s < 4; s++)
                {
                    if (s == mp3Set) continue;
                    float o = Mp3Near(gun, s, want, out _, out _, out _);
                    if (o < bestOff) { bestOff = o; bestSet = s; }
                }
                if (bestSet != mp3Set)
                {
                    System.Array.Copy(mp3Last, mp3From, mp3From.Length);
                    mp3FromYaw = mp3DrawYaw;
                    mp3FromT = 0f;
                    mp3FromLen = 0.4f;
                    mp3Set = bestSet;
                    Mp3Near(gun, mp3Set, want, out pa, out pb, out tw);
                }
            }
            if (pa == null || !GtaAnim.Pose(pa.C, 0f, fA)) return false;
            float head = pa.Head;
            if (pb != null && tw > 0f && GtaAnim.Pose(pb.C, 0f, fB))
            {
                GtaAnim.Blend(fA, fB, tw);
                head = pa.Head + Mathf.DeltaAngle(pa.Head, pb.Head) * tw;
            }
            // aimed up or down: the nearer pose's own up / down
            var nearer = tw < 0.5f || pb == null ? pa : pb;
            var lean = wUp > 0f ? nearer.Up : nearer.Down;
            float lw = wUp > 0f ? wUp : wDown;
            if (lw > 0f && lean != null && lean.Ok && GtaAnim.Pose(lean, 0f, fB)) GtaAnim.Blend(fA, fB, lw);
            mp3DrawYaw = mp3Head - head;
        }
        else
        {
            if (mp3Getup == null || !GtaAnim.Pose(mp3Getup.C, Mathf.Clamp01(mp3T / Mathf.Max(mp3Getup.C.Dur, 0.1f)), fA)) return false;
            mp3DrawYaw = mp3GetupYaw;
        }
        // faded in from the pose before (the run's, the flight's, the other side's)
        if (mp3FromT < mp3FromLen)
        {
            mp3FromT += Time.deltaTime;
            float s = Mathf.Clamp01(mp3FromT / mp3FromLen);
            s = s * s * (3f - 2f * s);
            System.Array.Copy(mp3From, mp3S2, mp3S2.Length);
            GtaAnim.Turn(mp3S2, mp3FromYaw - mp3DrawYaw);
            GtaAnim.Blend(fA, mp3S2, 1f - s);
        }
        System.Array.Copy(fA, mp3Last, mp3Last.Length);
        heroYaw = mp3DrawYaw;
        return true;
    }

    // (HeroPose, his own clips again after a get-up) faded out of the get-up's last pose
    void Mp3FadeOut()
    {
        if (mp3OutT >= mp3OutLen || mp3Last == null) return;
        mp3OutT += Time.deltaTime;
        float s = Mathf.Clamp01(mp3OutT / mp3OutLen);
        s = s * s * (3f - 2f * s);
        System.Array.Copy(mp3Last, mp3S2, mp3S2.Length);
        GtaAnim.Turn(mp3S2, mp3LastYaw - heroYaw);
        GtaAnim.Blend(fA, mp3S2, 1f - s);
    }
}
