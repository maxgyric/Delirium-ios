// The bullet's camera, after Max Payne 3's: a shot of yours that's going to hit leaves the gun as a real bullet, time all
// but stops, the camera swings in behind it and rides it to him; it strikes, and the camera hangs on him about a second
// more, time slow, then you're back. No slow motion needed beforehand: it makes its own and gives yours back after.
// Settings > Impact: every hit, only the killing shots, or never. A tap skips it. Never in VR.
//
// His shot is held back till the bullet's there: the blood, the reaction and the damage all come as you see it land. The
// hero's own camera goes on underneath (aiming, picking and the gun's way are all worked out by it): this one's put in
// only while the frame is drawn.
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    const string kPrefKillCam = "delirium.bulletCam";
    int killCam = 2;             // 0 never, 1 killing shots, 2 every hit
    int kcOn;                    // 0 no, 1 riding the bullet, 2 on him
    float kcT, kcLen, kcSlow = 1f, kcNext, kcFov, kcHurry;
    Man kcMan;
    Gun kcGun;
    Transform kcBone;
    Vector3 kcLocal, kcFrom, kcRayO, kcRayD, kcAt, kcPos, kcLook, kcOff, kcPivot, kcBullet, kcDir;
    float kcTurn, kcFar;
    const float kKcStay = 1.35f; // s on him after the hit
    bool kcPlaced, kcSwapped;
    System.Action<Ray> kcLand;   // what the shot does when it's there (none: the gun's own: ShootWith)
    bool kcPellets;
    float kcSize = 1f;           // how big what's followed is (a bullet: 1): the camera stands off by it
    int kcFrames;
    Vector3 kcHeroPos;           // the hero's own camera, kept
    Quaternion kcHeroRot, kcRot;
    float kcHeroFov;
    Mesh kcMesh, kcTrail;
    Material kcTrailMat;
    BitShape kcShape, kcShot;
    readonly List<Vector3> kcV = new List<Vector3>(), kcN = new List<Vector3>();
    readonly List<Color32> kcC = new List<Color32>();
    readonly List<Vector2> kcU = new List<Vector2>();
    readonly List<int> kcI = new List<int>();

    /// How fast time should go now: the camera's own while it's on, else what the menu says.
    float TimeWant => kcOn != 0 ? kcSlow : speed;

    static float Ease(float a, float b, float x)
    {
        x = Mathf.Clamp01((x - a) / (b - a));
        return x * x * (3f - 2f * x);
    }

    // where on the way the bullet is: slow off the muzzle, fast between, still moving as it strikes
    static float KcAlong(float u, float far, float seconds)
    {
        float even = Mathf.Clamp01(3.4f * seconds / Mathf.Max(far, 0.1f));
        float s = u * u * u * (u * (u * 6f - 15f) + 10f);
        return even * u + (1f - even) * s;
    }

    // A shot of the hero's about to hit `m`: true if the camera has taken it (it does the hitting then).
    // (a GMod weapon's: `land` does it, `hurt` is what it takes: Gmod/GmodKillCam.cs)
    bool KcTake(Man m, Ray ray, Gun gun, Vector3 muzzle, System.Action<Ray> land = null, bool pellets = false, float hurt = -1f)
    {
        if (killCam == 0 || kcOn != 0 || vrOn || paused || menuOpen || browserOpen || riding || !heroOn || cam == null) return false;
        if (m == null || m.Hero || m.Killed || m.Rising || m.Body == null || Time.unscaledTime < kcNext) return false;
        if (!FxOnBody(ray, m, out Vector3 at, out _, out Transform bone, out _, out _) || bone == null) return false;
        Vector3 way = at - muzzle;
        float far = way.magnitude;
        if (far < 0.05f || BlockedByWorld(muzzle, way / far, far)) return false;
        if (killCam == 1 && !KcKills(m, bone, gun, far, hurt)) return false;
        // (at arm's length there's nothing to ride: straight onto him)
        KcBegin(m, gun, bone, at, muzzle, ray, far < 1.3f ? 0.12f : Mathf.Clamp(0.85f + far * 0.03f, 0.95f, 1.9f));
        kcLand = land;
        kcPellets = gun.Pellets || pellets;
        if (far >= 1.3f) KcSound(1.5f / kcLen);
        return true;
    }

    void KcBegin(Man m, Gun gun, Transform bone, Vector3 at, Vector3 muzzle, Ray ray, float len)
    {
        Vector3 way = at - muzzle;
        float far = Mathf.Max(way.magnitude, 0.01f);
        kcMan = m; kcGun = gun; kcBone = bone;
        kcLocal = bone.InverseTransformPoint(at);
        kcFrom = kcBullet = muzzle;
        kcAt = at;
        kcDir = way / far;
        kcRayO = ray.origin; kcRayD = ray.direction;
        kcOn = 1;
        kcT = 0f;
        kcHurry = 0f;
        kcPlaced = false;
        kcLen = len;
        kcLand = null;
        kcPellets = false;
        kcSize = 1f;
        kcFrames = 0;
        kcEnt = -1;
        kcSlow = 0.05f;
        holdUntil = -1f;
        Time.timeScale = Mathf.Min(Time.timeScale, 0.22f);
        kickT *= 0.4f;
        kickPushV *= 0.3f;
    }

    // will this shot finish him? (a guess: his health is only taken as it lands)
    bool KcKills(Man m, Transform bone, Gun gun, float far, float own = -1f)
    {
        if (god) return false;
        if (headshots && bone == m.Body.Bone("Head")) return true;
        float hurt = own >= 0f ? own : gun.Damage;
        if (gun.Pellets && own < 0f) hurt *= Mathf.Clamp01(1.25f - far / 14f);
        return m.Health <= hurt;
    }

    Vector3 KcTarget() => kcBone != null ? kcBone.TransformPoint(kcLocal) : kcAt;

    // (each frame, first thing: the hero's own camera is back in its place by then) the clock, the strike, the end
    void KcUpdate()
    {
        KcSwap(false);
        if (kcOn == 0) return;
        if (kcMan == null || kcMan.Body == null || !men.Contains(kcMan) || kcMan.Rising || !heroOn || vrOn) { KcEnd(); return; }
        if (paused) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        kcT += dt;
        if (kcOn == 1)
        {
            kcFrames++;
            if (kcEnt >= 0)
            {
                if (kcHurry > 0f) KcEnd(); else if (KcEntRides()) KcEntEnds();
                return;
            }
            if (kcT >= kcLen || kcHurry > 0f) KcStrike();
            if (kcHurry > 0f) KcEnd();
            return;
        }
        // all but still as it goes in, then slow enough to watch him take it
        kcSlow = kcT < 0.10f ? 0.05f : Mathf.Lerp(0.05f, 0.42f, Ease(0.10f, 0.50f, kcT));
        if (kcT >= kKcStay || kcHurry > 0f) KcEnd();
    }

    void KcStrike()
    {
        var m = kcMan;
        kcAt = KcTarget();
        Vector3 d = kcAt - kcRayO;
        var ray = new Ray(kcRayO, d.sqrMagnitude > 1e-4f ? d.normalized : kcRayD); // (he's moved a little since)
        kcOn = 2;
        kcT = 0f;
        kcFar = -1f;
        if (kcLand != null) kcLand(ray);
        else
        {
            Missed(ray, m, kcGun);
            Attacked(m);
            ShootWith(m, ray, kcGun);
        }
        kickT = Mathf.Max(kickT, 0.42f);
        if (!m.Killed) m.HurtAt = Time.time;
        Play(Sfx.Punch, kcAt, 0.55f);
    }

    void KcEnd()
    {
        if (kcOn == 0) return;
        KcSwap(false);
        // (an automatic held down: not one after another without a breath)
        kcNext = Time.unscaledTime + (kcGun != null && kcGun.Auto ? 2.6f : 0.5f);
        kcOn = 0;
        GwKcDrop();
        kcLand = null;
        kcMan = null;
        kcBone = null;
        heroNextFire = Mathf.Max(heroNextFire, Time.time + 0.05f);
    }

    // a finger put down while it's on: skip (once it's been seen at all)
    void KcTap() { if (kcOn != 0 && (kcOn == 2 || kcT > 0.25f)) kcHurry = 1f; }

    // ------------------------------------------------------------------ the camera
    // (LateUpdate, after the hero's own is placed and everyone's posed)
    void KcPlace()
    {
        if (kcOn == 0) return;
        kcHeroPos = cam.transform.position; kcHeroRot = cam.transform.rotation; kcHeroFov = cam.fieldOfView;
        if (!paused || !kcPlaced)
        {
            if (kcOn == 1) KcRide(); else KcHang(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }
        kcPlaced = true;
        KcSwap(true);
        if (kcOn == 1 && !GwKcOwn) KcDraw();
    }

    // the camera's the bullet's (or the hero's again)
    void KcSwap(bool on)
    {
        if (cam == null || on == kcSwapped) return;
        kcSwapped = on;
        if (on) { cam.transform.SetPositionAndRotation(kcPos, kcRot); cam.fieldOfView = kcFov; }
        else { cam.transform.SetPositionAndRotation(kcHeroPos, kcHeroRot); cam.fieldOfView = kcHeroFov; }
    }

    void KcRide()
    {
        float u = Mathf.Clamp01(kcT / kcLen);
        Vector3 to = KcTarget(), d = to - kcFrom;
        float far = Mathf.Max(d.magnitude, 0.01f);
        d /= far;
        if (kcEnt >= 0)
        {
            // (a projectile: where it really is, the way it's really going)
            d = kcDir;
            u = Mathf.Clamp01(Mathf.Max(1f - Vector3.Distance(kcBullet, to) / Mathf.Max(kcEntFar, 0.1f), Mathf.Min(u, 0.5f)));
        }
        else
        {
            kcDir = d;
            float along = KcAlong(u, far, kcLen);
            kcBullet = kcFrom + d * (far * along);
            if (gwFlyOwn && gwHeld.Count > 0) { Vector3 q = ToSrc(kcBullet); gw.Call("__gmod_kc_fly", along, q.x, q.y, q.z); } // (the addon's own tracer goes with it)
        }
        Vector3 right = Vector3.Cross(Vector3.up, d);
        right = right.sqrMagnitude > 1e-4f ? right.normalized : cam.transform.right;
        Vector3 up = Vector3.Cross(d, right);
        // beside the gun as it leaves, then round behind it, close; near him the bullet draws away and goes in
        float swing = Ease(0f, 0.36f, u), away = Ease(0.68f, 1f, u);
        float behind = Mathf.Lerp(Mathf.Lerp(-0.05f, 0.36f * kcSize, swing), Mathf.Max(Mathf.Min(1.45f, 0.5f + far * 0.3f), 0.36f * kcSize), away);
        float side = Mathf.Lerp(Mathf.Lerp(0.40f * Mathf.Min(kcSize, 2.5f), 0.060f * kcSize, swing), 0.40f * Mathf.Min(kcSize, 2f), away);
        float high = Mathf.Lerp(Mathf.Lerp(0.03f, 0.062f * kcSize, swing), 0.17f * Mathf.Min(kcSize, 2.5f), away);
        Vector3 near = kcBullet - d * behind;
        kcPos = KcClear(near, near + right * side + up * high, 0.06f);
        // at the bullet, then past it to where it's going
        Vector3 ahead = kcBullet + d * Mathf.Min(Mathf.Lerp(0.03f, 0.60f, swing), far);
        kcLook = Vector3.Lerp(ahead, to, away);
        kcRot = Quaternion.LookRotation((kcLook - kcPos).normalized, Vector3.up);
        kcFov = Mathf.Lerp(46f, 40f, swing);
        kcFov = Mathf.Lerp(kcFov, 44f, away);
    }

    // on him: back off a little and round, his wound and his chest in view as he goes
    void KcHang(float dt)
    {
        Transform chest = kcMan.Body.Bone("Spine2");
        Vector3 wound = KcTarget(), body = chest != null ? chest.position : wound;
        float t = Mathf.Clamp01(kcT / kKcStay);
        Vector3 aim = Vector3.Lerp(wound, body, Mathf.Lerp(0.15f, 0.65f, Ease(0f, 0.6f, t)));
        if (kcFar < 0f)
        {
            // from where the ride left it
            if (!kcPlaced) kcPos = wound - kcDir * 1.1f + Vector3.up * 0.15f;
            kcPivot = kcPlaced ? kcLook : aim;
            kcOff = kcPos - kcPivot;
            kcFar = kcOff.magnitude;
            if (kcFar < 0.3f) { kcOff = -kcDir * 0.5f + Vector3.up * 0.1f; kcFar = kcOff.magnitude; }
            // round to the side with more room
            kcTurn = KcRoom(kcPivot, 34f) >= KcRoom(kcPivot, -34f) ? 34f : -34f;
        }
        kcPivot = Vector3.Lerp(kcPivot, aim, 1f - Mathf.Exp(-9f * dt));
        float k = 1f - (1f - t) * (1f - t) * (1f - t);
        Vector3 flat = new Vector3(kcOff.x, 0f, kcOff.z);
        flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : -kcDir;
        Vector3 way = Vector3.Lerp(kcOff / kcFar, (flat + Vector3.up * 0.16f).normalized, k).normalized;
        way = Quaternion.AngleAxis(kcTurn * k, Vector3.up) * way;
        kcPos = KcClear(kcPivot, kcPivot + way * Mathf.Lerp(kcFar, 1.95f, k), 0.12f);
        kcRot = Quaternion.LookRotation((kcPivot - kcPos).normalized, Vector3.up);
        kcFov = Mathf.Lerp(44f, 47f, k);
    }

    float KcRoom(Vector3 from, float turn)
    {
        Vector3 to = from + Quaternion.AngleAxis(turn, Vector3.up) * (new Vector3(kcOff.x, 0f, kcOff.z).normalized * 2f + Vector3.up * 0.3f);
        return (KcClear(from, to, 0.12f) - from).magnitude;
    }

    // `to`, or as far that way as the map lets (bodies don't count)
    static Vector3 KcClear(Vector3 from, Vector3 to, float gap)
    {
        Vector3 d = to - from;
        float far = d.magnitude, best = far + gap;
        if (far < 1e-3f) return to;
        d /= far;
        foreach (var h in Physics.RaycastAll(from, d, far + gap, VrWorldMask(), QueryTriggerInteraction.Ignore))
            if (h.collider.attachedRigidbody == null && !(h.collider is CharacterController) && h.distance < best) best = h.distance;
        return from + d * Mathf.Max(Mathf.Min(far, best - gap), 0.02f);
    }

    // ------------------------------------------------------------------ the bullet, and the air it tears
    static BitShape KcBulletShape()
    {
        // a jacketed bullet, length 1: a boat tail, a groove, the long nose; copper, six cuts of the rifling round it
        var m = BitLathe(new[] { V2(0f, 0f), V2(.105f, 0f), V2(.125f, .015f), V2(.150f, .12f), V2(.156f, .15f), V2(.156f, .30f), V2(.147f, .31f), V2(.147f, .335f), V2(.156f, .345f), V2(.156f, .48f),
            V2(.151f, .56f), V2(.140f, .64f), V2(.123f, .72f), V2(.101f, .80f), V2(.074f, .875f), V2(.046f, .935f), V2(.026f, .97f), V2(.012f, .992f), V2(0f, 1f) }, 99, new Color(0.83f, 0.47f, 0.27f, 1f), Color.black, 1f, 36);
        // smooth over the nose: each ring's normals the middle of its two bands'
        var sum = new Dictionary<int, Vector3>();
        for (int i = 0; i < m.V.Length; i++)
        {
            float z = m.V[i].z + 0.5f;
            if (z < 0.47f) continue;
            int key = Mathf.RoundToInt(z * 1000f) * 1000 + Mathf.RoundToInt((Mathf.Atan2(m.V[i].y, m.V[i].x) + Mathf.PI) / (2f * Mathf.PI) * 36f) % 36;
            sum[key] = (sum.ContainsKey(key) ? sum[key] : Vector3.zero) + m.N[i];
        }
        for (int i = 0; i < m.V.Length; i++)
        {
            float z = m.V[i].z + 0.5f, a = Mathf.Atan2(m.V[i].y, m.V[i].x);
            if (z >= 0.47f) m.N[i] = sum[Mathf.RoundToInt(z * 1000f) * 1000 + Mathf.RoundToInt((a + Mathf.PI) / (2f * Mathf.PI) * 36f) % 36].normalized;
            Color c = m.C[i];
            float cut = z > 0.14f && z < 0.50f && Mathf.Repeat((a - z * 0.9f) / (2f * Mathf.PI) * 6f, 1f) < 0.28f ? 0.62f : 1f;
            if (z > 0.305f && z < 0.34f) cut *= 0.6f;
            if (z < 0.02f) cut *= 0.45f; // (its base, sooty)
            m.C[i] = new Color(c.r * cut, c.g * cut, c.b * cut, 1f);
        }
        return m;
    }

    void KcDraw()
    {
        if (!BitsReady()) return;
        if (kcShape == null)
        {
            kcShape = KcBulletShape();
            kcMesh = new Mesh { name = "bullet" };
            kcMesh.MarkDynamic();
            kcTrail = new Mesh { name = "bullet's air" };
            kcTrail.MarkDynamic();
            var sh = Shader.Find("Hidden/Delirium/BulletAir");
            var n = Resources.Load<Texture2D>("Blood/BloodNoise");
            if (sh != null && n != null) { kcTrailMat = new Material(sh); kcTrailMat.SetTexture("_Noise", n); }
            else Debug.LogWarning("[Fx] no Hidden/Delirium/BulletAir shader");
        }
        Vector3 x = Vector3.Cross(Vector3.up, kcDir);
        x = x.sqrMagnitude > 1e-4f ? x.normalized : Vector3.right;
        Vector3 y = Vector3.Cross(kcDir, x);
        // spinning as the rifling set it (slowed with the rest: seen turning, not a blur)
        float spin = kcT * 640f;
        var q = Quaternion.LookRotation(kcDir, y) * Quaternion.Euler(0f, 0f, -spin);
        kcV.Clear(); kcN.Clear(); kcC.Clear(); kcI.Clear();
        if (kcPellets)
        {
            // a shotgun's: a handful of shot opening out as it goes
            float out_ = 0.012f + 0.045f * Mathf.Clamp01((kcBullet - kcFrom).magnitude / 6f);
            if (kcShot == null)
            {
                var ball = new Vector2[9];
                for (int i = 0; i < 9; i++) ball[i] = V2(Mathf.Sin(i * Mathf.PI / 8f) * 0.5f, 0.5f - Mathf.Cos(i * Mathf.PI / 8f) * 0.5f);
                kcShot = BitLathe(ball, 99, new Color(0.46f, 0.47f, 0.50f, 1f), Color.black, 1f, 12);
                for (int i = 0; i < kcShot.V.Length; i++) kcShot.N[i] = (kcShot.V[i] + kcShot.N[i] * 0.02f).normalized;
            }
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.39996f, r = Mathf.Sqrt((i + 0.4f) / 9f) * out_, z = Mathf.Sin(i * 5.3f) * 0.045f;
                KcAdd(kcShot, kcBullet + x * (Mathf.Cos(a) * r) + y * (Mathf.Sin(a) * r) + kcDir * z, q * Quaternion.Euler(i * 40f, i * 71f, 0f), 0.0115f, Color.white);
            }
        }
        else
        {
            // (near twice life size, or a phone wouldn't show it)
            float len = kcGun.Name == "sniper" ? 0.070f : kcGun.Name == "ak47" ? 0.058f : kcGun.Name == "deagle" ? 0.050f : 0.042f;
            KcAdd(kcShape, kcBullet, q, len, Color.white);
        }
        kcMesh.Clear();
        kcMesh.SetVertices(kcV);
        kcMesh.SetNormals(kcN);
        kcMesh.SetColors(kcC);
        kcMesh.SetTriangles(kcI, 0, true);
        Graphics.DrawMesh(kcMesh, Matrix4x4.identity, bitMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, true);
        if (kcTrailMat == null) return;
        kcTrailMat.SetFloat("_Gone", (kcBullet - kcFrom).magnitude);
        // the air: a twisting sleeve of torn air behind it, and the faint cone of the shock off its nose
        const int kSides = 14, kRings = 22, kCone = 8;
        kcV.Clear(); kcN.Clear(); kcC.Clear(); kcU.Clear(); kcI.Clear();
        float gone = (kcBullet - kcFrom).magnitude, long_ = Mathf.Min(gone, 3.2f);
        float wide = kcPellets ? 1.7f : 1f;
        for (int i = 0; i <= kRings; i++)
        {
            float k = i / (float)kRings, s = long_ * k * k, r = (0.0075f + 0.020f * Mathf.Pow(s, 0.62f)) * wide;
            float a = Mathf.Clamp01(s / 0.05f) * (1f - k) * (1f - k * 0.4f);
            KcRing(kcBullet - kcDir * (s + 0.012f), x, y, r, 0.25f, s, a * (kcPellets ? 0.45f : 0.9f), kSides, i > 0, 0f);
        }
        float open = Mathf.Clamp01(gone / 0.6f);
        for (int i = 0; i <= kCone; i++)
        {
            float k = i / (float)kCone, s = 0.42f * k * open;
            KcRing(kcBullet + kcDir * (0.028f - s), x, y, (0.004f + s * 0.52f) * Mathf.Lerp(1f, 1.3f, (wide - 1f) / 2f), 0.5f, s, (1f - k) * (1f - k) * Mathf.Clamp01(k * 9f) * 0.55f * open, kSides, i > 0, 1f);
        }
        kcTrail.Clear();
        kcTrail.SetVertices(kcV);
        kcTrail.SetNormals(kcN);
        kcTrail.SetColors(kcC);
        kcTrail.SetUVs(0, kcU);
        kcTrail.SetTriangles(kcI, 0, true);
        Graphics.DrawMesh(kcTrail, Matrix4x4.identity, kcTrailMat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
    }

    void KcAdd(BitShape m, Vector3 at, Quaternion q, float size, Color tint)
    {
        int o = kcV.Count;
        Color32 t = tint;
        for (int i = 0; i < m.V.Length; i++)
        {
            kcV.Add(at + q * (m.V[i] * size));
            kcN.Add(q * m.N[i]);
            Color32 c = m.C[i];
            kcC.Add(new Color32((byte)(c.r * t.r / 255), (byte)(c.g * t.g / 255), (byte)(c.b * t.b / 255), c.a > t.a ? c.a : t.a));
        }
        for (int i = 0; i < m.T.Length; i++) kcI.Add(o + m.T[i]);
    }

    // one ring of a sleeve round the bullet's line, joined to the one before it
    void KcRing(Vector3 at, Vector3 x, Vector3 y, float r, float lean, float along, float alpha, int sides, bool join, float kind)
    {
        int o = kcV.Count;
        for (int j = 0; j <= sides; j++)
        {
            float a = j * Mathf.PI * 2f / sides;
            Vector3 d = x * Mathf.Cos(a) + y * Mathf.Sin(a);
            kcV.Add(at + d * r);
            kcN.Add((d + kcDir * lean).normalized);
            kcC.Add(new Color(kind, 1f, 1f, alpha));
            kcU.Add(new Vector2(along, j / (float)sides));
        }
        if (!join) return;
        for (int j = 0; j < sides; j++)
        {
            int p = o + j, b = p - sides - 1;
            kcI.Add(b); kcI.Add(b + 1); kcI.Add(p);
            kcI.Add(p); kcI.Add(b + 1); kcI.Add(p + 1);
        }
    }

    // its hum as it goes by: over the length of the ride, whatever time's doing
    void KcSound(float pitch)
    {
        if (sfx == null || volume <= 0f) return;
        var s = voices[voice];
        voice = (voice + 1) % voices.Length;
        s.pitch = pitch;
        s.PlayOneShot(sfx[(int)Sfx.Bullet], volume * 0.75f);
    }

    // where sounds are heard from
    Vector3 Ear => kcOn != 0 && kcPlaced ? kcPos : cam.transform.position;

    static readonly string[] kKillCamNames = { "Off", "Killing shots", "Every hit" };
    void KillCamTab()
    {
        GUILayout.Label("Bullet camera (as in Max Payne 3)", lab);
        int k = Grid(kKillCamNames, 3, killCam);
        if (k >= 0 && k != killCam) { killCam = k; if (k == 0) KcEnd(); FeelSave(); }
        if (killCam == 1 && god) Info("Unlimited health is on: nobody can be killed, so this camera won't come. Pick Every hit.");
        else Info("Your bullet is followed to whoever it hits, in slow motion, then the camera stays on him for a second. Tap to skip it.");
    }
}
