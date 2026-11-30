// GTA V's swimming, as Grand Theft Gmod has it: its clips found by name among the addon's models' sequences
// (dv_names: male_move.mdl and the other male_*.mdl beside it), read from your folder as the game runs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

public static partial class GtaAnim
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int dv_names(byte[] o, int cap);

    /// GTA V's swimming: 0 treading water, 1 swimming, 2 swimming fast (each Ok only if the addon has it)
    public static Clip[] Swim = { new Clip(), new Clip(), new Clip() };
    public static string SwimNames = "";

    /// Every GTA V clip's name the addon has (lower case).
    public static List<string> VNames()
    {
        var names = new List<string>();
        if (!V) return names;
        try
        {
            int n = dv_names(null, 0);
            if (n <= 0) return names;
            var buf = new byte[n + 1];
            dv_names(buf, buf.Length);
            names.AddRange(Encoding.UTF8.GetString(buf, 0, n).Split('\n').Where(s => s.Length > 0));
        }
        catch (EntryPointNotFoundException) { }
        return names;
    }

    static bool Has(string n, params string[] any) => any.Any(n.Contains);

    static string Pick(List<string> from, Func<string, bool> ok, params string[] prefer)
    {
        foreach (var p in prefer)
        {
            var hit = from.FirstOrDefault(n => ok(n) && n.Contains(p));
            if (hit != null) return hit;
        }
        return from.FirstOrDefault(ok);
    }

    // The swimming clips by their names (GTA V's move_ped_swimming / swimming@ sets, as the exporter named them).
    static void LoadSwim()
    {
        var all = VNames();
        var sw = all.Where(n => Has(n, "swim", "tread")).ToList();
        SwimNames = string.Join(", ", sw);
        Debug.Log("[Hero] GTA V's swimming clips: " + (sw.Count > 0 ? SwimNames : "none (" + all.Count + " clips)"));
        // not under water, not a start, stop, turn, dive, climb out or death
        var surface = sw.Where(n => !Has(n, "under", "dive", "scuba", "start", "stop", "turn", "_to_", "_2_", "enter", "exit", "climb", "death", "die", "dead", "fall", "jump", "hit", "melee", "aim", "fire", "shoot")).ToList();
        string tread = Pick(surface, n => Has(n, "idle", "tread"), "tread", "idle");
        string fast = Pick(surface, n => Has(n, "sprint", "fast"), "sprint", "fast");
        string swim = Pick(surface, n => n != tread && n != fast && !Has(n, "idle", "tread", "sprint", "fast", "back"), "run", "fwd", "forward", "walk", "loop", "swim");
        Swim[0] = tread != null ? GetV(tread, true) : new Clip();
        Swim[1] = swim != null ? GetV(swim, true) : new Clip();
        Swim[2] = fast != null ? GetV(fast, true) : new Clip();
        if (!Swim[1].Ok && Swim[2].Ok) Swim[1] = Swim[2];
        if (!Swim[2].Ok && Swim[1].Ok) Swim[2] = Swim[1];
        if (!Swim[0].Ok && Swim[1].Ok) Swim[0] = Swim[1];
        Debug.Log($"[Hero] swimming: tread {tread ?? "-"}, swim {swim ?? "-"}, fast {fast ?? "-"}");
    }
}
