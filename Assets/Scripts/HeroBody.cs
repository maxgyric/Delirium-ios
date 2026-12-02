// The hero's body against ragdolls (the iPhone's game): while he's on his feet his mover is also a box for
// Delirium, so a ragdoll he walks into is pushed (and one lying in his way is shoved aside, not climbed: his mover
// passes through the ragdolls' parts, as in VR). In VR (the Quest) only your hands meet people: not this.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class Game
{
    bool heroBoxOn;
    Transform heroBoxOf;
    Delirium.Ragdoll.DeliriumRagdolls heroBoxWith;

    void HeroBodyBox()
    {
        bool want = Application.platform == RuntimePlatform.IPhonePlayer && !vrOn && running && nm != null && heroOn && hero != null
            && heroMode == 0 && !hero.Rising && !hero.Broken && !riding && !heroNoclip && heroCC != null && heroCC.enabled;
        if (want && heroBoxOn && heroBoxWith == nm && heroBoxOf == heroCC.transform)
        {
            VrNotIntoPeople();
            return;
        }
        if (!want && !heroBoxOn) return;
        if (heroBoxOn && heroBoxWith != null && heroBoxOf != null)
            try { heroBoxWith.UnregisterCar(heroBoxOf); } catch (Exception) { }
        heroBoxOn = false;
        if (!want) return;
        try
        {
            // his size (a little narrower than his mover: he's pushing with his body, not his capsule's skin)
            nm.RegisterMover(heroCC.transform, Delirium.Ragdoll.DeliriumRagdolls.MoverKind.Object, new Vector3(0.42f, 1.7f, 0.42f), true, false, false, new Vector3(0f, 0.88f, 0f));
            heroBoxOn = true;
            heroBoxWith = nm;
            heroBoxOf = heroCC.transform;
        }
        catch (Exception e) { Debug.LogWarning("[Sandbox] the hero's body box: " + e.Message); }
    }

    // The hostiles on their clips as boxes too (as his): a ragdoll (the hero dived or knocked down, a man thrown)
    // meets a man standing on his clips, not through him; NM took only ragdolls. Each one's box goes as he's ragdolled
    // (the bridge drops a ragdoll's own box at once: his body was in it).
    readonly HashSet<Transform> botBoxes = new HashSet<Transform>();
    Delirium.Ragdoll.DeliriumRagdolls botBoxesWith;
    readonly HashSet<Transform> botBoxesWant = new HashSet<Transform>();

    void BotBodyBoxes()
    {
        if (botBoxesWith != null && botBoxesWith != nm)
        {
            foreach (var t in botBoxes) if (t != null) try { botBoxesWith.UnregisterCar(t); } catch (Exception) { }
            botBoxes.Clear();
        }
        botBoxesWith = nm;
        if (nm == null) return;
        botBoxesWant.Clear();
        if (running)
            foreach (var b in bots)
            {
                var m = b.M;
                if (m?.Body == null || b.Mode != 0 || b.Climbing || m.Killed || m.Rising || m.Broken) continue;
                botBoxesWant.Add(m.Body.transform);
            }
        foreach (var t in botBoxes.ToList())
            if (t == null || !botBoxesWant.Contains(t))
            {
                if (t != null) try { nm.UnregisterCar(t); } catch (Exception) { }
                botBoxes.Remove(t);
            }
        foreach (var t in botBoxesWant)
            if (!botBoxes.Contains(t))
                try
                {
                    // a man's size, his feet at his origin; it knocks nobody over (only ragdolls meet it)
                    nm.RegisterMover(t, Delirium.Ragdoll.DeliriumRagdolls.MoverKind.Object, new Vector3(0.42f, 1.7f, 0.42f), false, false, false, new Vector3(0f, 0.88f, 0f));
                    botBoxes.Add(t);
                }
                catch (Exception e) { Debug.LogWarning("[Bots] a man's body box: " + e.Message); }
    }
}
