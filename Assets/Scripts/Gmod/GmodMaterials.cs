// Garry's Mod's materials and textures for what addons draw (GmodRender.cs) and their models (GmodModel.cs): a .vmt
// read as Source reads it (its shader, $basetexture, $additive, $translucent, $vertexcolor, $phong..., patches, the
// proxies that animate it), CreateMaterial's, render targets, and the map's own materials under names an addon can
// look up and change. A .vtf's frames are decoded natively on a thread as they're needed and put in the picture when
// they're ready; pictures of Garry's Mod's own that a phone hasn't got (a glow, a puff of smoke, a laser) are made here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dpack_set(byte[] paths);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dpack_read(byte[] path);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvtf_info(byte[] path, int[] info);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvtf_frame(byte[] path, int maxSide, int frame, int[] info);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dvtf_rgba(byte[] outRgba, int cap);
    static readonly object gwNative = new object(); // (the reader keeps one file's bytes at a time)

    // a file of the addons: loose on the disk (an addon as a folder), else in its .gma
    byte[] GwReadFile(string path)
    {
        string loose = gw?.Find(path);
        if (loose != null) { try { return File.ReadAllBytes(loose); } catch (Exception) { } }
        lock (gwNative)
        {
            int n = dpack_read(Z(path));
            if (n < 0) return null;
            var b = new byte[n];
            dvtf_rgba(b, n);
            return b;
        }
    }
    string GwVtfSpec(string name)
    {
        string path = "materials/" + name + ".vtf";
        return gw?.Find(path) ?? path;
    }

    // ------------------------------------------------------------------ textures
    sealed class GwTexture
    {
        public string Name;
        public int W = 32, H = 32, Count = 1, Flags;
        public bool Alpha, Error, Linear;
        public Texture[] Frames;
        public byte[] Asked;                 // (a frame asked of the thread)
        public RenderTexture Rt;
        public byte[] Raw;                   // (a .png's or .jpg's bytes: made a picture when it's first drawn)
        public string Kind;                  // (a picture made here)
    }
    readonly Dictionary<string, GwTexture> gwTex = new Dictionary<string, GwTexture>(StringComparer.OrdinalIgnoreCase);
    static string GwTexName(string name)
    {
        name = (name ?? "").Replace('\\', '/').Trim().Trim('/').ToLowerInvariant();
        if (name.StartsWith("materials/")) name = name.Substring(10);
        if (name.EndsWith(".vtf") || name.EndsWith(".vmt")) name = name.Substring(0, name.Length - 4);
        return name;
    }

    // a texture by name: what it says of itself at once, its pictures when they're drawn
    GwTexture GwTexOf(string name, bool linear = false)
    {
        name = GwTexName(name);
        string key = linear ? name + "|n" : name;
        if (gwTex.TryGetValue(key, out var t)) return t;
        t = new GwTexture { Name = name, Linear = linear };
        gwTex[key] = t;
        if (name == "") { t.Error = true; return t; }
        if (name.EndsWith(".png") || name.EndsWith(".jpg") || name.EndsWith(".jpeg"))
        {
            var b = GwReadFile("materials/" + name) ?? GwReadFile(name);
            if (b != null && GwPicSize(b, out t.W, out t.H)) { t.Raw = b; t.Frames = new Texture[1]; t.Alpha = true; }
            else t.Error = true;
            return t;
        }
        var info = new int[5];
        if (dvtf_info(Z(GwVtfSpec(name)), info) == 0)
        {
            t.W = info[0]; t.H = info[1]; t.Count = Mathf.Max(1, info[2]); t.Flags = info[3]; t.Alpha = info[4] != 0;
            t.Frames = new Texture[t.Count];
            t.Asked = new byte[t.Count];
            return t;
        }
        t.Kind = GwMadeKind(name);
        if (t.Kind != null) { t.Frames = new Texture[1]; t.W = t.H = t.Kind == "white" ? 4 : 128; t.Alpha = true; }
        else t.Error = true;
        return t;
    }
    // a .png's or .jpg's size, from its first bytes
    static bool GwPicSize(byte[] b, out int w, out int h)
    {
        w = h = 0;
        if (b.Length > 24 && b[0] == 0x89 && b[1] == 'P') { w = b[16] << 24 | b[17] << 16 | b[18] << 8 | b[19]; h = b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23]; return w > 0 && h > 0; }
        if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
            for (int i = 2; i + 9 < b.Length;)
            {
                if (b[i] != 0xFF) { i++; continue; }
                int k = b[i + 1];
                if (k >= 0xC0 && k <= 0xCF && k != 0xC4 && k != 0xC8 && k != 0xCC) { h = b[i + 5] << 8 | b[i + 6]; w = b[i + 7] << 8 | b[i + 8]; return w > 0 && h > 0; }
                i += k == 0xFF ? 1 : k >= 0xD0 && k <= 0xD9 || k == 1 ? 2 : 2 + (b[i + 2] << 8 | b[i + 3]);
            }
        return false;
    }
    // (the main thread: a picture can only be made there)
    Texture GwSettle(GwTexture t)
    {
        if (t.Kind != null) return t.Frames[0] = GwMadeUp(t.Kind);
        if (t.Raw == null || !OnMain) return null;
        var p = new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = t.Name };
        bool ok = p.LoadImage(t.Raw, true);
        t.Raw = null;
        if (!ok) { Destroy(p); t.Error = true; return null; }
        return t.Frames[0] = p;
    }

    // a frame's picture, asked of the thread the first time (null till it's here)
    readonly Queue<(GwTexture t, int f)> gwTexWant = new Queue<(GwTexture, int)>();
    readonly Queue<(GwTexture t, int f, int w, int h, byte[] px)> gwTexDone = new Queue<(GwTexture, int, int, int, byte[])>();
    Thread gwTexThread;
    readonly AutoResetEvent gwTexWake = new AutoResetEvent(false);
    Texture GwPicture(GwTexture t, int frame)
    {
        if (t == null || t.Error) return null;
        if (t.Rt != null) return t.Rt;
        int f = t.Count > 1 ? ((frame % t.Count) + t.Count) % t.Count : 0;
        if (t.Frames == null) return null;
        var p = t.Frames[f];
        if (p == null && t.Asked == null) return GwSettle(t);
        if (p != null) return p;
        GwAsk(t, f);
        // (an animation's frame not here yet: the nearest one that is)
        if (t.Count > 1) for (int i = 1; i < t.Count; i++) { var q = t.Frames[(f - i + t.Count) % t.Count]; if (q != null) return q; }
        return null;
    }
    void GwAsk(GwTexture t, int f)
    {
        if (t.Asked == null || t.Asked[f] != 0) return;
        t.Asked[f] = 1;
        lock (gwTexWant) gwTexWant.Enqueue((t, f));
        if (gwTexThread == null)
        {
            gwTexThread = new Thread(GwTexWork) { IsBackground = true, Name = "GMod textures", Priority = System.Threading.ThreadPriority.BelowNormal };
            gwTexThread.Start();
        }
        gwTexWake.Set();
    }
    void GwTexWork()
    {
        var info = new int[6];
        while (true)
        {
            (GwTexture t, int f) q;
            lock (gwTexWant) q = gwTexWant.Count > 0 ? gwTexWant.Dequeue() : (null, 0);
            if (q.t == null) { gwTexWake.WaitOne(2000); continue; }
            try
            {
                int side = q.t.Count > 8 ? 256 : q.t.Count > 1 || q.t.Linear ? 512 : 1024;
                if (OnQuest) side /= 2;
                byte[] px = null;
                string spec = GwVtfSpec(q.t.Name);
                lock (gwNative)
                {
                    int n = dvtf_frame(Z(spec), side, q.f, info);
                    if (n > 0) { px = new byte[n]; dvtf_rgba(px, n); }
                }
                if (px != null) GwFlip(px, info[0], info[1]);
                lock (gwTexDone) gwTexDone.Enqueue((q.t, q.f, info[0], info[1], px));
            }
            catch (Exception) { }
        }
    }
    static void GwFlip(byte[] px, int w, int h) // (the reader's rows run top down; Unity's bottom up)
    {
        int row = w * 4;
        var keep = new byte[row];
        for (int y = 0; y < h / 2; y++)
        {
            int a = y * row, b = (h - 1 - y) * row;
            Buffer.BlockCopy(px, a, keep, 0, row);
            Buffer.BlockCopy(px, b, px, a, row);
            Buffer.BlockCopy(keep, 0, px, b, row);
        }
    }
    // (each frame) the pictures read since, a few milliseconds' worth
    void GwTexturesUpdate()
    {
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 0.004f)
        {
            (GwTexture t, int f, int w, int h, byte[] px) d;
            lock (gwTexDone) { if (gwTexDone.Count == 0) return; d = gwTexDone.Dequeue(); }
            if (d.px == null || d.t.Frames == null) continue;
            var p = new Texture2D(d.w, d.h, TextureFormat.RGBA32, true, d.t.Linear) { name = d.t.Name, filterMode = (d.t.Flags & 1) != 0 ? FilterMode.Point : FilterMode.Trilinear, anisoLevel = d.t.Count > 1 ? 1 : 4 };
            p.wrapModeU = (d.t.Flags & 4) != 0 ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            p.wrapModeV = (d.t.Flags & 8) != 0 ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            p.SetPixelData(d.px, 0);
            p.Apply(true, true);
            d.t.Frames[d.f] = p;
        }
    }

    // Garry's Mod's own pictures that aren't in any addon, by what their names say: made here
    readonly Dictionary<string, Texture2D> gwMade = new Dictionary<string, Texture2D>();
    static string GwMadeKind(string name)
    {
        string Has(params string[] w) { foreach (string s in w) if (name.Contains(s)) return s; return null; }
        string kind;
        if (name == "white" || name == "color" || name == "color/white" || name.StartsWith("vgui/white") || name.Contains("debugwhite") || name.Contains("debugvertexcolor") || name == "models/shiny" || name == "white_outline") kind = "white";
        else if (Has("laser", "beam", "physcannon_bluecore", "tube", "cable", "rope", "trail", "tracer", "gunshiptracer", "bluelaser") != null) kind = Has("smoke") != null ? "smoketrail" : "beam";
        else if (Has("smoke", "dust", "cloud", "steam", "fog", "splash", "blood", "debris") != null) kind = "smoke";
        else if (Has("ring", "shockwave", "select") != null) kind = "ring";
        else if (Has("spark", "yellowflare") != null) kind = "spark";
        else if (Has("glow", "flare", "light", "muzzle", "flash", "fire", "flame", "plasma", "energy", "orb", "ball", "sun", "star", "halo") != null) kind = "glow";
        else if (name.StartsWith("sprites/") || name.StartsWith("effects/") || name.StartsWith("particle")) kind = "glow";
        else if (Has("gradient") != null) kind = name.Contains("gradient_down") || name.Contains("gradient-d") ? "gradd" : name.Contains("gradient_up") || name.Contains("gradient-u") ? "gradu" : name.EndsWith("-r") ? "gradr" : "gradl";
        else return null;
        return kind;
    }
    Texture2D GwMadeUp(string kind)
    {
        if (gwMade.TryGetValue(kind, out var t)) return t;
        int n = kind == "white" ? 4 : 128;
        var px = new Color32[n * n];
        var rnd = new System.Random(5);
        float ox = (float)rnd.NextDouble() * 9f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f, r = Mathf.Sqrt(u * u + v * v), a;
                float c = 1f;
                switch (kind)
                {
                    case "white": a = 1f; break;
                    case "beam": a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 1.6f); break;
                    case "smoketrail": a = Mathf.Clamp01(1f - Mathf.Abs(u)) * (0.5f + 0.7f * Mathf.PerlinNoise(u * 2f + ox, v * 4f + 3f)); break;
                    case "smoke":
                    {
                        float q = Mathf.PerlinNoise(u * 2.2f + ox, v * 2.2f + 7f) * 0.65f + Mathf.PerlinNoise(u * 5f + 2f, v * 5f + ox) * 0.35f;
                        a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) * 1.5f)) * Mathf.Clamp01(q * 1.5f - 0.15f);
                        c = 0.75f + 0.25f * q;
                        break;
                    }
                    case "ring": a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.8f) / 0.12f); a *= a; break;
                    case "spark": a = Mathf.Clamp01(1f - r) * Mathf.Clamp01(0.04f / (Mathf.Abs(u * v) * 3f + 0.03f)); break;
                    case "gradd": a = 0.5f - v * 0.5f; break;
                    case "gradu": a = 0.5f + v * 0.5f; break;
                    case "gradr": a = 0.5f + u * 0.5f; break;
                    case "gradl": a = 0.5f - u * 0.5f; break;
                    default: a = Mathf.Clamp01(1f - r); a = a * a * a + 0.25f * a * a * (1f - r); break;
                }
                a = Mathf.Clamp01(a);
                // (its light is in its colour too: many are only added, their alpha never looked at)
                bool lit = kind == "glow" || kind == "beam" || kind == "ring" || kind == "spark";
                byte b = (byte)(255f * (lit ? Mathf.Pow(a, 0.45f) : c));
                px[y * n + x] = new Color32(b, b, b, (byte)(255f * a));
            }
        t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "GMod " + kind, wrapMode = TextureWrapMode.Clamp };
        if (kind == "beam" || kind == "smoketrail" || kind == "white") t.wrapMode = TextureWrapMode.Repeat;
        t.SetPixels32(px);
        t.Apply(true, true);
        gwMade[kind] = t;
        return t;
    }

    // ------------------------------------------------------------------ materials
    sealed class GwMat
    {
        public int Id;
        public string Name, Shader = "unlitgeneric";
        public readonly Dictionary<string, string> Kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<KeyValuePair<string, Dictionary<string, string>>> Proxies = new List<KeyValuePair<string, Dictionary<string, string>>>();
        public bool Error;
        public Material World;         // (the map's own: what's set on it is set on that)
        public Color WorldColor;
        public Texture WorldTex;
        // worked out of Kv
        public GwTexture Base, Bump, Detail, PhongExp, SelfMask;
        public int Frame, DetailFrame, ProxyAt = -1, ProxyEnt;
        public bool Additive, Translucent, AlphaTest, NoCull, IgnoreZ, VertexColor, VertexAlpha, SelfIllum, Phong, Rim, NoFog, Model, HalfLambert, NoDraw, Refract, EnvBaseAlpha, Modulate, Mod2x;
        public float Alpha = 1f, AlphaRef = 0.5f, PhongBoost = 1f, PhongExpo = 5f, RimBoost = 1f, RimExpo = 4f, DetailScale = 4f, DetailBlend = 1f, EnvMuch;
        public int DetailMode;
        public Vector3 Tint = Vector3.one, PhongFresnel = new Vector3(0f, 0.5f, 1f), PhongTint = Vector3.one, SelfTint = Vector3.one, EnvTint = Vector3.one;
        public Vector4 UvX = new Vector4(1f, 0f, 0f, 0f), UvY = new Vector4(0f, 1f, 0f, 0f);
        public bool AlbedoTint;
    }
    readonly List<GwMat> gwMats = new List<GwMat>();
    readonly Dictionary<string, GwMat> gwMatOf = new Dictionary<string, GwMat>(StringComparer.OrdinalIgnoreCase);
    static readonly CultureInfo kInv = CultureInfo.InvariantCulture;

    static float GwF(Dictionary<string, string> kv, string k, float d)
    {
        if (!kv.TryGetValue(k, out string s)) return d;
        s = s.Trim('[', ']', '{', '}', ' ', '"');
        int sp = s.IndexOf(' ');
        if (sp > 0) s = s.Substring(0, sp);
        return float.TryParse(s, NumberStyles.Float, kInv, out float f) ? f : d;
    }
    static Vector3 GwV(Dictionary<string, string> kv, string k, Vector3 d)
    {
        if (!kv.TryGetValue(k, out string s)) return d;
        float div = s.Contains("{") ? 255f : 1f;
        var p = s.Trim().Trim('[', ']', '{', '}').Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 1 && float.TryParse(p[0], NumberStyles.Float, kInv, out float one)) return Vector3.one * one;
        if (p.Length < 3 || !float.TryParse(p[0], NumberStyles.Float, kInv, out float x) || !float.TryParse(p[1], NumberStyles.Float, kInv, out float y) || !float.TryParse(p[2], NumberStyles.Float, kInv, out float z)) return d;
        return new Vector3(x, y, z) / div;
    }

    // a .vmt's text: its shader, its values, its proxies' (a tree two deep is all there is to them)
    static void GwVmtRead(string text, out string shader, Dictionary<string, string> kv, List<KeyValuePair<string, Dictionary<string, string>>> proxies)
    {
        shader = "";
        var toks = new List<string>();
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; continue; }
            if (c == '{' || c == '}') { toks.Add(c == '{' ? "\u0001" : "\u0002"); i++; continue; }
            int e;
            if (c == '"') { e = text.IndexOf('"', i + 1); int nl = text.IndexOf('\n', i + 1); if (e < 0 || nl >= 0 && nl < e) e = nl < 0 ? text.Length : nl; toks.Add(text.Substring(i + 1, e - i - 1).Trim('\r')); i = Math.Min(text.Length, e + 1); continue; }
            e = i;
            while (e < text.Length && !char.IsWhiteSpace(text[e]) && text[e] != '"' && text[e] != '}' && !(text[e] == '{' && e == i)) e++;
            toks.Add(text.Substring(i, Math.Max(1, e - i)));
            i = Math.Max(i + 1, e);
        }
        int depth = 0;
        var path = new List<string>();
        Dictionary<string, string> proxy = null;
        for (int i = 0; i < toks.Count; i++)
        {
            string t = toks[i];
            if (t == "\u0001") { depth++; continue; }
            if (t == "\u0002") { depth--; if (path.Count > 0) path.RemoveAt(path.Count - 1); if (depth < 3) proxy = null; continue; }
            string next = i + 1 < toks.Count ? toks[i + 1] : "";
            if (next == "\u0001")
            {
                if (depth == 0) shader = t.ToLowerInvariant();
                path.Add(t.ToLowerInvariant());
                if (path.Count >= 3 && path[path.Count - 2] == "proxies") { proxy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); proxies.Add(new KeyValuePair<string, Dictionary<string, string>>(t, proxy)); }
                continue;
            }
            if (next == "\u0002") continue;
            if (proxy != null) proxy[t] = next;
            else if (path.Count <= 1 || path[path.Count - 1] == "insert" || path[path.Count - 1] == "replace" || path[path.Count - 1].StartsWith(shader)) { if (!kv.ContainsKey(t) || path.Count > 1) kv[t] = next; }
            i++;
        }
    }

    GwMat GwMaterialOf(string name)
    {
        string key = GwTexName(name);
        if (key.StartsWith("!")) key = key.Substring(1);
        if (gwMatOf.TryGetValue(key, out var m)) return m;
        m = new GwMat { Id = gwMats.Count, Name = key };
        gwMats.Add(m);
        gwMatOf[key] = m;
        if (key.EndsWith(".png") || key.EndsWith(".jpg") || key.EndsWith(".jpeg"))
        {
            m.Kv["$basetexture"] = key; m.Kv["$translucent"] = "1"; m.Kv["$vertexcolor"] = "1"; m.Kv["$vertexalpha"] = "1"; m.Kv["$ignorez"] = "1";
        }
        else
        {
            string file = "materials/" + key + ".vmt";
            bool any = false;
            for (int k = 0; k < 5; k++)
            {
                var b = GwReadFile(file);
                if (b == null) break;
                any = true;
                GwVmtRead(System.Text.Encoding.UTF8.GetString(b), out string sh, m.Kv, m.Proxies);
                if (sh != "patch") { m.Shader = sh; break; }
                if (!m.Kv.TryGetValue("include", out string inc)) break;
                file = inc.Replace('\\', '/').ToLowerInvariant();
            }
            if (!any)
            {
                // not an addon's: the texture of that name, or a stand-in for Garry's Mod's own
                m.Kv["$basetexture"] = key;
                bool lit = key.StartsWith("models/");
                m.Kv["$vertexcolor"] = "1"; m.Kv["$vertexalpha"] = "1"; m.Kv["$nocull"] = "1";
                m.Shader = lit ? "vertexlitgeneric" : "unlitgeneric";
                var made = GwTexOf(key);
                m.Error = made.Error;
                if (!lit && made.Kind != null && made.Kind != "white" && !made.Kind.StartsWith("smoke") && !made.Kind.StartsWith("grad")) m.Kv["$additive"] = "1";
                // (its colour from its name: cable/redlaser, effects/bluelaser1)
                if (!lit && made.Kind != null && made.Kind != "white")
                    foreach (var (w, c) in new[] { ("red", "[1 .12 .1]"), ("blue", "[.25 .5 1]"), ("green", "[.2 1 .25]"), ("yellow", "[1 .85 .3]"), ("orange", "[1 .5 .12]"), ("purple", "[.7 .25 1]") })
                        if (key.Contains(w)) { m.Kv["$color"] = c; break; }
            }
        }
        GwMatWork(m);
        return m;
    }

    // its values worked out (after a change too)
    void GwMatWork(GwMat m)
    {
        var kv = m.Kv;
        bool F(string k) => GwF(kv, k, 0f) != 0f;
        string S(string k) => kv.TryGetValue(k, out string s) ? s : null;
        m.Base = S("$basetexture") != null ? GwTexOf(S("$basetexture")) : S("$iris") != null ? GwTexOf(S("$iris")) : null;
        m.Frame = (int)GwF(kv, "$frame", 0f);
        int fl = (int)GwF(kv, "$flags", 0f);
        m.Additive = F("$additive") || (fl & 128) != 0;
        m.Translucent = F("$translucent") || (fl & 2097152) != 0;
        m.AlphaTest = F("$alphatest") || (fl & 256) != 0;
        m.NoCull = F("$nocull") || (fl & 8192) != 0;
        m.IgnoreZ = F("$ignorez") || (fl & 32768) != 0;
        m.VertexColor = F("$vertexcolor") || (fl & 16) != 0;
        m.VertexAlpha = F("$vertexalpha") || (fl & 32) != 0;
        m.SelfIllum = F("$selfillum") || (fl & 64) != 0;
        m.NoDraw = F("$no_draw");
        m.NoFog = F("$nofog");
        m.HalfLambert = F("$halflambert");
        m.Model = F("$model") || m.Shader.Contains("vertexlit") || m.Shader.StartsWith("eye");
        m.Refract = m.Shader.StartsWith("refract");
        m.Alpha = GwF(kv, "$alpha", 1f);
        m.AlphaRef = GwF(kv, "$alphatestreference", 0.5f);
        if (m.AlphaRef <= 0.01f) m.AlphaRef = 0.5f;
        m.Tint = Vector3.Scale(GwV(kv, "$color", Vector3.one), GwV(kv, "$color2", Vector3.one));
        m.Modulate = m.Shader.StartsWith("modulate");
        m.Mod2x = m.Modulate && F("$mod2x");
        if (m.Mod2x) m.Tint *= 2.297f; // (Source doubles it in gamma space: a middle grey leaves what's there as it is)
        m.Phong = F("$phong");
        m.Bump = m.Model && S("$bumpmap") != null ? GwTexOf(S("$bumpmap"), true) : null;
        m.PhongExp = m.Phong && S("$phongexponenttexture") != null ? GwTexOf(S("$phongexponenttexture"), true) : null;
        m.PhongBoost = GwF(kv, "$phongboost", 1f);
        m.PhongExpo = GwF(kv, "$phongexponent", 5f);
        m.PhongFresnel = GwV(kv, "$phongfresnelranges", new Vector3(0f, 0.5f, 1f));
        m.PhongTint = GwV(kv, "$phongtint", Vector3.one);
        m.AlbedoTint = F("$phongalbedotint");
        m.Rim = F("$rimlight");
        m.RimBoost = GwF(kv, "$rimlightboost", 1f);
        m.RimExpo = GwF(kv, "$rimlightexponent", 4f);
        m.SelfMask = S("$selfillummask") != null ? GwTexOf(S("$selfillummask"), true) : null;
        m.SelfTint = GwV(kv, "$selfillumtint", Vector3.one);
        m.Detail = S("$detail") != null ? GwTexOf(S("$detail")) : null;
        if (m.Detail != null && m.Detail.Error) m.Detail = null;
        m.DetailFrame = (int)GwF(kv, "$detailframe", 0f);
        m.DetailScale = GwF(kv, "$detailscale", 4f);
        m.DetailBlend = GwF(kv, "$detailblendfactor", 1f);
        m.DetailMode = (int)GwF(kv, "$detailblendmode", 0f);
        m.EnvMuch = S("$envmap") != null ? 1f : 0f;
        m.EnvTint = GwV(kv, "$envmaptint", Vector3.one);
        m.EnvBaseAlpha = F("$basealphaenvmapmask");
        if (S("$basetexturetransform") != null) GwUv(S("$basetexturetransform"), out m.UvX, out m.UvY);
        else { m.UvX = new Vector4(1f, 0f, 0f, 0f); m.UvY = new Vector4(0f, 1f, 0f, 0f); }
        if (m.World != null && OnMain) GwWorldPaint(m);
    }
    // "center .5 .5 scale 1 1 rotate 0 translate 0 0", or a matrix set by the Lua (16 numbers)
    static void GwUv(string s, out Vector4 x, out Vector4 y)
    {
        x = new Vector4(1f, 0f, 0f, 0f); y = new Vector4(0f, 1f, 0f, 0f);
        var p = s.Trim('"', '[', ']', ' ').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        float N(int i) => i < p.Length && float.TryParse(p[i], NumberStyles.Float, kInv, out float f) ? f : 0f;
        if (p.Length >= 16) { x = new Vector4(N(0), N(1), 0f, N(3)); y = new Vector4(N(4), N(5), 0f, N(7)); return; }
        Vector2 c = Vector2.one * 0.5f, sc = Vector2.one, tr = Vector2.zero;
        float rot = 0f;
        for (int i = 0; i < p.Length; i++)
            switch (p[i].ToLowerInvariant())
            {
                case "center": c = new Vector2(N(i + 1), N(i + 2)); i += 2; break;
                case "scale": sc = new Vector2(N(i + 1), N(i + 2)); i += 2; break;
                case "rotate": rot = N(++i); break;
                case "translate": tr = new Vector2(N(i + 1), N(i + 2)); i += 2; break;
            }
        float cs = Mathf.Cos(rot * Mathf.Deg2Rad), sn = Mathf.Sin(rot * Mathf.Deg2Rad);
        x = new Vector4(cs * sc.x, -sn * sc.y, 0f, 0f); y = new Vector4(sn * sc.x, cs * sc.y, 0f, 0f);
        x.w = c.x + tr.x - (x.x * c.x + x.y * c.y); y.w = c.y + tr.y - (y.x * c.x + y.y * c.y);
    }

    // proxies: what animates a material each frame, for who's drawn with it (an addon's own: matproxy.Add)
    readonly HashSet<string> gwLuaProxies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    void GwProxies(GwMat m, int ent)
    {
        if (m.Proxies.Count == 0 || m.ProxyAt == Time.frameCount && m.ProxyEnt == ent) return;
        m.ProxyAt = Time.frameCount;
        m.ProxyEnt = ent;
        bool changed = false;
        foreach (var p in m.Proxies)
        {
            var v = p.Value;
            string Var(string k, string d) => v.TryGetValue(k, out string s) ? s : d;
            if (gwLuaProxies.Contains(p.Key)) { gw.Call("__gmod_proxy", p.Key, m.Id, ent); continue; }
            switch (p.Key.ToLowerInvariant())
            {
                case "animatedtexture":
                {
                    string fr = Var("animatedtextureframenumvar", "$frame");
                    var tx = string.Equals(Var("animatedtexturevar", "$basetexture"), "$detail", StringComparison.OrdinalIgnoreCase) ? m.Detail : m.Base;
                    if (tx == null || tx.Count < 2) break;
                    m.Kv[fr] = ((int)(Time.time * GwF(v, "animatedtextureframerate", 15f)) % tx.Count).ToString(kInv);
                    changed = true;
                    break;
                }
                case "texturescroll":
                {
                    float rate = GwF(v, "texturescrollrate", 1f), a = GwF(v, "texturescrollangle", 0f) * Mathf.Deg2Rad, t = Time.time * rate;
                    float sc = GwF(v, "texturescale", 1f);
                    m.Kv[Var("texturescrollvar", "$basetexturetransform")] = string.Format(kInv, "{0} 0 0 {1} 0 {0} 0 {2} 0 0 1 0 0 0 0 1", sc, Mathf.Repeat(Mathf.Cos(a) * t, 1f), Mathf.Repeat(Mathf.Sin(a) * t, 1f));
                    changed = true;
                    break;
                }
                case "sine":
                {
                    float lo = GwF(v, "sinemin", -1f), hi = GwF(v, "sinemax", 1f), per = Mathf.Max(0.001f, GwF(v, "sineperiod", 1f));
                    m.Kv[Var("resultvar", "$alpha")] = ((lo + hi) * 0.5f + (hi - lo) * 0.5f * Mathf.Sin((Time.time - GwF(v, "timeoffset", 0f)) * 2f * Mathf.PI / per)).ToString(kInv);
                    changed = true;
                    break;
                }
                case "uniformnoise":
                case "gaussiannoise":
                    m.Kv[Var("resultvar", "$alpha")] = UnityEngine.Random.Range(GwF(v, "minval", 0f), GwF(v, "maxval", 1f)).ToString(kInv);
                    changed = true;
                    break;
            }
        }
        if (changed) GwMatWork(m);
    }

    // ------------------------------------------------------------------ the map's own materials
    // under names an addon can find (game.GetWorld():GetMaterials()) and paint: a texture or a colour set on one is
    // set on the map's; put back when it says so, or when the weapons are read again
    readonly Dictionary<Material, GwMat> gwWorldMats = new Dictionary<Material, GwMat>();
    static readonly int kGwBase = Shader.PropertyToID("_MainTex"), kGwCol = Shader.PropertyToID("_Color");
    GwMat GwWorldMat(Material u)
    {
        if (u == null) return null;
        if (gwWorldMats.TryGetValue(u, out var m)) return m;
        if (!u.HasProperty(kGwBase)) return null;
        string n = GwTexName(u.name.Replace(" (Instance)", "").Replace(' ', '_'));
        string key = "map/" + n;
        for (int i = 2; gwMatOf.ContainsKey(key); i++) key = "map/" + n + "_" + i;
        m = new GwMat { Id = gwMats.Count, Name = key, Shader = "lightmappedgeneric", World = u, WorldTex = u.GetTexture(kGwBase), WorldColor = u.HasProperty(kGwCol) ? u.GetColor(kGwCol) : Color.white };
        gwMats.Add(m);
        gwMatOf[key] = m;
        gwWorldMats[u] = m;
        var t = new GwTexture { Name = key + "_own", Frames = new[] { m.WorldTex != null ? m.WorldTex : Texture2D.whiteTexture }, W = m.WorldTex != null ? m.WorldTex.width : 4, H = m.WorldTex != null ? m.WorldTex.height : 4 };
        gwTex[t.Name] = t;
        m.Kv["$basetexture"] = t.Name;
        m.Base = t;
        if (u.HasProperty("_Cutoff") && u.GetFloat("_Cutoff") > 0.01f) { m.Kv["$alphatest"] = "1"; m.Kv["$flags"] = "256"; }
        return m;
    }
    void GwWorldPaint(GwMat m)
    {
        if (m.World == null || m.Base == null) return;
        bool own = m.Base.Name == m.Name + "_own";
        var p = own ? m.WorldTex : GwPicture(m.Base, m.Frame);
        if (p != null || own) m.World.SetTexture(kGwBase, p);
        if (!own && p == null) gwWorldLate.Add(m); // (its picture's still being read)
        var c = m.WorldColor;
        if (m.World.HasProperty(kGwCol)) m.World.SetColor(kGwCol, new Color(c.r * m.Tint.x, c.g * m.Tint.y, c.b * m.Tint.z, c.a));
        m.World.SetTextureOffset(kGwBase, own && m.UvX.w == 0f && m.UvY.w == 0f ? Vector2.zero : new Vector2(m.UvX.w, -m.UvY.w));
    }
    readonly HashSet<GwMat> gwWorldLate = new HashSet<GwMat>();
    void GwWorldUpdate()
    {
        if (gwWorldLate.Count == 0) return;
        var l = new List<GwMat>(gwWorldLate);
        gwWorldLate.Clear();
        foreach (var m in l) GwWorldPaint(m);
    }
    void GwWorldBack()
    {
        foreach (var kv in gwWorldMats)
        {
            if (kv.Key == null) continue;
            kv.Key.SetTexture(kGwBase, kv.Value.WorldTex);
            if (kv.Key.HasProperty(kGwCol)) kv.Key.SetColor(kGwCol, kv.Value.WorldColor);
            kv.Key.SetTextureOffset(kGwBase, Vector2.zero);
        }
        gwWorldMats.Clear();
        gwWorldLate.Clear();
    }

    // ------------------------------------------------------------------ what the Lua asks of them
    GwMat GwMatId(DynValue v) { int i = v.Type == DataType.Number ? (int)v.Number : -1; return i >= 0 && i < gwMats.Count ? gwMats[i] : null; }
    void GwMaterialsHost(GmodLua L)
    {
        DynValue Nil = DynValue.Nil;
        DynValue N(double d) => DynValue.NewNumber(d);
        DynValue TexInfo(GwTexture t) => t == null ? Nil : DynValue.NewTuple(DynValue.NewString(t.Name), N(t.W), N(t.H), N(t.Count), DynValue.NewBoolean(t.Error), DynValue.NewBoolean(t.Alpha));
        L.Def("mat_get", a =>
        {
            var m = GwMaterialOf(a[0].CastToString());
            return DynValue.NewTuple(N(m.Id), DynValue.NewString(m.Name), DynValue.NewBoolean(m.Error), DynValue.NewString(m.Shader));
        });
        L.Def("mat_make", a =>
        {
            string key = GwTexName(a[0].CastToString());
            if (!gwMatOf.TryGetValue(key, out var m) || m.World != null) { m = new GwMat { Id = gwMats.Count, Name = key }; gwMats.Add(m); gwMatOf[key] = m; }
            m.Shader = (a[1].CastToString() ?? "unlitgeneric").ToLowerInvariant();
            m.Error = false;
            m.Kv.Clear();
            m.Proxies.Clear();
            if (a[2].Type == DataType.Table)
                foreach (var kv in a[2].Table.Pairs)
                {
                    if (kv.Value.Type == DataType.Table) // (Proxies = { Name = {...} })
                    {
                        foreach (var p in kv.Value.Table.Pairs)
                            if (p.Value.Type == DataType.Table)
                            {
                                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var q in p.Value.Table.Pairs) d[q.Key.CastToString() ?? ""] = q.Value.CastToString() ?? "";
                                m.Proxies.Add(new KeyValuePair<string, Dictionary<string, string>>(p.Key.CastToString() ?? "", d));
                            }
                        continue;
                    }
                    string v = kv.Value.Type == DataType.Boolean ? (kv.Value.Boolean ? "1" : "0") : kv.Value.CastToString() ?? kv.Value.ToPrintString();
                    m.Kv[kv.Key.CastToString() ?? ""] = v;
                }
            GwMatWork(m);
            return DynValue.NewTuple(N(m.Id), DynValue.NewString(m.Name), DynValue.False, DynValue.NewString(m.Shader));
        });
        L.Def("mat_val", a => { var m = GwMatId(a[0]); return m != null && m.Kv.TryGetValue(a[1].CastToString() ?? "", out string s) ? DynValue.NewString(s) : Nil; });
        L.Def("mat_keys", a => { var m = GwMatId(a[0]); var t = new Table(L.Lua); if (m != null) foreach (var kv in m.Kv) t[kv.Key] = kv.Value; return DynValue.NewTable(t); });
        L.Def("mat_proxy", a =>
        {
            var m = GwMatId(a[0]); var t = new Table(L.Lua);
            string n = a[1].CastToString();
            if (m != null) foreach (var x in m.Proxies) if (string.Equals(x.Key, n, StringComparison.OrdinalIgnoreCase)) { foreach (var kv in x.Value) t[kv.Key] = kv.Value; break; }
            return DynValue.NewTable(t);
        });
        L.Def("mat_set", a =>
        {
            var m = GwMatId(a[0]);
            string k = a[1].CastToString();
            if (m == null || k == null) return Nil;
            string v = a[2].Type == DataType.Number ? a[2].Number.ToString("R", kInv) : a[2].CastToString();
            if (v == null) m.Kv.Remove(k); else if (m.Kv.TryGetValue(k, out string was) && was == v) return Nil; else m.Kv[k] = v;
            GwMatWork(m);
            return Nil;
        });
        L.Def("mat_tex", a =>
        {
            var m = GwMatId(a[0]);
            if (m == null || !m.Kv.TryGetValue(a[1].CastToString() ?? "", out string s)) return Nil;
            return TexInfo(GwTexOf(s));
        });
        L.Def("tex_info", a => TexInfo(GwTexOf(a[0].CastToString())));
        L.Def("rt_get", a =>
        {
            string n = GwTexName(a[0].CastToString());
            if (!gwTex.TryGetValue(n, out var t) || t.Rt == null)
            {
                if (!OnMain) { t = new GwTexture { Name = n, W = Mathf.Max(1, (int)a[1].Number), H = Mathf.Max(1, (int)a[2].Number), Frames = new Texture[1] }; gwTex[n] = t; return TexInfo(t); }
                t = GwRtMake(n, a[1].Type == DataType.Number ? (int)a[1].Number : gwScrW, a[2].Type == DataType.Number ? (int)a[2].Number : gwScrH);
            }
            return TexInfo(t);
        });
        L.Def("proxy_add", a => { gwLuaProxies.Add(a[0].CastToString() ?? ""); return Nil; });
        L.Def("world_mats", a =>
        {
            var t = new Table(L.Lua);
            if (!OnMain) return DynValue.NewTable(t);
            int k = 1;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.GetComponentInParent<Mannequin>() != null || r.GetComponentInParent<GwHit>() != null || gunModel != null && r.transform.IsChildOf(gunModel.transform)) continue;
                foreach (var u in r.sharedMaterials)
                {
                    if (u == null || gwWorldMats.ContainsKey(u) && !seenWorld.Add(u)) continue;
                    var sh = u.shader != null ? u.shader.name : "";
                    if (!sh.StartsWith("Delirium/")) continue;
                    var m = GwWorldMat(u);
                    seenWorld.Add(u);
                    if (m != null && k < 400) t[k++] = m.Name;
                }
            }
            seenWorld.Clear();
            return DynValue.NewTable(t);
        });
    }
    readonly HashSet<Material> seenWorld = new HashSet<Material>();
    // a render target there before the Lua's thread could make it (the size it asked for kept)
    GwTexture GwRtMake(string n, int w, int h)
    {
        if (!gwTex.TryGetValue(n, out var t)) gwTex[n] = t = new GwTexture { Name = n };
        t.W = Mathf.Clamp(w, 1, 4096); t.H = Mathf.Clamp(h, 1, 4096); t.Error = false; t.Alpha = true;
        // (as big as the screen: as big as the picture it's drawn in, no more)
        float k = view != null && w >= gwScrW * 0.9f ? Mathf.Min(1f, view.width / (float)Mathf.Max(1, gwScrW)) : 1f;
        t.Rt = new RenderTexture(Mathf.Max(1, Mathf.RoundToInt(t.W * k)), Mathf.Max(1, Mathf.RoundToInt(t.H * k)), 24, RenderTextureFormat.ARGB32) { name = "GMod " + n, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        t.Rt.Create();
        return t;
    }
}
