// The rest of what Garry's Mod's Lua asks of the sandbox: the keys and the view's turn as an addon's command hooks see
// them, the view punch, walking speeds, a music channel (sound.PlayFile), an addon's files as bytes, the world's fog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.Rendering;

public partial class Game
{
    // the view model's animations read before the weapon's given (its Deploy asks how long they are)
    string gwPrepWant;
    float gwPrepAt;
    bool GwVmRead(Gun gun)
    {
        if (gwPrepWant != gun.Swep) { gwPrepWant = gun.Swep; gwPrepAt = Time.realtimeSinceStartup; }
        var m = GwMdlOf(gun.ViewModel);
        return m == null || m.State != 0 || Time.realtimeSinceStartup - gwPrepAt > 8f;
    }

    // the camera as the weapon or an addon would have it (CalcView, TranslateFOV)
    float gwCalcK = 1f;
    void GwCalcView()
    {
        gwCalcK = 1f;
        if (!GwArmed) return;
        float fov = GwFovNow();
        var p = ToSrc(cam.transform.position);
        var a = SrcAngles(DirToSrc(cam.transform.forward), DirToSrc(cam.transform.up));
        var r = gw.Call("__gmod_calcview", gwWeaponEnt, GmodMath.V(p.x, p.y, p.z), GmodMath.A(a.x, a.y, a.z), fov);
        if (r == null || r.Type != DataType.Tuple || r.Tuple.Length < 3) return;
        GVec q = GmodMath.Vec(r.Tuple[0]); var b = GmodMath.Ang(r.Tuple[1]);
        if (q != null && b != null)
        {
            SrcAxes(Ua(b), out Vector3 f, out _, out Vector3 u);
            Vector3 at = FromSrc(q.X, q.Y, q.Z), fw = DirFromSrc(f.x, f.y, f.z), up = DirFromSrc(u.x, u.y, u.z);
            if ((at - cam.transform.position).sqrMagnitude < 100f && fw.sqrMagnitude > 0.5f) cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fw, up));
        }
        float g = (float)D(r.Tuple[2], fov);
        if (g > 1f && g < 179f) gwCalcK = g / fov;
    }
    float GwFovNow()
    {
        if (gwFov <= 0f) return 75f;
        float k = gwFovDur > 0f ? Mathf.Clamp01((Time.time - gwFovT0) / gwFovDur) : 1f;
        return Mathf.Lerp(gwFovFrom > 0f ? gwFovFrom : 75f, gwFov, k);
    }
    float GwCalcFov(float fov) => GwFirstPerson && GwArmed ? Mathf.Clamp(fov * gwCalcK, 2f, 130f) : fov;

    // the world's fog as a SetupWorldFog hook has it; the sandbox's own back after
    bool gwFogOn, gwFogWas; FogMode gwFogMode; float gwFogFrom, gwFogTo, gwFogDens; Color gwFogCol;
    void GwFog(bool on)
    {
        var r = on ? gw.Call("__gmod_fog") : null;
        if (r == null || r.Type != DataType.Tuple)
        {
            if (!gwFogOn) return;
            gwFogOn = false;
            RenderSettings.fog = gwFogWas; RenderSettings.fogMode = gwFogMode; RenderSettings.fogStartDistance = gwFogFrom; RenderSettings.fogEndDistance = gwFogTo; RenderSettings.fogDensity = gwFogDens; RenderSettings.fogColor = gwFogCol;
            return;
        }
        if (!gwFogOn)
        {
            gwFogOn = true;
            gwFogWas = RenderSettings.fog; gwFogMode = RenderSettings.fogMode; gwFogFrom = RenderSettings.fogStartDistance; gwFogTo = RenderSettings.fogEndDistance; gwFogDens = RenderSettings.fogDensity; gwFogCol = RenderSettings.fogColor;
        }
        float N(int i, float d) => (float)D(i < r.Tuple.Length ? r.Tuple[i] : DynValue.Nil, d);
        float dens = Mathf.Clamp(N(2, 1f), 0.02f, 1f), from = N(0, 0f) * kSrc, to = N(1, 3000f) * kSrc;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = from;
        RenderSettings.fogEndDistance = Mathf.Max(from + 0.1f, from + (to - from) / dens);
        RenderSettings.fogColor = new Color(N(3, 255f) / 255f, N(4, 255f) / 255f, N(5, 255f) / 255f);
    }

    // a thing's own look: 0 none, 1 as it is, 2 only its shadow (the Lua draws it)
    void GwLook(GwEnt e)
    {
        if (e.Look == null) return;
        e.Look.SetActive(e.LookMode != 0);
        if (e.LookMode == 0) return;
        foreach (var r in e.Look.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = e.LookMode == 2 ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
    }

    // ------------------------------------------------------------------ sound.PlayFile's channels
    sealed class GwChan { public int Id; public volatile int State; public float[] Data; public int Ch, Rate; public AudioSource S; public AudioClip Clip; public float Vol = 1f; public float Len; public bool Want; }
    readonly Dictionary<int, GwChan> gwChans = new Dictionary<int, GwChan>();
    int gwChanNext;
    readonly object gwSnd = new object(); // (the decoder keeps one sound at a time)
    void GwChansClear() { foreach (var c in gwChans.Values) { if (c.S != null) Destroy(c.S.gameObject); if (c.Clip != null) Destroy(c.Clip); } gwChans.Clear(); }
    int GwChanMake(string path)
    {
        var c = new GwChan { Id = ++gwChanNext };
        gwChans[c.Id] = c;
        string file = gw?.Find(path) ?? gw?.Find("sound/" + path);
        if (file == null || !OnMain) { c.State = 2; return c.Id; }
        new Thread(() =>
        {
            try
            {
                lock (gwSnd)
                {
                    var info = new int[2];
                    int frames = dsnd_decode(Z(file), info);
                    if (frames <= 0 || info[0] <= 0) { c.State = 2; return; }
                    var pcm = new short[frames * info[0]];
                    int n = dsnd_pcm(pcm, pcm.Length);
                    var data = new float[n];
                    for (int i = 0; i < n; i++) data[i] = pcm[i] / 32768f;
                    c.Data = data; c.Ch = info[0]; c.Rate = info[1];
                }
                c.State = 1;
            }
            catch (Exception) { c.State = 2; }
        }) { IsBackground = true, Name = "GMod music" }.Start();
        return c.Id;
    }

    // ------------------------------------------------------------------ what the Lua asks
    readonly Dictionary<string, bool> gwHas = new Dictionary<string, bool>(StringComparer.Ordinal);
    void GwMoreHost(GmodLua L)
    {
        DynValue Nil = DynValue.Nil;
        DynValue N(double d) => DynValue.NewNumber(d);
        L.Def("vr", a => DynValue.NewBoolean(vrOn));
        L.Def("ent_look", a =>
        {
            if (!gwEnts.TryGetValue((int)D(a[0], -1), out var e)) return Nil;
            int m = (int)D(a[1], 1);
            if (e.LookMode == m) return Nil;
            e.LookMode = m;
            if (OnMain) GwLook(e);
            return Nil;
        });
        // the player
        L.Def("ply_punch", a => V3(GwFirstPerson ? gwPunch : Vector3.zero));
        L.Def("ply_setpunch", a => { gwPunch = new Vector3((float)D(a[0]), (float)D(a[1]), (float)D(a[2])); gwPunchV = Vector3.zero; return Nil; });
        L.Def("ply_speeds", a => { gwWalk = Mathf.Clamp((float)D(a[0], 200), 1f, 2000f); gwRun = Mathf.Clamp((float)D(a[1], 400), 1f, 2000f); return Nil; });
        L.Def("ply_nocursor", a => Nil);
        L.Def("ply_setkeys", a => { gwKeysNow = (int)D(a[0], gwKeysNow); return Nil; });
        L.Def("keys_down", a => DynValue.NewString(OnMain ? GwKeysHeld() : ""));
        // (as a mouse's: 0.066 degrees a count, right and down)
        L.Def("look_delta", a => DynValue.NewTuple(N(gwLookDelta.x / 0.066f), N(gwLookDelta.y / 0.066f)));
        L.Def("look_undo", a => { if (OnMain && heroOn) { hCamYaw = gwLookYaw; hCamPitch = gwLookPitch; } return Nil; });
        L.Def("gravity", a => Nil);
        // files
        L.Def("root_of", a => { string r = L.RootOf(a[0].CastToString()); return r == null ? Nil : DynValue.NewString(r); });
        L.Def("file_bin", a =>
        {
            string p = (a[0].CastToString() ?? "").TrimStart('/'), where = a[1].CastToString() ?? "GAME";
            if (where == "LUA" || where == "lcl" || where == "lsv") p = "lua/" + p;
            if (a[2].CastToBool())
            {
                if (!gwHas.TryGetValue(p, out bool has)) lock (gwNative) gwHas[p] = has = p.EndsWith(".vtf") ? dvtf_info(Z(p), new int[5]) == 0 : dpack_read(Z(p)) >= 0;
                return has ? DynValue.True : Nil;
            }
            var b = GwReadFile(p);
            if (b == null) return Nil;
            var sb = new StringBuilder(b.Length);
            foreach (byte x in b) sb.Append((char)x);
            return DynValue.NewString(sb.ToString());
        });
        // channels
        L.Def("chan_make", a => N(GwChanMake(a[0].CastToString() ?? "")));
        L.Def("chan_state", a =>
        {
            if (!gwChans.TryGetValue((int)D(a[0]), out var c)) return N(2);
            if (c.State == 1 && c.S == null && OnMain)
            {
                c.Clip = AudioClip.Create("GMod channel", c.Data.Length / c.Ch, c.Ch, c.Rate, false);
                c.Clip.SetData(c.Data, 0);
                c.Data = null;
                c.Len = c.Clip.length;
                c.S = new GameObject("GMod channel").AddComponent<AudioSource>();
                c.S.playOnAwake = false; c.S.spatialBlend = 0f; c.S.clip = c.Clip; c.S.volume = volume;
            }
            return DynValue.NewTuple(N(c.State), N(c.Len));
        });
        L.Def("chan_set", a =>
        {
            int id = (int)D(a[0]);
            if (!OnMain || !gwChans.TryGetValue(id, out var c)) return Nil;
            float v = (float)D(a[2]);
            string k = a[1].CastToString();
            if (k == "free") { if (c.S != null) Destroy(c.S.gameObject); if (c.Clip != null) Destroy(c.Clip); gwChans.Remove(id); return Nil; }
            if (c.S == null) return Nil;
            switch (k)
            {
                case "play": c.S.Play(); break;
                case "pause": c.S.Pause(); break;
                case "vol": c.S.volume = Mathf.Clamp01(v) * volume; break;
                case "rate": c.S.pitch = Mathf.Clamp(v, 0.05f, 3f); break;
                case "loop": c.S.loop = v != 0f; break;
                case "time": c.S.time = Mathf.Clamp(v, 0f, Mathf.Max(0f, c.Len - 0.05f)); break;
                case "at": return N(c.S.time);
            }
            return Nil;
        });
    }
}
