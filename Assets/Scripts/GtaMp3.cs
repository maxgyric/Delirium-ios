// Max Payne 3's shootdodge, read from your own copy of the game (native/anim/src/mp3.rs: nothing of the game is in
// the repository): the launches (six ways: ahead, back, left, right, back-left, back-right; each aiming level, up
// and down), the prone poses (on his back, belly, either side, each aiming ahead, left, right, up and down) and the
// get-ups, a pistol's and a rifle's, on Grand Theft Gmod's skeleton (dv_add_mp3). Where from: the file the converter
// makes (maxpayne3_shootdodge.dat: `cargo run --release --example mp3dat -- <Max Payne 3 folder> <file>` in
// native/anim) beside your Grand Theft Gmod files or in the GMod folder you picked, or the game's own folder there
// (MaxPayne3.exe, pc/anim/clip.rpf, pc/models/cdimages/streampeds/strm_mp_dlc_spp.rpf). HeroMp3.cs dives with them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

public static partial class GtaAnim
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int dv_add_mp3(byte[] path, byte[] prefix);

    public const string Mp3File = "maxpayne3_shootdodge.dat";
    public static readonly string[] Mp3Ways = { "fwd", "bkw", "left", "right", "bkwl", "bkwr" };
    // each way's travel from where he aims (degrees, + right)
    public static readonly float[] Mp3WayAngle = { 0f, 180f, -90f, 90f, -135f, 135f };
    static readonly string[] Mp3Guns = { "pstl", "rifle" };

    /// A prone pose: its clip, its up and down ones (or null), the set it's of (0 back, 1 belly, 2 left side, 3 right
    /// side: the clip's name), where his head points in it (library yaw, degrees: + right of the way the clip faces,
    /// the way he aims), his chest's up (-1 face down .. 1 face up)
    public class Mp3Prone
    {
        public Clip C, Up, Down;
        public int Set;
        public float Head, Chest;
        public string Name;
    }

    public class Mp3Gun
    {
        public Clip[] Launch = new Clip[6], LaunchUp = new Clip[6], LaunchDown = new Clip[6];
        public readonly List<Mp3Prone> Prone = new List<Mp3Prone>();
        public readonly List<Mp3Prone> GetUp = new List<Mp3Prone>(); // (each get-up's start, as a prone pose)
        // each launch's last pose (where it lands him): the set, his head, his chest
        public int[] LandSet = new int[6];
        public float[] LandHead = new float[6];
        // each launch's timing: where he leaves the ground (phase), where he's highest (the flight's pose: held while
        // he's in the air), his travel after the take-off (x ahead, y left, m/s)
        public float[] TakeOff = new float[6], Peak = new float[6];
        public Vector2[] Travel = new Vector2[6];
    }

    public static readonly Mp3Gun[] Mp3 = { new Mp3Gun(), new Mp3Gun() };
    public static bool Mp3Ok, Mp3Ready;
    public static string Mp3From = "";

    // (the dive's loading thread: after the addon's dive) the clips registered; worked out on the main thread later
    // (Mp3Analyze: the poses' heads and chests need Pose, whose buffers are the main thread's)
    static void LoadMp3()
    {
        string path = FindMp3();
        if (path == null)
        {
            Debug.Log("[Hero] no Max Payne 3 shootdodge (" + Mp3File + " or the game's folder beside your Grand Theft Gmod files)");
            return;
        }
        int n;
        try { n = dv_add_mp3(Z(path), Z("mp3_")); }
        catch (EntryPointNotFoundException) { Debug.LogWarning("[Hero] this build's library can't read Max Payne 3's clips"); return; }
        if (n < 0) { Debug.LogWarning("[Hero] Max Payne 3's clips: " + LastError()); return; }
        mp3Names = null;
        for (int g = 0; g < 2; g++)
        {
            var gun = Mp3[g];
            string pre = "mp3_mped_" + Mp3Guns[g] + "_";
            for (int w = 0; w < 6; w++)
            {
                gun.Launch[w] = Mp3Get(pre + "sd_launch_" + Mp3Ways[w]);
                gun.LaunchUp[w] = Mp3Get(pre + "sd_launch_" + Mp3Ways[w] + "_aimup");
                gun.LaunchDown[w] = Mp3Get(pre + "sd_launch_" + Mp3Ways[w] + "_aimdown");
            }
            foreach (var set in new[] { ("proneback", 0), ("pronebackcrash", 0), ("pronebackleft", 0), ("pronebackright", 0), ("proneforward", 1),
                ("proneforwardleft", 1), ("proneforwardright", 1), ("proneleft", 2), ("proneright", 3) })
                foreach (var aim in new[] { "aimforward", "aimleft", "aimright", "aimbackleft", "aimbackright", "aimforwardleft", "aimforwardright" })
                {
                    string name = pre + set.Item1 + "_" + aim;
                    if (!Mp3Has(name)) continue;
                    var c = Mp3Get(name);
                    if (!c.Ok) continue;
                    gun.Prone.Add(new Mp3Prone
                    {
                        C = c, Set = set.Item2, Name = set.Item1 + "_" + aim,
                        Up = Mp3Has(name + "up") ? Mp3Get(name + "up") : null,
                        Down = Mp3Has(name + "down") ? Mp3Get(name + "down") : null,
                    });
                }
            foreach (var face in new[] { "faceup", "facedown", "faceleft", "faceright" })
                foreach (var aim in new[] { "aimfwd", "aimleft", "aimright" })
                {
                    string name = pre + "getup_" + face + "_start_" + aim;
                    if (!Mp3Has(name)) continue;
                    var c = Mp3Get(name);
                    if (c.Ok) gun.GetUp.Add(new Mp3Prone { C = c, Name = face + "_" + aim });
                }
        }
        // a rifle's missing: the pistol's
        for (int w = 0; w < 6; w++)
            if (Mp3[1].Launch[w] == null || !Mp3[1].Launch[w].Ok) { Mp3[1] = Mp3[0]; break; }
        Mp3Ok = Mp3[0].Launch[0] != null && Mp3[0].Launch[0].Ok && Mp3[0].Prone.Count > 0;
        Debug.Log($"[Hero] Max Payne 3's shootdodge: {n} clips from {Mp3From}, {Mp3[0].Prone.Count} prone poses, {Mp3[0].GetUp.Count} get-ups" + (Mp3Ok ? "" : " (incomplete: off)"));
    }

    static HashSet<string> mp3Names;

    static bool Mp3Has(string seq)
    {
        if (mp3Names == null)
        {
            mp3Names = new HashSet<string>();
            foreach (var nv in VNames()) mp3Names.Add(nv.name);
        }
        return mp3Names.Contains(seq);
    }

    static Clip Mp3Get(string seq)
    {
        if (!Mp3Has(seq)) return new Clip();
        var c = GetV(seq, false);
        c.Ground = true; // (about the model's ground, as Max Payne 3 has it: he flies, he lies)
        return c;
    }

    // The converted file (or the game's folder: MaxPayne3.exe in it) in the places the dive looks.
    static string FindMp3()
    {
        var roots = DiveRoots.Concat(new[] { VDir, VDir != null ? Path.GetDirectoryName(VDir) : null, CacheDir })
            .Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r)).Distinct().ToList();
        foreach (var r in roots)
        {
            var here = Path.Combine(r, Mp3File);
            if (File.Exists(here)) { Mp3From = here; return here; }
        }
        foreach (var r in roots)
        {
            try
            {
                foreach (var sub in Directory.GetDirectories(r))
                {
                    var p = Path.Combine(sub, Mp3File);
                    if (File.Exists(p)) { Mp3From = p; return p; }
                    if (File.Exists(Path.Combine(sub, "MaxPayne3.exe"))) { Mp3From = sub; return sub; }
                    var inner = Path.Combine(sub, "Max Payne 3");
                    if (File.Exists(Path.Combine(inner, "MaxPayne3.exe"))) { Mp3From = inner; return inner; }
                }
            }
            catch (Exception) { }
        }
        return null;
    }

    // How high his feet are in a pose: the lower of the feet and toes (library space: y up)
    static float Feet(Frame[] f) => Mathf.Min(Mathf.Min(f[3].P.y, f[4].P.y), Mathf.Min(f[7].P.y, f[8].P.y));

    // A pose's head way (library yaw: + right of +X, the way the clip faces and aims) and chest's up, from the
    // bones' places in it (Hips, the thighs, the neck).
    public static void Mp3Shape(Frame[] f, out float head, out float chest)
    {
        Vector3 hips = f[0].P, up = f[13].P - hips, left = f[1].P - f[5].P;
        head = Mathf.Atan2(-up.z, up.x) * Mathf.Rad2Deg;
        var c = Vector3.Cross(up.normalized, left.normalized);
        chest = c.sqrMagnitude > 1e-6f ? c.normalized.y : 0f;
    }

    /// (main thread, once the clips are in) each prone pose's and get-up's head and chest, each launch's landing
    public static void Mp3Analyze(Frame[] scratch)
    {
        if (!Mp3Ok || Mp3Ready) return;
        foreach (var gun in Mp3.Distinct())
        {
            foreach (var p in gun.Prone.Concat(gun.GetUp))
            {
                if (!Pose(p.C, 0f, scratch)) continue;
                Mp3Shape(scratch, out p.Head, out p.Chest);
                if (gun.GetUp.Contains(p)) p.Set = p.Chest > 0.7f ? 0 : p.Chest < -0.5f ? 1 : p.Head < 0f ? 2 : 3;
            }
            for (int w = 0; w < 6; w++)
            {
                if (gun.Launch[w] == null || !gun.Launch[w].Ok || !Pose(gun.Launch[w], 1f, scratch)) continue;
                Mp3Shape(scratch, out float h, out float ch);
                gun.LandHead[w] = h;
                var lc = gun.Launch[w];
                const int n = 38;
                // the take-off: his feet off the floor for good (both feet and toes 14 cm over where they stood, three
                // frames running: the forward launch's run-up lifts both 10 cm for a step at f10), after the run-up's
                // steps start (the mover moving); the crouch (the hips' lowest then) the fallback
                int moving = 0;
                for (int i = 1; i <= n; i++)
                {
                    var m = Motion(lc, i / (float)n);
                    if (new Vector2(m.x, m.y).magnitude > 0.04f) { moving = i - 1; break; }
                }
                float foot0 = Pose(lc, 0f, scratch) ? Feet(scratch) : 0f, low = float.MaxValue;
                int crouch = moving, off = -1, run = 0;
                for (int i = moving; i <= n - 4; i++)
                {
                    if (!Pose(lc, i / (float)n, scratch)) continue;
                    run = Feet(scratch) > foot0 + 0.14f ? run + 1 : 0;
                    if (off < 0 && run == 3) off = Mathf.Max(i - 3, moving);
                    if (off < 0 && scratch[0].P.y < low) { low = scratch[0].P.y; crouch = i; }
                }
                gun.TakeOff[w] = (off >= 0 ? off : Mathf.Min(crouch + 2, n - 6)) / (float)n;
                Vector3 m0 = Motion(lc, moving / (float)n), m1 = Motion(lc, 1f);
                float tAir = Mathf.Max((1f - moving / (float)n) * lc.Dur, 0.1f);
                gun.Travel[w] = new Vector2(m1.x - m0.x, m1.y - m0.y) / tAir;
                if (gun.Travel[w].magnitude < 1f) gun.Travel[w] = new Vector2(Mathf.Cos(Mp3WayAngle[w] * Mathf.Deg2Rad), -Mathf.Sin(Mp3WayAngle[w] * Mathf.Deg2Rad)) * 4.5f;
                float top = float.MinValue;
                gun.Peak[w] = 0.72f;
                for (int i = Mathf.CeilToInt(gun.TakeOff[w] * n); i <= n - 3; i++)
                {
                    if (!Pose(lc, i / (float)n, scratch)) continue;
                    if (scratch[0].P.y > top) { top = scratch[0].P.y; gun.Peak[w] = i / (float)n; }
                }
                // the set whose poses lie most like it
                float best = float.MaxValue;
                foreach (var p in gun.Prone)
                {
                    float d = Mathf.Abs(Mathf.DeltaAngle(p.Head, h)) / 90f + Mathf.Abs(p.Chest - ch) * 2f;
                    if (d < best) { best = d; gun.LandSet[w] = p.Set; }
                }
            }
            foreach (var p in gun.Prone) Debug.Log($"[Hero] MP3 prone {p.Name}: set {p.Set} head {p.Head:F0} chest {p.Chest:F2}");
            for (int w = 0; w < 6; w++) Debug.Log($"[Hero] MP3 launch {Mp3Ways[w]}: off {gun.TakeOff[w]:F2} peak {gun.Peak[w]:F2} travel {gun.Travel[w]} lands set {gun.LandSet[w]} head {gun.LandHead[w]:F0}");
        }
        Mp3Ready = true;
    }

    /// Every bone of a pose turned about the up axis by `deg` (library space): a pose drawn facing one way, as seen
    /// facing another
    public static void Turn(Frame[] f, float deg)
    {
        if (Mathf.Abs(deg) < 0.01f) return;
        var q = Quaternion.AngleAxis(deg, Vector3.up);
        for (int i = 0; i < f.Length; i++) { f[i].P = q * f[i].P; f[i].R = q * f[i].R; }
    }
}
