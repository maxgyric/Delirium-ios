// The bullet's camera (FxKillCam.cs) and slow motion for Garry's Mod's weapons. A bullet the Lua fires (FireBullets) that's
// going to hit a man is flown to him like any gun's here, and what it does (the hole, the damage, the Lua's Callback) is
// held back till it's there. When the addon has a tracer of its own (its effect in lua/effects), that's what flies,
// its end carried along with the bullet; else the sandbox's bullet. A projectile the Lua throws (a rocket, a cat) is
// followed itself: it's the addon's own, flying as its Lua has it, only slower.
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    // ------------------------------------------------------------------ bullets
    struct GwHeld { public Ray Ray; public Gun Gun; public float Dmg; }
    readonly List<GwHeld> gwHeld = new List<GwHeld>(); // the shot's bullets into him (a shotgun's: several)
    int gwHeldFrame = -1;
    bool gwFlyDrew;     // the addon's own tracer has put something on the screen this flight
    bool gwFlyOwn;      // the shot in flight has one

    // a bullet of the hero's about to hit `m`: true: it's on its way with the camera (the rest of its shot into him too)
    bool GwKcTake(Man m, Ray ray, Gun gun, float dmg, int num, float dist, bool own)
    {
        if (kcOn == 1 && gwHeldFrame == Time.frameCount && kcMan == m && gwHeld.Count > 0)
        {
            gwHeld.Add(new GwHeld { Ray = ray, Gun = gun, Dmg = dmg });
            return true;
        }
        if (dist < 4f || m.Killed) return false; // (a blade's reach: no bullet to follow)
        Vector3 from = fxMuzzleFrame == Time.frameCount ? fxMuzzlePos : GwMuzzle();
        if (!KcTake(m, ray, gun, from, GwKcLand, num > 1, dmg * (num > 1 ? num * 0.7f : 1f))) return false;
        gwHeldFrame = Time.frameCount;
        gwHeld.Clear();
        gwHeld.Add(new GwHeld { Ray = ray, Gun = gun, Dmg = dmg });
        gwFlyDrew = false;
        gwFlyOwn = own;
        kcSize = own ? 2.3f : 1f;
        return true;
    }

    // it's there: each of its bullets does what it does, then the Lua hears of it
    void GwKcLand(Ray now)
    {
        var turn = gwHeld.Count > 0 ? Quaternion.FromToRotation(gwHeld[0].Ray.direction, now.direction) : Quaternion.identity; // (he's moved a little since)
        var m = kcMan;
        Attacked(m);
        foreach (var h in gwHeld)
        {
            var ray = new Ray(h.Ray.origin, turn * h.Ray.direction);
            Missed(ray, m, h.Gun);
            if (m.Killed) nm.ShootAlong(m.Body.transform, ray.origin, ray.direction, 20f, "POWERFUL_WEAPON", 0f);
            else GwShootMan(m, ray, h.Gun, h.Dmg);
        }
        gwHeld.Clear();
        gw?.Call("__gmod_kc_land");
    }

    // (the camera's gone without a hit: the Lua lets go of what it held)
    void GwKcDrop()
    {
        kcEnt = -1;
        if (gwHeld.Count == 0) return;
        gwHeld.Clear();
        gw?.Call("__gmod_kc_drop");
    }

    // what flies is the addon's own (nothing of it seen after a moment: the sandbox's bullet after all)
    bool GwKcOwn => kcEnt >= 0 || (gwFlyOwn && gwHeld.Count > 0 && (gwFlyDrew || kcFrames < 4));

    // ------------------------------------------------------------------ projectiles
    int kcEnt = -1;            // the one followed
    float kcEntFar, kcEntNear; // how far it had to go; the nearest to him it's been
    float kcEntHealth;
    readonly Dictionary<int, float> gwLooked = new Dictionary<int, float>(); // entity: when it's next looked at

    // (each frame) something the weapon has thrown that's going to hit a man: the camera goes with it
    void GwKcProjectiles()
    {
        if (killCam == 0 || kcOn != 0 || vrOn || paused || menuOpen || !heroOn || gwWeaponEnt < 0 || Time.unscaledTime < kcNext) return;
        if (killCam == 1 && god) return;
        foreach (var e in gwEnts.Values)
        {
            if (e.Go == null || e.Man != null || e.Parent >= 0 || e.Id == gwWeaponEnt || e.Id == gwVmEnt || (e.Kind != "sent" && e.Kind != "engine")) continue;
            if (!gwLooked.TryGetValue(e.Id, out float at)) { gwLooked[e.Id] = at = Time.time + 0.02f; e.Born = Time.time; }
            if (Time.time < at || Time.time - e.Born > 2.5f) continue;
            gwLooked[e.Id] = Time.time + 0.08f;
            Vector3 v = e.Body != null ? e.Body.linearVelocity : e.Vel;
            if (v.magnitude < 7f) continue;
            if (!GwKcAhead(e.Go.transform.position, v, e.Body != null && e.Body.useGravity, out var man, out Vector3 point, out float t)) continue;
            Vector3 from = e.Go.transform.position;
            float far = Vector3.Distance(from, point);
            if (far < 2.2f) continue;
            KcFollow(e, man, point, far, t);
            return;
        }
        if (gwLooked.Count > 200) gwLooked.Clear();
    }
    // the way it'll go, a step at a time: who's on it before a wall is
    bool GwKcAhead(Vector3 p, Vector3 v, bool falls, out Man man, out Vector3 point, out float t)
    {
        man = null; point = default; t = 0f;
        float step = falls ? 0.07f : 0.4f, end = falls ? 1.6f : 2.4f;
        while (t < end)
        {
            Vector3 d = v * step + (falls ? Physics.gravity * (0.5f * step * step) : Vector3.zero);
            float len = d.magnitude;
            var ray = new Ray(p, d / Mathf.Max(len, 1e-4f));
            var m = Pick(ray, out Vector3 at);
            float along = m != null ? Vector3.Dot(at - p, ray.direction) : float.MaxValue;
            bool wall = BlockedByWorld(p, ray.direction, Mathf.Min(len, along));
            if (m != null && along <= len && !wall)
            {
                if (m.Hero || m.Killed || m.Rising || m.Body == null) return false;
                man = m; point = at; t += step * along / Mathf.Max(len, 1e-4f);
                return true;
            }
            if (wall) return false;
            p += d;
            if (falls) v += Physics.gravity * step;
            t += step;
        }
        return false;
    }

    void KcFollow(GwEnt e, Man m, Vector3 at, float far, float t)
    {
        // his part nearest where it'll strike
        Transform bone = m.Body.Hips;
        float best = float.MaxValue;
        foreach (var b in m.Body.Bones) if (b != null && (b.position - at).sqrMagnitude < best) { best = (b.position - at).sqrMagnitude; bone = b; }
        Vector3 from = e.Go.transform.position;
        KcBegin(m, kGuns[weapon % kGuns.Length], bone, at, from, new Ray(from, (at - from).normalized), Mathf.Clamp(0.95f + far * 0.04f, 1f, 2.1f));
        kcEnt = e.Id;
        kcEntFar = far;
        kcEntNear = far;
        kcEntHealth = m.Health;
        kcSlow = Mathf.Clamp(t / kcLen, 0.04f, 0.75f);
        kcSize = Mathf.Clamp(GwSize(e) * 5f / 0.36f, 2.2f, 7f);
    }
    float GwSize(GwEnt e)
    {
        float r = e.Radius;
        foreach (var x in e.Go.GetComponentsInChildren<Renderer>()) r = Mathf.Max(r, x.bounds.extents.magnitude * 0.6f);
        return Mathf.Clamp(r, 0.05f, 0.6f);
    }

    // (each frame of its ride) its place; true: it's come to its end
    bool KcEntRides()
    {
        gwEnts.TryGetValue(kcEnt, out var e);
        bool gone = e == null || e.Go == null;
        Vector3 to = KcTarget();
        if (!gone)
        {
            Vector3 now = e.Go.transform.position, v = e.Body != null ? e.Body.linearVelocity : e.Vel;
            float left = Vector3.Distance(now, to), sp = v.magnitude;
            kcEntNear = Mathf.Min(kcEntNear, left);
            // time goes as fast as brings it there when the ride ends
            float real = Mathf.Max(kcLen - kcT, 0.12f);
            kcSlow = Mathf.Clamp(left / Mathf.Max(sp, 0.5f) / real, 0.04f, 0.8f);
            kcBullet = now;
            if (sp > 1f) kcDir = v / sp;
            bool past = left > kcEntNear + 1f, stopped = sp < 1.5f && kcT > 0.2f;
            if (left > 0.4f && !past && !stopped && kcT < kcLen * 1.7f && !KcStruck()) return false;
        }
        else if (!KcStruck() && kcT < 0.05f) return false;
        return true;
    }
    bool KcStruck() => kcMan.Killed || kcMan.Health < kcEntHealth - 0.5f;

    // it's come to its end: on him, if it was near him; what it does it does itself
    void KcEntEnds()
    {
        bool hit = KcStruck() || kcEntNear < 1.6f;
        kcEnt = -1;
        if (!hit) { KcEnd(); return; }
        kcAt = KcTarget();
        kcOn = 2;
        kcT = 0f;
        kcFar = -1f;
        kcSlow = 0.12f;
    }

    void GwKillCamHost(GmodLua L)
    {
        // the ops drawn so far this pass (did an effect draw anything?)
        L.Def("draw_ops", a => DynValue.NewNumber(gwp != null ? gwp.Ops.Count : 0));
        L.Def("kc_drew", a => { gwFlyDrew = true; return DynValue.Nil; });
    }
}
