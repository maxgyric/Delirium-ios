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

    /// Every GTA V clip's name the addon has (lower case), with the GTA V dictionary it came from ("" unknown).
    public static List<(string name, string from)> VNames()
    {
        var names = new List<(string, string)>();
        if (!V) return names;
        try
        {
            int n = dv_names(null, 0);
            if (n <= 0) return names;
            var buf = new byte[n + 1];
            dv_names(buf, buf.Length);
            foreach (var line in Encoding.UTF8.GetString(buf, 0, n).Split('\n'))
            {
                if (line.Length == 0) continue;
                int tab = line.IndexOf('\t');
                names.Add(tab < 0 ? (line, "") : (line.Substring(0, tab), line.Substring(tab + 1)));
            }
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

    // How fast a clip goes: its speed (m/s), else its root's way a second, else its cycles a second (minus: so a
    // clip with a speed always ranks by it)
    static float Pace(Clip c)
    {
        if (c.Speed > 0.05f) return c.Speed;
        if (c.Curve != null && c.Curve.Length >= 6)
        {
            int last = (c.Curve.Length / 3 - 1) * 3;
            float way = Mathf.Abs(c.Curve[last] - c.Curve[0]);
            if (way > 0.05f) return way / Mathf.Max(0.05f, c.Dur);
        }
        return 1f / Mathf.Max(0.05f, c.Dur) * 0.1f;
    }

    // The swimming clips by their names (GTA V's move_ped_swimming / swimming@ sets, as the exporter named them).
    static void LoadSwim()
    {
        var all = VNames();
        // GTA V's swimming: clips from a swimming dictionary (swimming@..., move_ped_swimming...), else named so; never
        // a ladder's or a climb's (one has "swim" in it: the first fix took a ladder climb for the relaxed swim)
        string[] notSwim = { "ladder", "climb", "under", "dive", "scuba", "start", "stop", "turn", "_to_", "_2_", "enter", "exit", "getin", "get_on", "get_off", "death", "die", "dead", "fall", "jump", "hit", "melee", "aim", "fire", "shoot", "recover", "flip" };
        var byDict = all.Where(x => x.from.Contains("swim") && !Has(x.from, "ladder", "climb", "under", "dive", "scuba")).Select(x => x.name).ToList();
        var byName = all.Where(x => Has(x.name, "swim", "tread")).Select(x => x.name).ToList();
        var sw = byDict.Count > 0 ? byDict : byName;
        SwimNames = string.Join(", ", all.Where(x => Has(x.name, "swim", "tread") || x.from.Contains("swim")).Select(x => x.name + (x.from != "" ? " (" + x.from + ")" : "")));
        Debug.Log("[Hero] GTA V's swimming clips: " + (SwimNames != "" ? SwimNames : "none (" + all.Count + " clips)"));
        var surface = sw.Where(n => !Has(n, notSwim)).ToList();
        // Grand Theft Gmod's own names (read off the user's male_move.mdl): treading, the relaxed breaststroke, the
        // crawl (the user: the relaxed one for swimming, the crawl for Sprint, not its sprint)
        var known = new[] { "gtgl_male_move_swim_idle", "gtgl_male_move_swim_walk", "gtgl_male_move_swim_run" };
        var have = new HashSet<string>(all.Select(x => x.name));
        if (known.All(have.Contains))
        {
            for (int i = 0; i < 3; i++) Swim[i] = GetV(known[i], true);
            if (Swim[0].Ok && Swim[1].Ok && Swim[2].Ok)
            {
                Debug.Log("[Hero] swimming: Grand Theft Gmod's swim_idle, swim_walk, swim_run");
                return;
            }
        }
        string tread = Pick(surface, n => Has(n, "idle", "tread"), "tread", "idle");
        Swim[0] = tread != null ? GetV(tread, true) : new Clip();
        // swimming forward: every such clip, by its pace (its speed, else how far its root goes a second, else how
        // quick its stroke): the slowest the relaxed swim, the fastest the sprint (the names don't say which: the
        // first guess took the sprint's for the relaxed one)
        var forward = new List<(string name, Clip c, float pace)>();
        foreach (var n in surface)
        {
            if (n == tread || Has(n, "idle", "tread", "back", "left", "right")) continue;
            var c = GetV(n, true);
            if (!c.Ok) continue;
            forward.Add((n, c, Pace(c)));
        }
        forward.Sort((x, y) => x.pace.CompareTo(y.pace));
        foreach (var f in forward) Debug.Log($"[Hero] swim clip {f.name}: pace {f.pace:F2}");
        string swim = forward.Count > 0 ? forward[0].name : null, fast = forward.Count > 1 ? forward[forward.Count - 1].name : null;
        Swim[1] = forward.Count > 0 ? forward[0].c : new Clip();
        Swim[2] = forward.Count > 1 ? forward[forward.Count - 1].c : new Clip();
        if (!Swim[2].Ok && Swim[1].Ok) Swim[2] = Swim[1];
        if (!Swim[0].Ok && Swim[1].Ok) Swim[0] = Swim[1];
        Debug.Log($"[Hero] swimming: tread {tread ?? "-"}, swim {swim ?? "-"}, fast {fast ?? "-"}");
    }
}
