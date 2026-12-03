// The diving of the "Spinning Diving and Creepy Creeping" addon (Workshop 3795833483: OmniMovement + qProne) on
// GTA V's skeleton: its animation extension (models/player/wiltos/anim_extension_omnimovement.mdl, GMod's
// ValveBiped) read from your copy of the addon (its .gma in your GMod folder or the sandbox's mods folder, or the
// file as it is), its bones put onto Grand Theft Gmod's by name (dv_add). Its poses: four ways to dive (forward,
// back, left, right), each lying four ways as you look about while you fly ("spinning": on his back looking ahead,
// on a side, on his belly), a pistol's arms and a long gun's. HeroDive.cs flies him in them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

public static partial class GtaAnim
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int dv_add(byte[] path, byte[] prefix);
#if UNITY_IOS && !UNITY_EDITOR
    const string GmaDll = "__Internal";
#elif UNITY_ANDROID && !UNITY_EDITOR
    const string GmaDll = "delirium";
#else
    const string GmaDll = "delirium_bsp";
#endif
    [DllImport(GmaDll)] static extern int dgma_file(byte[] gma, byte[] path, byte[] outPath);

    public const string DiveMdl = "models/player/wiltos/anim_extension_omnimovement.mdl";
    public static readonly string[] DiveWays = { "forward", "backward", "left", "right" };
    public static readonly string[] DiveRolls = { "middle", "left_side", "right_side", "middle_belly" };
    /// [0 a long gun's / fists, 1 a pistol's][way * 4 + roll] (way: DiveWays; roll: DiveRolls)
    public static Clip[,] Dive = new Clip[2, 16];
    public static bool DiveOk;
    public static string DiveFrom = "";
    /// Where to look for the addon (set before Load: your GMod folder, the mods folder); CacheDir for its unpacked file
    public static string[] DiveRoots = new string[0];
    public static string CacheDir = "";

    // Grand Theft Gmod is open: the dive's poses beside it, found on a thread of its own (an addon's .gma is unpacked
    // to look in it: seconds each), the one found remembered for the next launch.
    static void LoadDiveSoon()
    {
        var t = new Thread(() =>
        {
            try { if (!DiveOk) LoadDive(); }
            catch (Exception e) { Debug.LogWarning("[Hero] the dive: " + e.Message); }
            // (and Max Payne 3's, if your copy's clips are there: GtaMp3.cs)
            try { if (!Mp3Ok) LoadMp3(); }
            catch (Exception e) { Debug.LogWarning("[Hero] Max Payne 3's shootdodge: " + e.Message); }
        }) { IsBackground = true, Name = "dive addon" };
        t.Start();
    }

    static void LoadDive()
    {
        string mdl = FindDiveMdl();
        if (mdl == null)
        {
            Debug.Log("[Hero] no dive (Spinning Diving's " + DiveMdl + " isn't in your GMod folder or mods)");
            return;
        }
        int n;
        try { n = dv_add(Z(mdl), Z("omni_")); }
        catch (EntryPointNotFoundException) { Debug.LogWarning("[Hero] this build's library can't add the dive's animations"); return; }
        if (n < 0) { Debug.LogWarning("[Hero] the dive's animations: " + LastError()); return; }
        int ok = 0;
        for (int p = 0; p < 2; p++)
            for (int w = 0; w < 4; w++)
                for (int r = 0; r < 4; r++)
                {
                    var c = GetV("omni_" + DiveWays[w] + "_" + DiveRolls[r] + (p == 1 ? "_pistol" : ""), false);
                    if (!c.Ok && p == 1) c = Dive[0, w * 4 + r]; // (no pistol's: the long gun's)
                    Dive[p, w * 4 + r] = c;
                    if (c != null && c.Ok) ok++;
                }
        DiveOk = Dive[0, 0] != null && Dive[0, 0].Ok;
        Debug.Log($"[Hero] the dive: {ok} of 32 poses from {DiveFrom}" + (DiveOk ? "" : " (no forward dive: off)"));
    }

    // The addon's animation file: loose (the addon's folder as it is), else inside its .gma (the one remembered first,
    // then those named like it, then any small one).
    static string FindDiveMdl()
    {
        var roots = DiveRoots.Concat(new[] { VDir, VDir != null ? Path.GetDirectoryName(VDir) : null })
            .Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r)).Distinct().ToList();
        string rel = DiveMdl.Replace('/', Path.DirectorySeparatorChar);
        foreach (var r in roots)
        {
            var here = Path.Combine(r, rel);
            if (File.Exists(here)) { DiveFrom = here; return here; }
            try
            {
                foreach (var sub in Directory.GetDirectories(r))
                {
                    var p = Path.Combine(sub, rel);
                    if (File.Exists(p)) { DiveFrom = p; return p; }
                }
            }
            catch (Exception) { }
        }
        if (string.IsNullOrEmpty(CacheDir)) return null;
        string remembered = Path.Combine(CacheDir, "dive_addon.txt"), outFile = Path.Combine(CacheDir, "omni_dive.mdl");
        var gmas = new List<string>();
        try { if (File.Exists(remembered)) gmas.Add(File.ReadAllText(remembered).Trim()); } catch (Exception) { }
        var found = new List<string>();
        foreach (var r in roots)
        {
            try { found.AddRange(Directory.EnumerateFiles(r, "*.gma", SearchOption.AllDirectories).Take(400)); }
            catch (Exception) { }
        }
        gmas.AddRange(found.Where(Likely));
        gmas.AddRange(found.Where(f => !Likely(f) && SmallFile(f)).Take(60));
        foreach (var g in gmas.Distinct())
        {
            if (string.IsNullOrEmpty(g) || !File.Exists(g)) continue;
            try
            {
                if (dgma_file(Z(g), Z(DiveMdl), Z(outFile)) > 0)
                {
                    try { File.WriteAllText(remembered, g); } catch (Exception) { }
                    DiveFrom = g;
                    return outFile;
                }
            }
            catch (EntryPointNotFoundException) { return null; }
        }
        return null;
    }

    static bool Likely(string f)
    {
        string n = Path.GetFileName(f).ToLowerInvariant();
        return n.Contains("3795833483") || n.Contains("omni") || n.Contains("div") || n.Contains("prone");
    }

    /// A GMod folder picked now: the dive looked for again (if it isn't loaded yet).
    public static void DiveLookAgain(string[] roots)
    {
        DiveRoots = roots;
        if (V && (!DiveOk || !Mp3Ok)) LoadDiveSoon();
    }

    static bool SmallFile(string f)
    {
        try { return new FileInfo(f).Length < 8 << 20; }
        catch (Exception) { return false; }
    }
}
