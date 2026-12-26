// The hero's grenade out of Grand Theft Gmod's clips (GTA V's weapons@projectile@): the pin, the arm held back with it
// live, the throws. In the addon's male_heavy.mdl (its names and times read off the user's copy and off the addon's own
// weapon_gtg_grenade.lua). They're in the user's folder, read as the game runs; without that model: GrenArms (Grenade.cs).
using System;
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
        Debug.Log($"[Hero] GTA V's grenade: {(GrenOk ? "yes" : "no")} (pin {GrenPin.Dur:F2} s, live {GrenLive[0].Dur:F2}, throw {GrenOver.C[0].Dur:F2}, under {(GrenUnder.Ok ? "yes" : "no")}, moving {(GrenMove[0].Ok ? "yes" : "no")})");
    }
}
