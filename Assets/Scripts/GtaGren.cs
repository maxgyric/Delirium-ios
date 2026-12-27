// The hero's grenade out of Grand Theft Gmod's clips (GTA V's weapons@projectile@): the pin, the arm held back with it
// live, the throws. In the addon's male_heavy.mdl (its names and times read off the user's copy and off the addon's own
// weapon_gtg_grenade.lua). They're in the user's folder, read as the game runs; without that model: GrenArms (Grenade.cs).
using System;
using System.Linq;
using UnityEngine;

public static partial class GtaAnim
{
    /// A throw: level and steep (blended by how far up he looks), when it leaves his hand and when he's done (s).
    public class ThrowSet { public Clip[] C = { new Clip(), new Clip() }; public float Fire, Done; public bool Ok => C[0].Ok; }

    public static bool GrenOk;
    /// The pin pulled; held live (level, up, down).
    public static Clip GrenPin = new Clip();
    public static readonly Clip[] GrenLive = { new Clip(), new Clip(), new Clip() };
    /// Over his shoulder; under his arm (looking down); on the move: ahead, back, left, right.
    public static ThrowSet GrenOver = new ThrowSet(), GrenUnder = new ThrowSet();
    public static readonly ThrowSet[] GrenMove = { new ThrowSet(), new ThrowSet(), new ThrowSet(), new ThrowSet() };

    static ThrowSet Throws(string level, string steep, float fire, float done)
    {
        const string p = "gtgl_male_heavy_";
        var t = new ThrowSet { Fire = fire, Done = done };
        t.C[0] = GetV(p + level, false);
        t.C[1] = steep != null ? GetV(p + steep, false) : t.C[0];
        if (!t.C[1].Ok) t.C[1] = t.C[0];
        return t;
    }

    static void LoadGrenade()
    {
        const string p = "gtgl_male_heavy_wpr_";
        GrenPin = GetV(p + "pull_pin", false);
        if (!GrenPin.Ok) { Debug.Log("[Hero] no GTA V grenade: male_heavy.mdl isn't with male_move.mdl (the sandbox's own throw)"); return; }
        string[] way = { "m", "h", "l" };
        for (int i = 0; i < 3; i++) GrenLive[i] = GetV(p + "aimlive_" + way[i], true);
        GrenOver = Throws("wpr_throw_m_fb_stand", "wpr_throw_h_fb_stand", 0.336f, 0.967f);
        GrenUnder = Throws("wpr_throw_l_fb_stand", null, 0.167f, 0.801f);
        GrenMove[0] = Throws("wprs_throw_m_fb_forward", "wprs_throw_h_fb_forward", 0.266f, 1.133f);
        GrenMove[1] = Throws("wprs_throw_m_fb_backward", "wprs_throw_h_fb_backward", 0.246f, 1.134f);
        GrenMove[2] = Throws("wprs_throw_m_fb_left", "wprs_throw_h_fb_left", 0.287f, 0.9f);
        GrenMove[3] = Throws("wprs_throw_m_fb_right", "wprs_throw_h_fb_right", 0.262f, 1.267f);
        GrenOk = GrenLive[0].Ok && GrenOver.Ok;
        try { LoadMolotov(); } catch (Exception e) { Debug.LogWarning("[Hero] GTA V's molotov: " + e.Message); }
        Debug.Log($"[Hero] GTA V's grenade: {(GrenOk ? "yes" : "no")} (pin {GrenPin.Dur:F2} s, live {GrenLive[0].Dur:F2}, throw {GrenOver.C[0].Dur:F2}, under {(GrenUnder.Ok ? "yes" : "no")}, moving {(GrenMove[0].Ok ? "yes" : "no")})");
    }

    // ------------------------------------------------------------------ the molotov
    /// GTA V's molotov clips when the addon has them (weapons@projectile@molotov: found by their dictionary or their
    /// name among male_heavy.mdl's and the other models'); what it lacks is the grenade's (no pin for a bottle).
    public static bool MoloOk;
    public static Clip MoloPin = new Clip();
    public static readonly Clip[] MoloLive = { new Clip(), new Clip(), new Clip() };
    public static ThrowSet MoloOver = new ThrowSet(), MoloUnder = new ThrowSet();
    public static readonly ThrowSet[] MoloMove = { new ThrowSet(), new ThrowSet(), new ThrowSet(), new ThrowSet() };
    public static string MoloNames = "";

    static void LoadMolotov()
    {
        var mol = VNames().Where(x => x.from.ToLowerInvariant().Contains("molotov") || x.name.Contains("molotov")).Select(x => x.name).ToList();
        MoloNames = string.Join(", ", mol.Take(60));
        Debug.Log($"[Hero] GTA V's molotov clips: {(mol.Count == 0 ? "none (the grenade's throw)" : MoloNames)}");
        if (mol.Count == 0) return;
        Clip Find(string tail, bool cycle)
        {
            var n = mol.FirstOrDefault(x => x.EndsWith(tail));
            return n != null ? GetV(n, cycle) : new Clip();
        }
        // the times it leaves his hand and he's done: the grenade's, scaled to the clip's length (the addon's
        // weapon_gtg_grenade.lua gives those; a bottle's throw is the same move)
        ThrowSet Like(string level, string steep, ThrowSet like)
        {
            var t = new ThrowSet();
            t.C[0] = Find(level, false);
            t.C[1] = steep != null ? Find(steep, false) : t.C[0];
            if (!t.C[1].Ok) t.C[1] = t.C[0];
            if (!t.C[0].Ok) return t;
            float k = like.Ok ? t.C[0].Dur / Mathf.Max(0.05f, like.C[0].Dur) : 1f;
            t.Fire = like.Ok ? like.Fire * k : t.C[0].Dur * 0.35f;
            t.Done = like.Ok ? Mathf.Min(like.Done * k, t.C[0].Dur) : t.C[0].Dur * 0.85f;
            return t;
        }
        MoloPin = Find("pull_pin", false);
        string[] way = { "m", "h", "l" };
        for (int i = 0; i < 3; i++) MoloLive[i] = Find("aimlive_" + way[i], true);
        MoloOver = Like("throw_m_fb_stand", "throw_h_fb_stand", GrenOver);
        MoloUnder = Like("throw_l_fb_stand", null, GrenUnder);
        string[] side = { "forward", "backward", "left", "right" };
        for (int i = 0; i < 4; i++) MoloMove[i] = Like("throw_m_fb_" + side[i], "throw_h_fb_" + side[i], GrenMove[i]);
        MoloOk = MoloLive[0].Ok || MoloOver.Ok;
        Debug.Log($"[Hero] GTA V's molotov: {(MoloOk ? "yes" : "no")} (live {(MoloLive[0].Ok ? "yes" : "no")}, throw {(MoloOver.Ok ? "yes" : "no")}, under {(MoloUnder.Ok ? "yes" : "no")}, moving {(MoloMove[0].Ok ? "yes" : "no")})");
    }
}
