// What Garry's Mod weapons draw: their effects' and entities' beams, sprites and quads in the world (render.*: a
// rainbow tracer, a scope's glint), sprite trails, and their HUD (surface.* / draw.*: a sniper scope's overlay, a
// crosshair) on the screen, with the addon's own textures (materials/*.vmt -> its $basetexture's .vtf, decoded
// natively; .png as it is). Also the weapons' icons for the Mods browser (materials/entities/<class>.png, the
// spawn menu's).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvtf_decode(byte[] path, int maxSide, int[] info);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvtf_rgba(byte[] outRgba, int cap);

    // ------------------------------------------------------------------ textures
    sealed class GwTexture { public Texture2D Tex; public bool Additive; public Material World; }
    readonly Dictionary<string, GwTexture> gwTex = new Dictionary<string, GwTexture>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Texture2D> gwIcons = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
    Texture2D gwWhite;

    // a material by its Garry's Mod name ("nyan/rainbow", "scope/gdcw_scopesight", "nyan/cat.png", "vgui/x.vmt")
    GwTexture GwMaterial(string name)
    {
        name = (name ?? "").Replace('\\', '/').Trim().ToLowerInvariant();
        if (name.StartsWith("materials/")) name = name.Substring(10);
        if (name == "" || gw == null) return null;
        if (gwTex.TryGetValue(name, out var t)) return t;
        t = new GwTexture();
        try
        {
            string ext = Path.GetExtension(name);
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") t.Tex = GwLoadImage(gw.Find("materials/" + name));
            else
            {
                string bare = ext == ".vmt" || ext == ".vtf" ? name.Substring(0, name.Length - 4) : name;
                string vmt = gw.Find("materials/" + bare + ".vmt");
                string baseTex = bare;
                if (vmt != null)
                {
                    string text = File.ReadAllText(vmt);
                    var m = Regex.Match(text, "\"?\\$basetexture\"?\\s+\"?([^\"\\r\\n]+)\"?", RegexOptions.IgnoreCase);
                    if (m.Success) baseTex = m.Groups[1].Value.Trim().Replace('\\', '/').ToLowerInvariant();
                    t.Additive = Regex.IsMatch(text, "\"?\\$additive\"?\\s+\"?1", RegexOptions.IgnoreCase);
                }
                string vtf = gw.Find("materials/" + baseTex + ".vtf");
                t.Tex = vtf != null ? GwLoadVtf(vtf) : null;
                if (t.Tex == null)
                {
                    string png = gw.Find("materials/" + baseTex + ".png") ?? gw.Find("materials/" + bare + ".png");
                    if (png != null) t.Tex = GwLoadImage(png);
                }
            }
        }
        catch (Exception e) { Debug.LogWarning("[GMod] material " + name + ": " + e.Message); }
        if (t.Tex != null) t.Tex.wrapMode = TextureWrapMode.Repeat; // (a beam's or trail's texture runs again and again along it, as in Source)
        gwTex[name] = t;
        return t;
    }

    static Texture2D GwLoadImage(string file)
    {
        if (file == null || !File.Exists(file)) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        return t.LoadImage(File.ReadAllBytes(file)) ? t : null;
    }

    static Texture2D GwLoadVtf(string file)
    {
        var info = new int[2];
        int n = dvtf_decode(Z(file), 1024, info);
        if (n <= 0 || info[0] <= 0 || info[1] <= 0) return null;
        var px = new byte[n];
        dvtf_rgba(px, px.Length);
        var t = new Texture2D(info[0], info[1], TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        // (the decoder's rows run top down; Unity's bottom up)
        var flip = new byte[n];
        int row = info[0] * 4;
        for (int y = 0; y < info[1]; y++) Buffer.BlockCopy(px, y * row, flip, (info[1] - 1 - y) * row, row);
        t.LoadRawTextureData(flip);
        t.Apply(false, false);
        return t;
    }

    // a weapon's icon (Garry's Mod's spawn menu's): materials/entities/<class>.png, its vgui/entities one, its
    // WepSelectIcon
    Texture2D GwIcon(string cls)
    {
        if (cls == null || gw == null) return null;
        if (gwIcons.TryGetValue(cls, out var t)) return t;
        t = null;
        foreach (string n in new[] { "entities/" + cls + ".png", "entities/" + cls + ".jpg", "entities/" + cls, "vgui/entities/" + cls, "vgui/hud/" + cls, "weapons/" + cls, "vgui/gfx/vgui/" + cls })
        {
            var m = GwMaterial(n);
            if (m != null && m.Tex != null) { t = m.Tex; break; }
        }
        gwIcons[cls] = t;
        return t;
    }

    // ------------------------------------------------------------------ in the world: one mesh a texture a frame
    sealed class GwBatch { public GwTexture Mat; public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector2> U = new List<Vector2>(); public readonly List<Color32> C = new List<Color32>(); public readonly List<int> T = new List<int>(); public Mesh Mesh; }
    readonly Dictionary<GwTexture, GwBatch> gwBatches = new Dictionary<GwTexture, GwBatch>();
    GwTexture gwPlain;

    GwBatch GwBatchOf(string mat)
    {
        var t = GwMaterial(mat);
        if (t == null || t.Tex == null)
        {
            if (gwPlain == null) gwPlain = new GwTexture { Tex = Texture2D.whiteTexture, Additive = true };
            t = gwPlain;
        }
        if (t.World == null)
        {
            var sh = Shader.Find("Hidden/Delirium/Fx");
            if (sh == null) return null;
            t.World = FxMat(sh, t.Tex, t.Additive);
            t.World.renderQueue = 3010;
        }
        if (!gwBatches.TryGetValue(t, out var b)) gwBatches[t] = b = new GwBatch { Mat = t };
        return b;
    }

    static Color32 GwColor(GwArgs a, int i) => new Color32((byte)Mathf.Clamp((float)a[i], 0f, 255f), (byte)Mathf.Clamp((float)a[i + 1], 0f, 255f), (byte)Mathf.Clamp((float)a[i + 2], 0f, 255f), (byte)Mathf.Clamp((float)a[i + 3], 0f, 255f));
    static Color32 GwColor(CallbackArguments a, int i) => new Color32((byte)Mathf.Clamp((float)a[i].Number, 0f, 255f), (byte)Mathf.Clamp((float)a[i + 1].Number, 0f, 255f), (byte)Mathf.Clamp((float)a[i + 2].Number, 0f, 255f), (byte)Mathf.Clamp((float)a[i + 3].Number, 0f, 255f));

    // what a draw call says: its material and numbers (from one call, or from the frame's queue: H.drawq)
    sealed class GwArgs
    {
        public string Mat = "";
        public int Count;
        public readonly double[] V = new double[32];
        public double this[int i] => i < Count ? V[i] : 0.0;
        public GwArgs From(CallbackArguments a)
        {
            Mat = a[0].CastToString() ?? "";
            Count = Math.Min(a.Count, V.Length);
            for (int i = 1; i < Count; i++) V[i] = a[i].Type == DataType.Number ? a[i].Number : 0.0;
            return this;
        }
    }
    readonly GwArgs gwArgs = new GwArgs();

    // the frame's queued drawing, in one call (gmod.lua's render.*: op, material, its numbers; op 1 beam, 2 sprite,
    // 3 quad, 4 quad of four points, 5 triangle): thousands of calls a frame were the lag
    static readonly int[] kDrawLen = { 0, 14, 9, 13, 16, 19 }; // (numbers after the material)
    void GwDrawQueue(Table t, int n)
    {
        var a = gwArgs;
        int k = 1;
        while (k <= n)
        {
            int op = (int)t.Get(k).Number;
            if (op < 1 || op >= kDrawLen.Length) return;
            int len = kDrawLen[op];
            a.Mat = t.Get(k + 1).CastToString() ?? "";
            a.Count = len + 1;
            for (int i = 1; i <= len; i++) a.V[i] = t.Get(k + 1 + i).Number;
            switch (op)
            {
                case 1: GwBeam(a); break;
                case 2: GwSprite(a); break;
                case 3: GwQuad(a); break;
                case 4: GwQuad4(a); break;
                case 5: GwTri(a); break;
            }
            k += 2 + len;
        }
    }



    void GwAddQuad(GwBatch b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3, Color32 c)
    {
        int k = b.V.Count;
        if (k > 60000) return;
        b.V.Add(p0); b.V.Add(p1); b.V.Add(p2); b.V.Add(p3);
        b.U.Add(u0); b.U.Add(u1); b.U.Add(u2); b.U.Add(u3);
        b.C.Add(c); b.C.Add(c); b.C.Add(c); b.C.Add(c);
        b.T.Add(k); b.T.Add(k + 1); b.T.Add(k + 2); b.T.Add(k); b.T.Add(k + 2); b.T.Add(k + 3);
    }

    // render.DrawBeam(start, end, width, u0, u1, color): a strip facing the camera
    void GwBeam(GwArgs a)
    {
        var b = GwBatchOf(a.Mat);
        if (b == null || cam == null) return;
        Vector3 s = FromSrc(a[1], a[2], a[3]), e = FromSrc(a[4], a[5], a[6]);
        float w = (float)a[7] * kSrc * 0.5f;
        float w1 = a.Count > 14 ? (float)a[14] * kSrc * 0.5f : w; // (its width at the far end: a strip's)
        float u0 = (float)a[8], u1 = (float)a[9];
        Vector3 along = e - s;
        if (along.sqrMagnitude < 1e-8f) return;
        Vector3 side = Vector3.Cross(along, (s + e) * 0.5f - cam.transform.position).normalized;
        GwAddQuad(b, s - side * w, s + side * w, e + side * w1, e - side * w1, new Vector2(0f, u0), new Vector2(1f, u0), new Vector2(1f, u1), new Vector2(0f, u1), GwColor(a, 10)); // (Source's beams: the texture across the width, its v along)
    }

    // render.DrawSprite(pos, w, h, color): facing the camera
    void GwSprite(GwArgs a)
    {
        var b = GwBatchOf(a.Mat);
        if (b == null || cam == null) return;
        Vector3 p = FromSrc(a[1], a[2], a[3]);
        Vector3 r = cam.transform.right * ((float)a[4] * kSrc * 0.5f), u = cam.transform.up * ((float)a[5] * kSrc * 0.5f);
        GwAddQuad(b, p - r - u, p - r + u, p + r + u, p + r - u, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), GwColor(a, 6));
    }

    // render.DrawQuadEasy(pos, normal, w, h, color, rotation)
    void GwQuad(GwArgs a)
    {
        var b = GwBatchOf(a.Mat);
        if (b == null) return;
        Vector3 p = FromSrc(a[1], a[2], a[3]);
        Vector3 n = DirFromSrc(a[4], a[5], a[6]).normalized;
        if (n.sqrMagnitude < 1e-6f) n = Vector3.up;
        // its up: the world's up across the normal (Source's quad), turned by its rotation about the normal
        Vector3 up = Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up;
        up = Vector3.ProjectOnPlane(up, n).normalized;
        up = Quaternion.AngleAxis(-(float)a[13], n) * up;
        Vector3 right = Vector3.Cross(n, up).normalized;
        Vector3 r = right * ((float)a[7] * kSrc * 0.5f), u = up * ((float)a[8] * kSrc * 0.5f);
        GwAddQuad(b, p - r - u, p - r + u, p + r + u, p + r - u, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), GwColor(a, 9));
    }

    // render.DrawQuad(p1, p2, p3, p4, color)
    void GwQuad4(GwArgs a)
    {
        var b = GwBatchOf(a.Mat);
        if (b == null) return;
        Vector3 p1 = FromSrc(a[1], a[2], a[3]), p2 = FromSrc(a[4], a[5], a[6]);
        Vector3 p3 = FromSrc(a[7], a[8], a[9]), p4 = FromSrc(a[10], a[11], a[12]);
        GwAddQuad(b, p1, p2, p3, p4, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f), GwColor(a, 13));
    }

    // mesh.*: a triangle as the addon made it (its texture coordinates, its colour)
    void GwTri(GwArgs a)
    {
        var b = GwBatchOf(a.Mat);
        if (b == null) return;
        int k = b.V.Count;
        if (k > 60000) return;
        var c = GwColor(a, 16);
        for (int i = 0; i < 3; i++)
        {
            int o = 1 + i * 5;
            b.V.Add(FromSrc(a[o], a[o + 1], a[o + 2]));
            b.U.Add(new Vector2((float)a[o + 3], 1f - (float)a[o + 4])); // (Source's v down the texture: Unity's up)
            b.C.Add(c);
        }
        b.T.Add(k); b.T.Add(k + 1); b.T.Add(k + 2);
    }

    // util.SpriteTrail(ent, ..., startWidth, endWidth, lifetime, material): where it's been, a fading strip
    sealed class GwTrailOf { public int Ent; public string Mat; public float W0, W1, Life; public Color32 C; public readonly List<(Vector3 p, float t)> Pts = new List<(Vector3, float)>(); }
    readonly List<GwTrailOf> gwTrails = new List<GwTrailOf>();
    void GwTrail(CallbackArguments a)
    {
        gwTrails.Add(new GwTrailOf { Ent = (int)a[0].Number, Mat = a[1].CastToString(), W0 = (float)a[2].Number * kSrc, W1 = (float)a[3].Number * kSrc, Life = Mathf.Max(0.05f, (float)a[4].Number), C = GwColor(a, 5) });
    }
    void GwTrailsDraw()
    {
        if (cam == null) return;
        for (int i = gwTrails.Count - 1; i >= 0; i--)
        {
            var tr = gwTrails[i];
            bool alive = gwEnts.TryGetValue(tr.Ent, out var e) && e.Go != null;
            if (alive) tr.Pts.Add((e.Go.transform.position, Time.time));
            tr.Pts.RemoveAll(p => Time.time - p.t > tr.Life);
            if (!alive && tr.Pts.Count == 0) { gwTrails.RemoveAt(i); continue; }
            var b = GwBatchOf(tr.Mat);
            if (b == null) continue;
            for (int k = 1; k < tr.Pts.Count; k++)
            {
                Vector3 s = tr.Pts[k - 1].p, en = tr.Pts[k].p;
                if ((en - s).sqrMagnitude < 1e-8f) continue;
                float a0 = (Time.time - tr.Pts[k - 1].t) / tr.Life, a1 = (Time.time - tr.Pts[k].t) / tr.Life;
                float w0 = Mathf.Lerp(tr.W0, tr.W1, a0) * 0.5f, w1 = Mathf.Lerp(tr.W0, tr.W1, a1) * 0.5f;
                Vector3 side = Vector3.Cross(en - s, (s + en) * 0.5f - cam.transform.position).normalized;
                var c = tr.C;
                c.a = (byte)(tr.C.a * (1f - a0));
                GwAddQuad(b, s - side * w0, s + side * w0, en + side * w1, en - side * w1, new Vector2(0f, a0), new Vector2(1f, a0), new Vector2(1f, a1), new Vector2(0f, a1), c); // (v along, as a beam's)
            }
        }
    }

    // (each frame, after the Lua) what was drawn: one mesh a texture, drawn this frame only
    void GwDrawFlush()
    {
        GwTrailsDraw();
        foreach (var b in gwBatches.Values)
        {
            if (b.V.Count == 0) { if (b.Mesh != null && b.Mesh.vertexCount > 0) b.Mesh.Clear(); continue; }
            if (b.Mesh == null) { b.Mesh = new Mesh { name = "GMod drawn" }; b.Mesh.MarkDynamic(); }
            b.Mesh.Clear();
            b.Mesh.SetVertices(b.V);
            b.Mesh.SetUVs(0, b.U);
            b.Mesh.SetColors(b.C);
            b.Mesh.SetTriangles(b.T, 0);
            b.Mesh.RecalculateBounds();
            Graphics.DrawMesh(b.Mesh, Matrix4x4.identity, b.Mat.World, 0);
            b.V.Clear(); b.U.Clear(); b.C.Clear(); b.T.Clear();
        }
    }

    // the weapon's own impact left to the game (its DoImpactEffect said so): the hole and dust where it struck
    void GwImpact(CallbackArguments a)
    {
        Vector3 at = FromSrc(a[0].Number, a[1].Number, a[2].Number), n = DirFromSrc(a[3].Number, a[4].Number, a[5].Number).normalized;
        Vector3 dir = DirFromSrc(a[6].Number, a[7].Number, a[8].Number).normalized;
        if (Physics.Raycast(at + n * 0.05f, -n, out var hit, 0.2f, VrWorldMask(), QueryTriggerInteraction.Ignore)) FxImpact(hit.point, hit.normal, dir, hit.collider, hit.triangleIndex, 1f);
    }

    // ------------------------------------------------------------------ the HUD (in OnGUI, the screen's pixels)
    bool gwHudOn;
    bool gwOwnCrosshair;
    void GwHudDraw()
    {
        if (gw == null || gwWeaponEnt < 0 || Event.current.type != EventType.Repaint) return;
        var keep = GUI.matrix;
        GUI.matrix = Matrix4x4.identity;
        gwHudOn = true;
        try
        {
            var r = gw.Call("__gmod_weapon_hud", gwWeaponEnt);
            gwOwnCrosshair = r != null && r.CastToBool();
        }
        finally { gwHudOn = false; GUI.matrix = keep; }
    }

    GUIStyle gwHudText;
    // hud(kind, x, y, w, h, r, g, b, a, text or material)
    void GwHud(CallbackArguments a)
    {
        if (!gwHudOn) return;
        if (gwWhite == null) gwWhite = Texture2D.whiteTexture;
        string kind = a[0].CastToString();
        float x = (float)a[1].Number, y = (float)a[2].Number, w = (float)a[3].Number, h = (float)a[4].Number;
        var c = new Color((float)a[5].Number / 255f, (float)a[6].Number / 255f, (float)a[7].Number / 255f, (float)a[8].Number / 255f);
        string text = a[9].CastToString() ?? "";
        var was = GUI.color;
        GUI.color = c;
        switch (kind)
        {
            case "rect": GUI.DrawTexture(new Rect(x, y, w, h), gwWhite); break;
            case "orect":
                GUI.DrawTexture(new Rect(x, y, w, 1f), gwWhite); GUI.DrawTexture(new Rect(x, y + h - 1f, w, 1f), gwWhite);
                GUI.DrawTexture(new Rect(x, y, 1f, h), gwWhite); GUI.DrawTexture(new Rect(x + w - 1f, y, 1f, h), gwWhite);
                break;
            case "line":
            {
                // (x, y) to (w, h): a 1-pixel bar turned about its start
                Vector2 p0 = new Vector2(x, y), p1 = new Vector2(w, h);
                float len = Vector2.Distance(p0, p1);
                if (len < 0.5f) break;
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(p1.y - p0.y, p1.x - p0.x) * Mathf.Rad2Deg, p0);
                GUI.DrawTexture(new Rect(x, y - 0.5f, len, 1f), gwWhite);
                GUI.matrix = m;
                break;
            }
            case "circle":
            {
                int n = 32;
                for (int i = 0; i < n; i++)
                {
                    float t = i * Mathf.PI * 2f / n;
                    GUI.DrawTexture(new Rect(x + Mathf.Cos(t) * w - 0.5f, y + Mathf.Sin(t) * w - 0.5f, 1.5f, 1.5f), gwWhite);
                }
                break;
            }
            case "tex":
            {
                var t = GwMaterial(text);
                GUI.DrawTexture(new Rect(x, y, w, h), t != null && t.Tex != null ? t.Tex : gwWhite, ScaleMode.StretchToFill, true);
                break;
            }
            case "text":
            {
                if (gwHudText == null) gwHudText = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false };
                gwHudText.fontSize = Mathf.Clamp(Mathf.RoundToInt(w), 6, 96);
                gwHudText.normal.textColor = c;
                var content = new GUIContent(text);
                Vector2 size = gwHudText.CalcSize(content);
                int align = (int)h, ax = align % 8, ay = align / 8;
                float px = ax == 1 ? x - size.x / 2f : ax == 2 ? x - size.x : x;
                float py = ay == 1 ? y - size.y / 2f : ay == 4 ? y - size.y : y;
                GUI.color = Color.white;
                GUI.Label(new Rect(px, py, size.x + 4f, size.y + 2f), content, gwHudText);
                break;
            }
        }
        GUI.color = was;
    }
}
