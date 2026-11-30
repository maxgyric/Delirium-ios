// Water: a map's water surfaces (GMod's water is drawn but has no collider), Delirium's buoyancy for the ragdolls
// in it (nm_agent_set_water: down in it a man floats face up), the hero swimming on GTA V's clips (GtaSwim.cs),
// and the splash going in.
using System.Collections.Generic;
using Delirium.Ragdoll;
using UnityEngine;

public partial class Game
{
    // the surfaces' triangles (world, three points each), found by (x, z) on a grid
    readonly List<Vector3> waterTri = new List<Vector3>();
    readonly Dictionary<long, List<int>> waterCells = new Dictionary<long, List<int>>();
    const float kWaterCell = 4f;
    static long WCell(int x, int z) => ((long)x << 32) ^ (uint)z;

    // a man's hips a moment ago (for the splash) and the water level Delirium was given for him
    readonly Dictionary<Man, float> waterLastY = new Dictionary<Man, float>();
    readonly Dictionary<Man, float> waterGiven = new Dictionary<Man, float>();
    float waterTick;

    // the hero swimming: how far his root is under the surface, kept so his head is just out of it
    bool heroSwim;
    float swimSince;
    Transform heroHead;

    static bool IsWater(Renderer r)
    {
        if (r == null) return false;
        foreach (var m in r.sharedMaterials)
            if (m != null && m.shader != null && m.shader.name == "Hidden/Delirium/Water") return true;
        return false;
    }

    // A map's water mesh (before the map's batching changes its meshes): its level faces kept.
    void WaterAdd(MeshFilter mf)
    {
        var mesh = mf.sharedMesh;
        if (mesh == null || !mesh.isReadable || !IsWater(mf.GetComponent<Renderer>())) return;
        var v = mesh.vertices;
        var t = mesh.triangles;
        var tr = mf.transform;
        int added = 0;
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector3 a = tr.TransformPoint(v[t[i]]), b = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-8f || Mathf.Abs(n.normalized.y) < 0.7f) continue; // a side, not a surface
            int k = waterTri.Count / 3;
            waterTri.Add(a);
            waterTri.Add(b);
            waterTri.Add(c);
            int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / kWaterCell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / kWaterCell);
            int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / kWaterCell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / kWaterCell);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 40000) continue; // (a sea's one huge face: kept, found by scan below)
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!waterCells.TryGetValue(WCell(x, z), out var list)) waterCells[WCell(x, z)] = list = new List<int>();
                    list.Add(k);
                }
            added++;
        }
        if (added > 0) Debug.Log("[Sandbox] water: " + mf.gameObject.name + ", " + added + " faces");
    }

    void WaterClear()
    {
        waterTri.Clear();
        waterCells.Clear();
        waterLastY.Clear();
        waterGiven.Clear();
        heroSwim = false;
    }

    // Is (x, z) over triangle k, and the surface's height there.
    bool WaterOver(int k, float x, float z, out float y)
    {
        Vector3 a = waterTri[k * 3], b = waterTri[k * 3 + 1], c = waterTri[k * 3 + 2];
        float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
        y = 0f;
        if (Mathf.Abs(d) < 1e-9f) return false;
        float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
        float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
        float l3 = 1f - l1 - l2;
        if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) return false;
        y = l1 * a.y + l2 * b.y + l3 * c.y;
        return true;
    }

    /// The surface of the water at p: the nearest one from `below` m under p to `above` m over it; NaN where none.
    public float WaterLevel(Vector3 p, float below = 2.5f, float above = 40f)
    {
        if (waterTri.Count == 0) return float.NaN;
        float best = float.NaN;
        if (waterCells.TryGetValue(WCell(Mathf.FloorToInt(p.x / kWaterCell), Mathf.FloorToInt(p.z / kWaterCell)), out var list))
            foreach (int k in list) Consider(k, p, below, above, ref best);
        if (float.IsNaN(best) && waterTri.Count <= 3 * 64)
            for (int k = 0; k < waterTri.Count / 3; k++) Consider(k, p, below, above, ref best);
        return best;
    }

    void Consider(int k, Vector3 p, float below, float above, ref float best)
    {
        if (!WaterOver(k, p.x, p.z, out float y) || y < p.y - below || y > p.y + above) return;
        if (float.IsNaN(best) || y < best) best = y;
    }

    // The ground under p (the map's colliders), or -infinity.
    static float FloorUnder(Vector3 p, float reach = 40f)
    {
        return Physics.Raycast(p, Vector3.down, out var hit, reach, VrWorldMask(), QueryTriggerInteraction.Ignore) ? hit.point.y : float.NegativeInfinity;
    }

    // A splash where something went in: spray up and out, its sound by how hard.
    void FxSplash(Vector3 at, float speed)
    {
        FxMake();
        float k = Mathf.Clamp01(speed / 8f);
        Play(Sfx.Splash, at, 0.35f + 0.65f * k);
        if (fx == null || fx.Splash == null) return;
        int n = Mathf.RoundToInt((OnQuest ? 10 : 18) * (0.4f + k));
        var white = new Color(0.86f, 0.93f, 1f, 0.6f);
        for (int i = 0; i < n; i++)
        {
            Vector3 out_ = Random.insideUnitCircle;
            Vector3 v = new Vector3(out_.x, 0f, out_.y) * Random.Range(0.6f, 2.2f) + Vector3.up * Random.Range(1.5f, 3.5f + 4f * k);
            Emit(fx.Splash, P(at + new Vector3(out_.x, 0f, out_.y) * 0.25f, v, Random.Range(0.08f, 0.22f) * (0.6f + k), Random.Range(0.5f, 1.1f), white));
        }
        for (int i = 0; i < (OnQuest ? 4 : 8); i++)
        {
            Vector3 out_ = Random.insideUnitCircle.normalized;
            Emit(fx.Dust, P(at + Vector3.up * 0.03f, new Vector3(out_.x, 0.1f, out_.y) * Random.Range(0.6f, 1.4f), Random.Range(0.25f, 0.45f), Random.Range(0.6f, 1.2f), new Color(0.9f, 0.95f, 1f, 0.45f)));
        }
    }

    // Each frame: Delirium's water for every ragdoll over it, and the splashes.
    void WaterUpdate(float dt)
    {
        if (waterTri.Count == 0) return;
        waterTick -= dt;
        bool give = waterTick <= 0f;
        if (give) waterTick = 0.1f;
        foreach (var m in men)
        {
            if (m == null || m.Body == null || m.Body.Hips == null) continue;
            Vector3 h = m.Body.Hips.position;
            float lvl = WaterLevel(h, 1.5f, 30f);
            // going in fast: a splash
            if (waterLastY.TryGetValue(m, out float was) && !float.IsNaN(lvl) && was > lvl + 0.05f && h.y <= lvl + 0.05f && dt > 0f)
            {
                float vy = (was - h.y) / dt;
                if (vy > 1.5f) FxSplash(new Vector3(h.x, lvl, h.z), vy);
            }
            waterLastY[m] = h.y;
            if (!give) continue;
            // the ragdolls: Delirium's buoyancy (one plane each, set as he moves over water)
            if (!waterGiven.TryGetValue(m, out float g) || !SameLevel(g, lvl))
            {
                if (nm.SetWater(m.Body.transform, lvl)) waterGiven[m] = lvl;
                else waterGiven.Remove(m); // (not a ragdoll now: given again when he is)
            }
        }
    }

    static bool SameLevel(float a, float b) => (float.IsNaN(a) && float.IsNaN(b)) || Mathf.Abs(a - b) < 0.02f;

    // Deep water under a falling hero: he goes in and swims, not a high fall's ragdoll.
    bool WaterBelow(Vector3 p, float within)
    {
        float lvl = WaterLevel(p, within, 0.5f);
        return !float.IsNaN(lvl) && lvl - FloorUnder(new Vector3(p.x, lvl + 0.05f, p.z)) > 1.4f;
    }

    // The hero in deep water: GTA V's swimming. True while he swims (Walk does nothing else then).
    bool SwimWalk(float dt)
    {
        if (heroNoclip || waterTri.Count == 0 || hero == null) { heroSwim = false; return false; }
        float lvl = WaterLevel(heroPos + Vector3.up * 0.9f, 2.5f, 30f);
        if (float.IsNaN(lvl)) { heroSwim = false; return false; }
        float depth = lvl - FloorUnder(new Vector3(heroPos.x, lvl + 0.05f, heroPos.z));
        if (!heroSwim)
        {
            // in only where it's deep and he's down in it (not on a bridge over it; falling in: once his feet are in)
            if (depth < 1.45f || heroPos.y > lvl - (heroGround ? 1.0f : 0.3f)) return false;
            heroSwim = true;
            swimSince = Time.time;
            act = null;
            mel = null;
            heroAim = false;
            heroJumped = false;
            if (heroVy < -2f) FxSplash(new Vector3(heroPos.x, lvl, heroPos.z), -heroVy);
            heroVel = new Vector3(heroVel.x, 0f, heroVel.z) * 0.5f;
        }
        else if (depth < 1.2f)
        {
            // shallow enough to stand: walking again
            heroSwim = false;
            return false;
        }

        // out at an edge: Jump by a ledge climbs out (GTA V's climb)
        if (hJumpReq)
        {
            hJumpReq = false;
            if (TryClimb()) { heroSwim = false; return true; }
        }

        // the stick swims (slowly), Sprint held or tapped swims fast; the water slows every start, stop and turn
        SwimSpeeds(out float slow, out float fast);
        float mag = Mathf.Clamp01(hStick.magnitude);
        Vector3 wish = Quaternion.Euler(0f, hCamYaw, 0f) * new Vector3(hStick.x, 0f, hStick.y);
        sprintPower = Mathf.Max(0f, sprintPower - dt * 0.55f);
        bool quick = heroSprint || sprintPower > 0.5f;
        float target = mag < 0.12f ? 0f : quick ? fast : slow * Mathf.Clamp(mag / 0.7f, 0.5f, 1f);
        // he turns to where the stick points (briskly, eased), and swims the way he faces: the water slows his speed,
        // not his turning (turning the speed itself round took ages)
        Vector3 flat = new Vector3(heroVel.x, 0f, heroVel.z);
        float speed = flat.magnitude;
        if (vrOn) heroYaw = Mathf.MoveTowardsAngle(heroYaw, hCamYaw, 360f * dt);
        else if (target > 0f && wish.sqrMagnitude > 1e-6f)
        {
            float wy = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
            float off = Mathf.DeltaAngle(heroYaw, wy);
            float rate = Mathf.Clamp(off * 6f, -300f, 300f);
            heroYaw += rate * dt;
            // a sharp turn costs some speed
            speed *= Mathf.Lerp(1f, 0.97f, Mathf.InverseLerp(45f, 150f, Mathf.Abs(off)));
        }
        heroYawVel = 0f;
        speed = Mathf.MoveTowards(speed, target, (target > speed ? 1.8f : 1.4f) * dt);
        Vector3 fwd = Quaternion.Euler(0f, heroYaw, 0f) * Vector3.forward;
        // a little of the old way left (a drift), most of it the way he faces
        flat = Vector3.Lerp(flat.sqrMagnitude > 1e-6f ? flat.normalized * speed : fwd * speed, fwd * speed, Mathf.Min(1f, dt * 6f));
        heroVel = flat;

        // up and down: his head kept just out of the water, bobbing (whatever height the clip swims him at)
        if (heroHead == null) heroHead = hero.Body.Bone("Head");
        float headUp = heroHead != null ? heroHead.position.y - heroPos.y : 1.55f;
        if (headUp < 0.3f || headUp > 2.2f) headUp = 1.55f;
        float wantY = lvl + 0.12f + Mathf.Sin((Time.time - swimSince) * 2.2f) * 0.025f - headUp;
        float dy = (wantY - heroPos.y) * Mathf.Min(1f, dt * (Time.time - swimSince < 0.6f ? 2.5f : 5f));
        heroVy = 0f;
        heroGround = false;
        heroAir = 0f;
        heroFallFrom = heroPos.y;

        var cc = HeroMover();
        PlaceMover();
        cc.Move(flat * dt + Vector3.up * dy);
        Vector3 moved = cc.transform.position - heroPos;
        heroPos = cc.transform.position;
        Vector3 real = new Vector3(moved.x, 0f, moved.z) / Mathf.Max(dt, 1e-4f);
        if (real.magnitude < heroVel.magnitude) heroVel = real; // a wall in the way
        heroIntent = heroVelSlid = heroVel;
        return true;
    }

    // The relaxed swim's speed and the sprint's (their clips', else GTA V's usual)
    static void SwimSpeeds(out float slow, out float fast)
    {
        slow = 1.2f;
        fast = 2.2f;
        if (GtaAnim.Swim[1].Ok && GtaAnim.Swim[1].Speed > 0.3f) slow = GtaAnim.Swim[1].Speed;
        if (GtaAnim.Swim[2].Ok && GtaAnim.Swim[2].Speed > slow + 0.2f) fast = GtaAnim.Swim[2].Speed;
        else fast = Mathf.Max(fast, slow + 0.8f);
    }

    // His clip while he swims: treading water, swimming, swimming fast (else the fall's, if the addon has none).
    GtaAnim.Clip SwimClip(out float rate)
    {
        float sp = new Vector3(heroVel.x, 0f, heroVel.z).magnitude;
        SwimSpeeds(out float slow, out float fast);
        var c = sp < 0.25f ? GtaAnim.Swim[0] : sp > (slow + fast) * 0.5f ? GtaAnim.Swim[2] : GtaAnim.Swim[1];
        rate = 1f / Mathf.Max(0.05f, c.Dur);
        if (c != GtaAnim.Swim[0])
        {
            float nominal = c == GtaAnim.Swim[2] ? fast : slow;
            rate *= Mathf.Clamp(sp / nominal, 0.6f, 1.5f);
        }
        return c;
    }
}
