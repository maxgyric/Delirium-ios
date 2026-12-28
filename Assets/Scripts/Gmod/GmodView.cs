// First person with a Garry's Mod weapon, as Garry's Mod draws it: only the view model (the addon's animated gun, every
// part of it moving) and the hands on it, in the view model's own lens, over the world; none of your own body (it still
// casts its shadow). Where the view model is comes from the Lua (gmod_view.lua.txt: the weapon's own
// GetViewModelPosition and CalcViewModelView over Source's sway and bob). Then the order of a frame's drawing: each of
// Garry's Mod's drawing hooks run and put where the camera draws it (GmodRender.cs).
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Rendering;

public partial class Game
{
    int gwVmEnt = -1;                    // the view model's entity
    Matrix4x4 gwVmRoot = Matrix4x4.identity;
    bool gwVmFlip, gwVmShown;
    string gwVmModel;
    bool gwUseHands = true;
    int gwVmWant;                        // (frames it's been waited for)

    GwRig GwVmRig() => gwVmEnt >= 0 ? GwRigOf(gwVmEnt) : null;
    bool GwVmHere() { var r = GwVmRig(); return r?.M != null && r.M.State == 1; }

    // just before the main camera draws: everything's where it'll be this frame
    sealed class GwBeforeView : MonoBehaviour
    {
        public Game G;
        void OnPreCull()
        {
            if (G == null) return;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            G.GwDrawFrame();
            G.partTicks[(int)Cost.GMod] += System.Diagnostics.Stopwatch.GetTimestamp() - from;
        }
    }
    GwBeforeView gwBefore;

    void GwDrawFrame()
    {
        bool on = gw != null && gwListed && gwState == 2;
        if (!on) { if (gwCbOn) { GwCbClear(); GwCbAttach(false); } GwBodyShown(true); GwFog(false); return; }
        GwTexturesUpdate();
        GwWorldUpdate();
        bool fp = GwFirstPerson;
        // (the bullet's camera: he's there to be seen once it's gone from beside him)
        GwBodyShown(!fp || kcOn == 2 || (kcOn == 1 && kcT > kcLen * 0.35f));
        if (kcOn != 0) fp = false;
        GwFog(!vrOn);
        GwLightLook();
        GwLampsUpdate(Time.deltaTime);
        if (vrOn) { GwCbAttach(false); GwWorldHooks(); GwPlainDraw(gwpSolid); GwPlainDraw(gwpWorld); return; }
        if (cam.targetTexture == null) View(); // (into a picture: the shapes' lens is made for one)
        if (cam.targetTexture == null) return;
        GwCbAttach(true);
        var size = new Vector2(cam.targetTexture.width, cam.targetTexture.height);
        var home = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        GwWorldHooks();
        // the view model, its hands, what the weapon draws on them
        gwpGun.Clear();
        gwpDepth.Clear();
        gwVmShown = false;
        if (fp && gwWeaponEnt >= 0)
        {
            gwp = gwpGun;
            GwRenderReset();
            gwrLens = GwLens.Gun;
            gw.Call("__gmod_vm_draw", gwWeaponEnt, gwVmEnt);
            foreach (var o in gwpGun.Ops) if (o.Do == GwDo.Model) gwpDepth.Ops.Add(o);
        }
        // the screen: its effects, then the HUD
        gwpScreen.Clear();
        gwpHud.Clear();
        if (kcOn == 0) // (no scope, no HUD over the bullet's camera)
        {
            gwp = gwpScreen; GwRenderReset();
            gw.Call("__gmod_phase", "screen", gwWeaponEnt);
            gwp = gwpHud; GwRenderReset();
            gwrLens = GwLens.Flat;
            var own = gw.Call("__gmod_phase", "hud", gwWeaponEnt);
            gwOwnCrosshair = own != null && own.CastToBool();
        }
        gwp = null;
        GwRecord(gwpSky, home, size);
        GwRecord(gwpSolid, home, size);
        GwRecord(gwpWorld, home, size);
        GwRecord(gwpGun, home, size);
        GwRecord(gwpDepth, home, size, true);
    }
    // the world's hooks, as the client: each frame while they're quick; heavy ones every second or third, what they drew
    // last still there between, so the game keeps its frame rate
    void GwWorldHooks()
    {
        if (gwDrawSkip > 0) { gwDrawSkip--; return; }
        float t0 = Time.realtimeSinceStartup;
        gwpSky.Clear(); gwpSolid.Clear(); gwpWorld.Clear();
        gwp = gwpSky; GwRenderReset(); gwrLens = GwLens.Sky;
        gw.Call("__gmod_phase", "sky", gwWeaponEnt);
        gwp = gwpSolid; GwRenderReset();
        gw.Call("__gmod_phase", "solid", gwWeaponEnt);
        gwp = gwpWorld; GwRenderReset();
        gw.Call("__gmod_phase", "world", gwWeaponEnt);
        GwTrailsDraw();
        GwParticlesDraw();
        gwp = null;
        float ms = (Time.realtimeSinceStartup - t0) * 1000f;
        gwDrawMs = Mathf.Lerp(gwDrawMs, ms, 0.1f);
        gwDrawSkip = ms > 7f ? Mathf.Min(2, Mathf.FloorToInt(ms / 7f)) : 0;
    }
    int gwDrawSkip;
    float gwDrawMs;
    void GwCbClear() { foreach (var p in new[] { gwpSky, gwpSolid, gwpWorld, gwpGun, gwpDepth, gwpScreen, gwpHud }) { p.Clear(); p.Cb?.Clear(); } }

    // ------------------------------------------------------------------ your body out of the way
    // in first person he isn't drawn (his gun neither): only their shadows are. Looked over again now and then: a hat, a
    // wound, a gun put in his hand since
    readonly Dictionary<Renderer, ShadowCastingMode> gwBodyWas = new Dictionary<Renderer, ShadowCastingMode>();
    Transform gwBodyOf;
    float gwBodyLook;
    void GwBodyShown(bool shown)
    {
        var body = hero != null && hero.Body != null ? hero.Body.transform : null;
        if (shown || body != gwBodyOf)
        {
            if (gwBodyWas.Count > 0) { foreach (var kv in gwBodyWas) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value; gwBodyWas.Clear(); GwBodyOffBack(); }
            gwBodyOf = null;
            if (shown) return;
        }
        if (body == null) return;
        if (gwBodyOf == body && Time.unscaledTime - gwBodyLook < 0.25f) return;
        gwBodyOf = body;
        gwBodyLook = Time.unscaledTime;
        foreach (var r in body.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            gwBodyWas[r] = r.shadowCastingMode;
            // (one that never cast a shadow has nothing left to show)
            if (r.shadowCastingMode == ShadowCastingMode.Off) { if (r.forceRenderingOff) gwBodyWas.Remove(r); else { r.forceRenderingOff = true; gwBodyOff.Add(r); } }
            else r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }
    readonly List<Renderer> gwBodyOff = new List<Renderer>();
    void GwBodyOffBack() { foreach (var r in gwBodyOff) if (r != null) r.forceRenderingOff = false; gwBodyOff.Clear(); }

    // ------------------------------------------------------------------ the eye
    float gwFpEyeH;
    int gwFpEyeFrame = -1;
    // over his feet at his eyes' height (Source's: 64 units up; his own size's), smoothed: no shake from his walk
    Vector3 GwFpEye()
    {
        var head = hero.Body.Bone("Head");
        var root = hero.Body.transform.position;
        float h = Mathf.Clamp((head != null ? head.position.y - root.y : 1.55f) + 0.08f, 0.6f, 2.4f);
        if (gwFpEyeFrame != Time.frameCount)
        {
            gwFpEyeFrame = Time.frameCount;
            gwFpEyeH = gwFpEyeH <= 0f || Mathf.Abs(gwFpEyeH - h) > 0.8f ? h : Mathf.Lerp(gwFpEyeH, h, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
        }
        return root + Vector3.up * gwFpEyeH;
    }
    void GwFirstPersonCamera(Quaternion turn)
    {
        if (!GwFirstPerson || hero == null || hero.Body == null) return;
        turn = turn * Quaternion.Euler(gwPunch.x, -gwPunch.y, -gwPunch.z); // (ViewPunch's: Source's pitch, yaw, roll)
        cam.transform.SetPositionAndRotation(GwFpEye(), turn);
        if (cam.nearClipPlane > 0.03f) cam.nearClipPlane = 0.03f;
        GwCalcView();
    }
    // Source's view punch: a kick that springs back (CGameMovement::DecayPunchAngle)
    Vector3 gwPunch, gwPunchV;
    void GwPunchUpdate(float dt)
    {
        if (gwPunch.sqrMagnitude < 1e-6f && gwPunchV.sqrMagnitude < 1e-5f) { gwPunch = gwPunchV = Vector3.zero; return; }
        for (int i = 0; i < 4; i++)
        {
            float h = dt * 0.25f;
            gwPunch += gwPunchV * h;
            gwPunchV *= Mathf.Max(0f, 1f - 9f * h);
            gwPunchV -= gwPunch * Mathf.Clamp(65f * h, 0f, 2f);
        }
        gwPunch = new Vector3(Mathf.Clamp(gwPunch.x, -89f, 89f), Mathf.Clamp(gwPunch.y, -179f, 179f), Mathf.Clamp(gwPunch.z, -89f, 89f));
    }

    // ------------------------------------------------------------------ the view model's place
    // from its own lens to the world's: where a point on it is seen (what an effect at its muzzle needs)
    Vector3 GwFromGunLens(Vector3 p)
    {
        var c = cam.transform;
        Vector3 d = p - c.position;
        float k = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(gwGunFov * 0.5f * Mathf.Deg2Rad);
        return c.position + c.forward * Vector3.Dot(d, c.forward) + c.right * (Vector3.Dot(d, c.right) * k) + c.up * (Vector3.Dot(d, c.up) * k);
    }
    // where its shots leave it, in the world's lens; false: not in first person
    bool GwVmMuzzle(out Vector3 at, out Vector3 fwd)
    {
        at = cam.transform.position; fwd = cam.transform.forward;
        if (!GwFirstPerson) return false;
        var r = GwVmRig();
        Vector3 p = at + cam.transform.forward * 0.62f + cam.transform.right * 0.13f - cam.transform.up * 0.1f;
        if (r?.M != null && r.M.State == 1)
        {
            int k = -1;
            var gun = kGuns[weapon % kGuns.Length];
            for (int i = 0; i < r.M.Attach.Length && k < 0; i++) { string n = r.M.Attach[i].name.ToLowerInvariant(); if (n == "muzzle" || n == "muzzle_flash" || n == "muzzle_r") k = i; }
            if (int.TryParse(gun.MuzzleName ?? "1", out int own) && own >= 1 && own <= r.M.Attach.Length && k < 0) k = own - 1;
            if (GwAttach(r, k, out var m)) { Vector3 q = m.GetColumn(3); p = FromSrc(q.x, q.y, q.z); if (gwVmFlip) p = GwMirror(p); }
        }
        else if (gwOwnGun != null) p = gwOwnMuzzle;
        at = GwFromGunLens(p);
        return true;
    }
    Vector3 GwMirror(Vector3 p) { var c = cam.transform; return p - c.right * (2f * Vector3.Dot(p - c.position, c.right)); }

    // ------------------------------------------------------------------ a gun whose view model isn't here
    // Garry's Mod's own (HL2's c_shotgun...) aren't on a phone: the gun as the game has it, held by the hands, kicking,
    // reloading, drawn and put away in time with what the Lua plays
    sealed class GwOwnGun { public Mesh Mesh; public GwMat[] Mats; public GameObject Of; public int Kids; public float Len; }
    GwOwnGun gwOwnGun;
    Vector3 gwOwnMuzzle;
    Matrix4x4 gwOwnAtSrc = Matrix4x4.identity;
    float gwOwnKick, gwOwnKickV, gwOwnAt = -9f, gwOwnDur = 1f;
    string gwOwnAct = "";
    void GwOwnPlay(string act, float dur)
    {
        gwOwnAct = act ?? ""; gwOwnAt = Time.time; gwOwnDur = Mathf.Max(0.05f, dur);
        if (gwOwnAct.Contains("ATTACK") || gwOwnAct.Contains("RECOIL")) gwOwnKickV += 26f;
    }
    void GwOwnGunMake()
    {
        if (gunModel == null) { gwOwnGun = null; return; }
        var parts = gunModel.GetComponentsInChildren<MeshFilter>();
        if (gwOwnGun != null && gwOwnGun.Of == gunModel && gwOwnGun.Kids == parts.Length) return;
        if (gwOwnGun?.Mesh != null) Destroy(gwOwnGun.Mesh);
        gwOwnGun = null;
        if (parts.Length == 0) return;
        var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var subs = new List<List<int>>(); var mats = new List<GwMat>(); var of = new List<Material>();
        float far = 0f;
        foreach (var f in parts)
        {
            var mesh = f.sharedMesh;
            var r = f.GetComponent<Renderer>();
            if (mesh == null || r == null || !mesh.isReadable) continue;
            var m = gunModel.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            int o = V.Count;
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(v[i]), q = n.Length > i ? m.MultiplyVector(n[i]).normalized : Vector3.up;
                far = Mathf.Max(far, p.x);
                // (the gun's: +x its barrel, +y its top, metres; the view model's: x ahead, y left, z up, inches)
                V.Add(new Vector3(p.x, p.z, p.y) / kSrc); N.Add(new Vector3(q.x, q.z, q.y)); U.Add(uv.Length > i ? new Vector2(uv[i].x, 1f - uv[i].y) : Vector2.zero);
            }
            var look = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var u = s < look.Length ? look[s] : look.Length > 0 ? look[0] : null;
                int k = of.IndexOf(u);
                if (k < 0) { k = of.Count; of.Add(u); mats.Add(GwHandLook(u)); subs.Add(new List<int>()); }
                foreach (int t in mesh.GetTriangles(s)) subs[k].Add(o + t);
            }
        }
        if (V.Count == 0) return;
        var g = new Mesh { name = "GMod own gun", indexFormat = V.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        var B = new List<Vector3>(new Vector3[V.Count]); var W = new List<Vector3>(V.Count);
        for (int i = 0; i < V.Count; i++) W.Add(new Vector3(1f, 0f, 0f));
        g.SetVertices(V); g.SetNormals(N); g.SetUVs(0, U); g.SetUVs(1, B); g.SetUVs(2, W);
        g.subMeshCount = subs.Count;
        for (int i = 0; i < subs.Count; i++) g.SetTriangles(subs[i], i, false);
        g.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
        gwOwnGun = new GwOwnGun { Mesh = g, Mats = mats.ToArray(), Of = gunModel, Kids = parts.Length, Len = far / kSrc };
    }
    void GwOwnGunDraw(Matrix4x4 root, bool flip)
    {
        GwOwnGunMake();
        float dt = Time.deltaTime, t = Mathf.Clamp01((Time.time - gwOwnAt) / gwOwnDur);
        gwOwnKickV += (-gwOwnKick * 260f - gwOwnKickV * 20f) * Mathf.Min(dt, 0.03f);
        gwOwnKick += gwOwnKickV * Mathf.Min(dt, 0.03f);
        var gun = kGuns[weapon % kGuns.Length];
        bool lng = gun.Long;
        float dip = 0f, tilt = 0f, off = 0f;
        if (gwOwnAct.Contains("RELOAD")) { float k = Mathf.Sin(Mathf.PI * t); k = Mathf.Min(1f, k * 1.6f); dip = 3.2f * k; tilt = 26f * k; off = k; }
        else if (gwOwnAct.Contains("DRAW") || gwOwnAct.Contains("DEPLOY")) dip = 11f * (1f - Mathf.SmoothStep(0f, 1f, t));
        else if (gwOwnAct.Contains("HOLSTER")) dip = 11f * Mathf.SmoothStep(0f, 1f, t);
        else if (gwOwnAct.Contains("PUMP")) off = 0.45f * Mathf.Sin(Mathf.PI * t);
        // the grip's place: a long gun at the shoulder, a pistol out ahead
        Vector3 at = lng ? new Vector3(10.5f, -5.2f, -6.4f) : new Vector3(17f, -4.2f, -5.6f);
        at += new Vector3(-gwOwnKick * 1.6f, 0f, gwOwnKick * 0.25f - dip);
        var m = GwBasis(at, Vector3.right, Vector3.up, Vector3.forward) * Matrix4x4.Rotate(Quaternion.Euler(tilt, dip * 1.6f - gwOwnKick * 5f, 0f));
        if (gwOwnGun != null)
        {
            var d = GwDrawnNew();
            d.Tint = new Color(gwrModul.x, gwrModul.y, gwrModul.z, gwrBlend);
            GwDrawnState(d, flip);
            var skin = GwVmRig();
            var mats = gwOwnGun.Mats;
            if (skin != null && (skin.Over != null || skin.Sub.Count > 0)) // (what the Lua paints the view model with)
            {
                GwMat one = skin.Over;
                foreach (var kv in skin.Sub) if (one == null) one = kv.Value;
                mats = new GwMat[mats.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = one;
            }
            var h = new GwHandSkin { Mesh = gwOwnGun.Mesh, Mats = mats };
            GwBoneRows(h.Rows, 0, kToUnity * root * m);
            d.Hands = new[] { h };
            gwp.Ops.Add(new GwOp { Do = GwDo.Model, Model = d, S = d.S });
            gwOwnAtSrc = root * m * Matrix4x4.Translate(new Vector3(gwOwnGun.Len, 0f, 1.4f));
            gwOwnMuzzle = (kToUnity * root * m).MultiplyPoint3x4(new Vector3(gwOwnGun.Len, 0f, 1.4f));
        }
        if (!gwUseHands) return;
        Vector3 P(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
        Vector3 V(float x, float y, float z) => m.MultiplyVector(new Vector3(x, y, z));
        GwGrip(1, P(-3.1f, -0.75f, -1.3f), V(0.97f, 0.2f, -0.12f), V(-0.12f, 0.15f, 1f), new Vector3(-5f, -8.5f, -13f), 0.95f, 1f);
        if (lng) GwGrip(0, P(Mathf.Clamp(gwOwnGun != null ? gwOwnGun.Len * 0.52f : 12f, 9f, 15f) - 3f - off * 6f, 1.3f, -1.6f - off * 3f), V(0.86f, -0.42f, 0.25f), V(-0.3f, 0.1f, 0.95f), new Vector3(-4f, 8f, -13f), 0.7f, 0f);
        else GwGrip(0, P(-2.6f, 1.5f, -2.2f - off * 5f), V(0.93f, -0.34f, 0.05f), V(0f, 0.2f, 1f), new Vector3(-4f, 8f, -13f), 0.8f, 0f);
        GwHandsDraw(root, flip);
    }

    // ------------------------------------------------------------------ what the Lua asks
    void GwViewHost(GmodLua L)
    {
        DynValue Nil = DynValue.Nil;
        DynValue N(double d) => DynValue.NewNumber(d);
        L.Def("vm_ent", a => { gwVmEnt = (int)D(a[0], -1); return Nil; });
        // the weapon's view model: (path, uses hands). Its own, else a stand-in's list of sequences
        L.Def("vm_set", a =>
        {
            if (!OnMain) return Nil;
            string p = GwMdlKey(a[0].CastToString());
            gwUseHands = a[1].CastToBool();
            var r = GwRigOf(gwVmEnt, true);
            if (gwVmModel != p || r.M == null) { gwVmModel = p; r.M = GwMdlOf(p); r.Seq = 0; r.From = -1; r.Group = null; r.Pose = null; r.PoseFrame = -1; r.Moved = null; r.Sub.Clear(); r.Over = null; r.Color = Vector3.one; r.Alpha = 1f; r.Skin = 0; r.Start = Time.time; r.Rate = 1f; r.Hold = -1f; r.Cycle0 = 0f; }
            return Nil;
        });
        L.Def("vm_state", a => { var r = GwVmRig(); return N(r?.M == null ? 2 : r.M.State); }); // (0 being read, 1 here, 2 not to be had)
        L.Def("vm_own", a => { GwOwnPlay(a[0].CastToString(), (float)D(a[1], 0.3)); return Nil; });
        // drawn: (pos, ang, fov at 4:3, flipped, hidden)
        L.Def("vm_draw", a =>
        {
            GVec p = GmodMath.Vec(a[0]); var an = GmodMath.Ang(a[1]);
            if (gwp == null || p == null || an == null) return DynValue.False;
            gwGunFov = Mathf.Clamp(2f * Mathf.Atan(Mathf.Tan(Mathf.Clamp((float)D(a[2], 54), 5f, 160f) * 0.5f * Mathf.Deg2Rad) * 0.75f) * Mathf.Rad2Deg, 3f, 140f);
            gwVmRoot = GwRoot(Uv(p), Ua(an));
            gwVmFlip = a[3].CastToBool();
            var r = GwVmRig();
            if (r != null) r.Root = gwVmRoot;
            if (a[4].CastToBool()) return DynValue.False;
            gwVmShown = true;
            var root = gwVmFlip ? GwFlipRoot(gwVmRoot) : gwVmRoot;
            if (r?.M != null && r.M.State == 1)
            {
                bool drew = GwDrawRig(r, root, gwVmEnt, gwVmFlip);
                r.Root = gwVmRoot;
                return DynValue.NewBoolean(drew);
            }
            if (r?.M == null || r.M.State == 2) { GwOwnGunDraw(root, gwVmFlip); return DynValue.True; }
            return DynValue.False; // (still being read)
        });
        L.Def("vm_hands", a =>
        {
            var r = GwVmRig();
            if (gwp == null || r?.M == null || r.M.State != 1 || !gwUseHands || !GwArmsFrom(r)) return Nil;
            GwHandsDraw(gwVmFlip ? GwFlipRoot(gwVmRoot) : gwVmRoot, gwVmFlip);
            return Nil;
        });
        // a place on it in the world's lens (vm:GetAttachment gives those)
        L.Def("vm_lens", a =>
        {
            var p = GmodMath.Vec(a[0]);
            if (p == null || cam == null) return a[0];
            Vector3 w = FromSrc(p.X, p.Y, p.Z);
            if (gwVmFlip) w = GwMirror(w);
            var s = ToSrc(a[1].CastToBool() ? w : GwFromGunLens(w));
            return GmodMath.V(s.x, s.y, s.z);
        });
        L.Def("fp", a => DynValue.NewBoolean(OnMain && GwFirstPerson));
        L.Def("ply_speed", a => { if (!OnMain) return N(0); var v = GwVel(gwPlayer); return DynValue.NewTuple(N(new Vector3(v.x, 0f, v.z).magnitude / kSrc), DynValue.NewBoolean(!heroOn || heroGround)); });
    }
    // mirrored left to right about the eye (ViewModelFlip: a left-handed model held right)
    Matrix4x4 GwFlipRoot(Matrix4x4 root)
    {
        var c = cam.transform;
        Vector3 e = ToSrc(c.position), r = DirToSrc(c.right);
        var m = Matrix4x4.identity;
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i, j] = (i == j ? 1f : 0f) - 2f * r[i] * r[j];
        float k = 2f * Vector3.Dot(e, r);
        m[0, 3] = k * r.x; m[1, 3] = k * r.y; m[2, 3] = k * r.z;
        return m * root;
    }
}
