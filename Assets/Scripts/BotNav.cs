// Hostile men finding their way (the user: on a GMod map's thin bridges they ran straight at you and fell off).
// A navmesh baked at run time round where they are (Unity's NavMeshBuilder over the map's colliders, in the
// background, again once they've gone well away from it), a path to you along it, and a ledge guard: he never walks
// off a drop he didn't mean to.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public partial class Game
{
    NavMeshData navData;
    NavMeshDataInstance navInst;
    AsyncOperation navOp;
    Vector3 navCentre;
    float navNext;
    bool navReady;
    readonly List<NavMeshBuildSource> navSources = new List<NavMeshBuildSource>();
    static readonly Vector3 kNavSize = new Vector3(90f, 50f, 90f);

    static NavMeshBuildSettings NavSettings()
    {
        var s = NavMesh.GetSettingsByID(0);
        s.agentRadius = 0.3f;
        s.agentHeight = 1.8f;
        s.agentClimb = 0.45f;
        s.agentSlope = 50f;
        s.overrideVoxelSize = true;
        s.voxelSize = 0.12f; // (a 1 m bridge: plenty of cells)
        s.minRegionArea = 1f;
        return s;
    }

    // The navmesh round the hostile men and you: baked once there's one, again once they've gone 25 m from it.
    void NavUpdate()
    {
        if (bots.Count == 0 || mapRoot == null) return;
        if (navOp != null)
        {
            if (!navOp.isDone) return;
            navOp = null;
            if (!navReady) Debug.Log("[Sandbox] hostile men's navmesh ready round " + navCentre);
            navReady = true;
        }
        if (Time.time < navNext) return;
        Vector3 c = Vector3.zero;
        int n = 0;
        foreach (var b in bots) { c += b.Pos; n++; }
        var t = BotQuarry();
        if (t != null) { c += Where(t); n++; }
        c /= Mathf.Max(1, n);
        if (navData != null && (c - navCentre).magnitude < 25f) return;
        navNext = Time.time + 2f;
        navCentre = c;
        var bounds = new Bounds(c, kNavSize);
        navSources.Clear();
        NavMeshBuilder.CollectSources(bounds, VrWorldMask(), NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), navSources);
        // the map only: not the men, nor what moves
        navSources.RemoveAll(s =>
        {
            var comp = s.component;
            if (comp == null) return false;
            if (comp.GetComponentInParent<Mannequin>() != null) return true;
            var col = comp as Collider;
            return col != null && col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic;
        });
        if (navData == null)
        {
            navData = new NavMeshData(0);
            navInst = NavMesh.AddNavMeshData(navData);
        }
        navOp = NavMeshBuilder.UpdateNavMeshDataAsync(navData, NavSettings(), navSources, bounds);
    }

    void NavClear()
    {
        if (navInst.valid) navInst.Remove();
        navData = null;
        navReady = false;
        navOp = null;
        navNext = 0f;
        foreach (var b in bots) b.Corners = null;
    }

    // Which way he goes to get to `target`: along the path (its next corner), or straight there when there's none
    // yet (no navmesh, off it) or he's at the end of a path that stops short (then he climbs, as before).
    Vector3 BotWay(Bot b, Vector3 target, Vector3 straight)
    {
        if (!navReady) return straight;
        if (Time.time >= b.PathNext)
        {
            b.PathNext = Time.time + 0.35f;
            b.Corners = null;
            if (b.Path == null) b.Path = new NavMeshPath();
            if (NavMesh.SamplePosition(b.Pos, out var hs, 1.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(target, out var ht, 3f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(hs.position, ht.position, NavMesh.AllAreas, b.Path) && b.Path.status != NavMeshPathStatus.PathInvalid && b.Path.corners.Length >= 2)
            {
                b.Corners = b.Path.corners;
                b.CornerI = 1;
                b.PathPartial = b.Path.status == NavMeshPathStatus.PathPartial;
            }
        }
        if (b.Corners == null) return straight;
        while (b.CornerI < b.Corners.Length - 1 && Flat(b.Corners[b.CornerI] - b.Pos).magnitude < 0.45f) b.CornerI++;
        Vector3 to = Flat(b.Corners[b.CornerI] - b.Pos);
        if (to.magnitude < 0.3f) return b.PathPartial ? straight : Vector3.zero;
        return to.normalized;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // No walking off a drop: the ground half a metre ahead, no more than 2 m down.
    bool BotLedge(Bot b, Vector3 step)
    {
        if (b.VelY != 0f || step.sqrMagnitude < 1e-8f) return false;
        Vector3 ahead = b.Pos + step.normalized * 0.45f + Vector3.up * 0.6f;
        return !Physics.Raycast(ahead, Vector3.down, 2.6f, VrWorldMask(), QueryTriggerInteraction.Ignore);
    }
}
