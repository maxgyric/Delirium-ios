// What Garry's Mod weapons leave in the world a while: sprite trails, their emitters' particles (each a sprite with the
// addon's own material, drawn with the see-through things: GmodRender.cs), impacts; and the weapons' icons for the
// Mods browser (materials/entities/<class>.png, the spawn menu's).
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    readonly Dictionary<string, GwTexture> gwIcons = new Dictionary<string, GwTexture>(StringComparer.OrdinalIgnoreCase);
    // a weapon's icon (Garry's Mod's spawn menu's): materials/entities/<class>.png, its vgui/entities one, its select icon
    Texture GwIcon(string cls)
    {
        if (cls == null || gw == null) return null;
        if (!gwIcons.TryGetValue(cls, out var t))
        {
            foreach (string n in new[] { "entities/" + cls + ".png", "entities/" + cls + ".jpg", "entities/" + cls, "vgui/entities/" + cls, "vgui/hud/" + cls, "weapons/" + cls, "vgui/gfx/vgui/" + cls })
            {
                if (n.EndsWith(".png") || n.EndsWith(".jpg")) { var p = GwTexOf(n); if (!p.Error) { t = p; break; } continue; }
                if (GwReadFile("materials/" + n + ".vmt") == null) continue;
                var m = GwMaterialOf(n);
                if (m.Base != null && !m.Base.Error && m.Base.Kind == null) { t = m.Base; break; }
            }
            gwIcons[cls] = t;
        }
        if (gwListed) GwTexturesUpdate(); // (the browser's open: nothing of the weapon's is drawn)
        return t != null ? GwPicture(t, 0) : null;
    }

    static Color32 GwColor(CallbackArguments a, int i) => new Color32((byte)Mathf.Clamp((float)D(a[i], 255), 0f, 255f), (byte)Mathf.Clamp((float)D(a[i + 1], 255), 0f, 255f), (byte)Mathf.Clamp((float)D(a[i + 2], 255), 0f, 255f), (byte)Mathf.Clamp((float)D(a[i + 3], 255), 0f, 255f));

    // ------------------------------------------------------------------ trails
    // util.SpriteTrail(ent, ..., startWidth, endWidth, lifetime, material): where it's been, a fading strip
    sealed class GwTrailOf { public int Ent; public GwMat Mat; public float W0, W1, Life; public Color32 C; public readonly List<(Vector3 p, float t)> Pts = new List<(Vector3, float)>(); }
    readonly List<GwTrailOf> gwTrails = new List<GwTrailOf>();
    void GwTrail(CallbackArguments a)
    {
        gwTrails.Add(new GwTrailOf { Ent = (int)a[0].Number, Mat = GwMaterialOf(a[1].CastToString()), W0 = (float)a[2].Number * kSrc, W1 = (float)a[3].Number * kSrc, Life = Mathf.Max(0.05f, (float)a[4].Number), C = GwColor(a, 5) });
    }
    void GwTrailsDraw()
    {
        for (int i = gwTrails.Count - 1; i >= 0; i--)
        {
            var tr = gwTrails[i];
            bool alive = gwEnts.TryGetValue(tr.Ent, out var e) && e.Go != null;
            if (alive && (tr.Pts.Count == 0 || (tr.Pts[tr.Pts.Count - 1].p - e.Go.transform.position).sqrMagnitude > 1e-5f)) tr.Pts.Add((e.Go.transform.position, Time.time));
            tr.Pts.RemoveAll(p => Time.time - p.t > tr.Life);
            if (!alive && tr.Pts.Count == 0) { gwTrails.RemoveAt(i); continue; }
            if (tr.Pts.Count < 2 || !GwRoom(tr.Pts.Count * 2)) continue;
            gwrBeam.Clear();
            foreach (var p in tr.Pts)
            {
                float k = (Time.time - p.t) / tr.Life;
                var c = tr.C;
                c.a = (byte)(tr.C.a * (1f - k));
                if (tr.Mat.Additive) { c.r = (byte)(c.r * (1f - k)); c.g = (byte)(c.g * (1f - k)); c.b = (byte)(c.b * (1f - k)); }
                gwrBeam.Add((p.p, Mathf.Lerp(tr.W0, tr.W1, k), k, c));
            }
            GwBeamPut(tr.Mat);
        }
    }

    // ------------------------------------------------------------------ particles
    // CLuaParticle's: their own motion (Source's: gravity, air resistance, a bounce off the world), size, alpha and roll
    sealed class GwPart
    {
        public GwMat Mat;
        public Vector3 P, V, G;
        public float Born, Die, Sa, Ea, Ss, Es, Sl, El, Roll, RollD, Air, Bounce;
        public bool Hit;
        public Color32 C;
    }
    readonly List<GwPart> gwParts = new List<GwPart>();
    void GwParticle(CallbackArguments a)
    {
        int most = OnQuest ? 250 : 900;
        if (gwParts.Count >= most) gwParts.RemoveAt(0);
        float N(int i, float d = 0f) => (float)D(a[i], d);
        var m = GwMaterialOf(a[0].CastToString());
        if (m.NoDraw || m.Refract) return; // (a shimmer: too dear by the hundred)
        gwParts.Add(new GwPart
        {
            Mat = m, P = FromSrc(N(1), N(2), N(3)), V = DirFromSrc(N(4), N(5), N(6)) * kSrc, G = DirFromSrc(N(7), N(8), N(9)) * kSrc,
            Born = Time.time, Die = Mathf.Clamp(N(10, 1f), 0.01f, 60f), Sa = N(11, 255f), Ea = N(12), Ss = N(13, 1f) * kSrc, Es = N(14, 1f) * kSrc,
            Roll = N(15), RollD = N(16), Air = N(17), C = new Color32((byte)Mathf.Clamp(N(18, 255f), 0f, 255f), (byte)Mathf.Clamp(N(19, 255f), 0f, 255f), (byte)Mathf.Clamp(N(20, 255f), 0f, 255f), 255),
            Hit = a[21].CastToBool(), Bounce = N(22), Sl = N(23) * kSrc, El = N(24) * kSrc,
        });
    }
    void GwParticlesUpdate(float dt)
    {
        int rays = 0;
        for (int i = gwParts.Count - 1; i >= 0; i--)
        {
            var p = gwParts[i];
            if (Time.time - p.Born >= p.Die) { gwParts[i] = gwParts[gwParts.Count - 1]; gwParts.RemoveAt(gwParts.Count - 1); continue; }
            p.V += p.G * dt;
            if (p.Air > 0f) p.V *= Mathf.Max(0f, 1f - p.Air * 0.01f * dt * 1.0f);
            Vector3 step = p.V * dt;
            if (p.Hit && step.sqrMagnitude > 1e-8f && rays++ < 40 && Physics.Raycast(p.P, step.normalized, out var h, step.magnitude + 0.01f, VrWorldMask(), QueryTriggerInteraction.Ignore))
            {
                p.P = h.point + h.normal * 0.005f;
                p.V = Vector3.Reflect(p.V, h.normal) * Mathf.Clamp01(p.Bounce);
            }
            else p.P += step;
            p.Roll += p.RollD * dt;
        }
    }
    void GwParticlesDraw()
    {
        if (gwParts.Count == 0 || cam == null) return;
        // (far ones first: they're laid over each other)
        Vector3 eye = cam.transform.position, fw = cam.transform.forward;
        gwParts.Sort((x, y) => Vector3.Dot(y.P - eye, fw).CompareTo(Vector3.Dot(x.P - eye, fw)));
        foreach (var p in gwParts)
        {
            if (!GwRoom(4)) return;
            if (Vector3.Dot(p.P - eye, fw) < 0.02f) continue;
            float k = Mathf.Clamp01((Time.time - p.Born) / p.Die), s = Mathf.Lerp(p.Ss, p.Es, k), len = Mathf.Lerp(p.Sl, p.El, k);
            var c = p.C;
            c.a = (byte)Mathf.Clamp(Mathf.Lerp(p.Sa, p.Ea, k), 0f, 255f);
            if (p.Mat.Additive && !p.Mat.VertexAlpha) { c.r = (byte)(c.r * c.a / 255); c.g = (byte)(c.g * c.a / 255); c.b = (byte)(c.b * c.a / 255); }
            GwShape(GwStateOf(p.Mat, false));
            c = GwSeen(p.Mat, c);
            if (len > 0.0001f && p.V.sqrMagnitude > 1e-6f)
            {
                Vector3 d = p.V.normalized * len, side = Vector3.Cross(d, p.P - eye).normalized * (s * 0.5f);
                GwQuadPut(p.P - side, p.P + side, p.P + side - d, p.P - side - d, 0f, 0f, 1f, 1f, c);
                continue;
            }
            float cs = Mathf.Cos(p.Roll) * s, sn = Mathf.Sin(p.Roll) * s;
            Vector3 r = gwrRight * cs + gwrUp * sn, u = gwrUp * cs - gwrRight * sn;
            GwQuadPut(p.P - r + u, p.P + r + u, p.P + r - u, p.P - r - u, 0f, 0f, 1f, 1f, c);
        }
    }

    // the weapon's own impact left to the game (its DoImpactEffect said so): the hole and dust where it struck
    void GwImpact(CallbackArguments a)
    {
        Vector3 at = FromSrc(a[0].Number, a[1].Number, a[2].Number), n = DirFromSrc(a[3].Number, a[4].Number, a[5].Number).normalized;
        Vector3 dir = DirFromSrc(a[6].Number, a[7].Number, a[8].Number).normalized;
        if (Physics.Raycast(at + n * 0.05f, -n, out var hit, 0.2f, VrWorldMask(), QueryTriggerInteraction.Ignore)) FxImpact(hit.point, hit.normal, dir, hit.collider, hit.triangleIndex, 1f);
    }

    bool gwOwnCrosshair;
}
