// The hero's grenade throw out of Grand Theft Gmod's clips (GTA V's): found among the addon's sequences by the name and
// by GTA V's dictionary it came from (weapons@projectile@...), as the swimming is (GtaSwim.cs). Where in it the arm is
// furthest back and where the hand lets go are read off the clip itself.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static partial class GtaAnim
{
    /// The throw (Ok only if the addon has one): `ThrowBack` the arm drawn back, `ThrowGo` the hand letting go (phases).
    public static Clip Throw = new Clip();
    public static float ThrowBack, ThrowGo = 0.4f;
    public static bool ThrowLeft;
    public static string ThrowName = "";

    // how likely a clip is a man standing and throwing something ahead of him, overarm (0: it isn't)
    static int ThrowScore(string name, string from)
    {
        bool said = Has(name, "throw", "grenade", "projectile", "molotov", "lob"), dict = Has(from, "projectile", "grenade", "throw");
        if (!said && !dict) return 0;
        if (Has(name, "melee", "takedown", "judo", "bike", "drive", "vehicle", "cover", "_blind", "peek", "swim", "ladder", "death", "react", "catch", "reload", "react", "knife_throw", "getup")) return 0;
        if (Has(from, "melee", "veh", "bike", "cover", "drive_by", "driveby")) return 0;
        bool throws = Has(name, "throw", "lob");
        int s = 10;
        if (throws) s += 60;
        else if (Has(name, "aim", "idle", "intro", "outro", "hold", "walk", "run", "loop", "drop", "pull", "pin", "cook", "settle", "transition")) return 0;
        if (dict) s += 15;
        if (Has(name, "stand")) s += 14;
        if (Has(name, "_m_", "_med", "overhand", "over")) s += 8;
        if (Has(name, "_h_", "_high")) s += 4;
        if (Has(name, "fb")) s += 6;            // (GTA V's whole-body throws)
        if (Has(name, "forward", "backward", "left", "right", "180", "_90")) s -= 12;
        if (Has(name, "crouch", "low", "_l_", "under", "roll", "drop", "short", "stealth")) s -= 20;
        if (Has(name, "long")) s += 2;
        return Mathf.Max(s, 1);
    }

    static void LoadThrow()
    {
        var all = VNames();
        var likely = all.Select(x => (x.name, x.from, score: ThrowScore(x.name, x.from))).Where(x => x.score > 0).OrderByDescending(x => x.score).ToList();
        var near = all.Where(x => Has(x.name, "throw", "grenade", "projectile", "molotov") || Has(x.from, "projectile", "grenade", "throw")).Select(x => x.name + (x.from != "" ? " (" + x.from + ")" : "")).ToList();
        Debug.Log("[Hero] GTA V's throwing clips: " + (near.Count > 0 ? string.Join(", ", near.Take(60)) : "none (" + all.Count + " clips: " + VFiles() + ")"));
        var set = new List<(Clip, string)>();
        foreach (var x in likely.Take(8))
        {
            var c = GetV(x.name, false);
            if (c.Ok && c.Dur > 0.2f && c.Dur < 4f) set.Add((c, x.name));
        }
        throwSet = set;
    }

    static volatile List<(Clip c, string name)> throwSet;

    /// The best of them that's really a throw (on the main thread, once everything's in: the poses can be read then).
    public static void ThrowPick()
    {
        var set = throwSet;
        if (set == null || State != 2) return;
        throwSet = null;
        foreach (var x in set)
        {
            if (!ReadThrow(x.c)) { Debug.Log("[Hero] not a throw: " + x.name); continue; }
            var c = x.c;
            Throw = c;
            ThrowName = x.name;
            Debug.Log($"[Hero] the grenade's throw: {x.name} ({c.Dur:F2} s; the {(ThrowLeft ? "left" : "right")} arm back at {ThrowBack * c.Dur:F2} s, let go at {ThrowGo * c.Dur:F2} s)");
            return;
        }
        Debug.Log("[Hero] the grenade's throw: the sandbox's own");
    }

    // the addon's models there are (to know where to look, when there's no throw in those that are read)
    static string VFiles()
    {
        try
        {
            foreach (var d in new[] { VDir, System.IO.Path.Combine(VDir, "models/grandtheftgmod/anims"), System.IO.Path.Combine(VDir, "anims") })
                if (System.IO.Directory.Exists(d))
                {
                    var f = System.IO.Directory.GetFiles(d, "*.mdl").Select(System.IO.Path.GetFileName).ToList();
                    if (f.Count > 0) return string.Join(", ", f);
                }
        }
        catch (Exception) { }
        return "no models listed";
    }

    // the hand that goes forward fastest is the one that throws, there it lets go; before it, where it was furthest back
    static bool ReadThrow(Clip c)
    {
        const int n = 60;
        var f = new Frame[Mannequin.BoneCount];
        int[] hand = { Mannequin.Joint("RightHand"), Mannequin.Joint("LeftHand") };
        if (hand[0] < 0 || hand[1] < 0) return false;
        float best = 0f;
        for (int h = 0; h < 2; h++)
        {
            var at = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                if (!Pose(c, i / (float)n, f)) return false;
                at[i] = f[hand[h]].P - f[0].P;
            }
            for (int i = 2; i <= n - 2; i++)
            {
                float v = (at[i + 1].x - at[i - 1].x) * n / (2f * c.Dur); // (+X: the way he faces)
                if (at[i].y < 0.25f || v <= best) continue; // (a hand up by the shoulder, not one swinging at his side)
                best = v;
                ThrowGo = i / (float)n;
                ThrowLeft = h == 1;
                int back = i;
                for (int j = i; j >= 0; j--) if (at[j].x < at[back].x) back = j;
                ThrowBack = back / (float)n;
            }
        }
        return best > 2.2f;
    }
}
