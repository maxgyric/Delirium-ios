// Garry's Mod's weapons (SWEPs) from your addons, in the game: the menu's Weapon lists them (by their addon's
// category), the hero holds one, and its own Lua fires it (Fire: the left button's attack, Alt: the right button's
// (iron sights, a scope, a grenade launcher), Reload). Its bullets hit the men here (Delirium's reaction, the damage
// the weapon says), its sounds are the addon's, its explosions this game's, its projectiles (a rocket, a grenade,
// C4) things here with their own model and physics, and its effects' particles drawn here.
//
// The addons: every .gma in your GMod addons folder, the mods folder and the app's folder (and an addon folder as it
// came, with a lua/ in it), their lua/ and sound/ unpacked once to the cache on a thread (a Workshop download is
// packed: seconds each). Only addons with weapons, entities or effects in them count (and so the bases: M9K's, TFA's,
// ArcCW's). The Lua: GmodLua (one MoonSharp Lua, Assets/Resources/Gmod/gmod.lua.txt the Garry's Mod library); its
// calls into the game are the "host" functions below, in Source's units and axes (inches; x forward, y left, z up):
// Unity's = (-x, z, -y) * 0.0254, as the maps.
//
// Models: the world model (in his hand) and a projectile's, read from the addon's .gma by the native model reader
// (dmdl_static) on a thread when first needed, kept as .glb in the cache; the view model's sequences (how long a
// reload is, its sounds) from dmdl_info.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dgma_extract(byte[] gma, byte[] prefixes, byte[] outDir);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dmdl_static(byte[] spec, byte[] glb, byte[] roots, int maxSide, byte[] gun);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dsnd_decode(byte[] path, int[] info);
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern int dsnd_pcm(short[] outPcm, int cap);

    static byte[] Z(string s) => System.Text.Encoding.UTF8.GetBytes((s ?? "") + "\0");
    static string NativeError()
    {
        var b = new byte[2048];
        try { dbsp_error(b, b.Length); } catch (Exception) { return "?"; }
        int end = Array.IndexOf(b, (byte)0);
        return System.Text.Encoding.UTF8.GetString(b, 0, end < 0 ? b.Length : end);
    }

    const float kSrc = 0.0254f; // an inch
    static Vector3 FromSrc(double x, double y, double z) => new Vector3(-(float)x, (float)z, -(float)y) * kSrc;
    static Vector3 DirFromSrc(double x, double y, double z) => new Vector3(-(float)x, (float)z, -(float)y);
    static Vector3 ToSrc(Vector3 u) => new Vector3(-u.x, -u.z, u.y) / kSrc;
    static Vector3 DirToSrc(Vector3 u) => new Vector3(-u.x, -u.z, u.y);
    static DynValue V3(Vector3 v) => DynValue.NewTuple(DynValue.NewNumber(v.x), DynValue.NewNumber(v.y), DynValue.NewNumber(v.z));

    // Source's angles (pitch, yaw, roll in degrees) of a direction and an up
    static Vector3 SrcAngles(Vector3 fwdSrc, Vector3 upSrc)
    {
        fwdSrc.Normalize();
        float pitch = -Mathf.Asin(Mathf.Clamp(fwdSrc.z, -1f, 1f)) * Mathf.Rad2Deg;
        float yaw = Mathf.Atan2(fwdSrc.y, fwdSrc.x) * Mathf.Rad2Deg;
        SrcAxes(new Vector3(pitch, yaw, 0f), out _, out Vector3 r0, out Vector3 u0);
        float roll = Mathf.Atan2(-Vector3.Dot(upSrc, r0), Vector3.Dot(upSrc, u0)) * Mathf.Rad2Deg;
        return new Vector3(pitch, yaw, roll);
    }
    static void SrcAxes(Vector3 a, out Vector3 f, out Vector3 r, out Vector3 u)
    {
        float sp = Mathf.Sin(a.x * Mathf.Deg2Rad), cp = Mathf.Cos(a.x * Mathf.Deg2Rad);
        float sy = Mathf.Sin(a.y * Mathf.Deg2Rad), cy = Mathf.Cos(a.y * Mathf.Deg2Rad);
        float sr = Mathf.Sin(a.z * Mathf.Deg2Rad), cr = Mathf.Cos(a.z * Mathf.Deg2Rad);
        f = new Vector3(cp * cy, cp * sy, -sp);
        r = new Vector3(-sr * sp * cy + cr * sy, -sr * sp * sy - cr * cy, -sr * cp);
        u = new Vector3(cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp);
    }
    // a Source angle as the rotation of a thing in Unity (a model converted with Source's axes: its -X Source's forward)
    static Quaternion RotFromSrc(double p, double y, double r)
    {
        SrcAxes(new Vector3((float)p, (float)y, (float)r), out _, out Vector3 right, out Vector3 up);
        return Quaternion.LookRotation(DirFromSrc(right.x, right.y, right.z), DirFromSrc(up.x, up.y, up.z));
    }
    static Vector3 RotToSrc(Quaternion q)
    {
        Vector3 f = DirToSrc(q * Vector3.left), u = DirToSrc(q * Vector3.up);
        return SrcAngles(f, u);
    }

    // ------------------------------------------------------------------ the state
    GmodLua gw;                 // the Lua (null until loaded)
    int gwState;                // 0 not started, 1 reading the addons, 2 ready, 3 none / failed
    string gwNote = "";
    Thread gwThread;
    readonly List<string> gwRoots = new List<string>();                 // the unpacked addons' folders
    readonly List<string> gwContent = new List<string>();               // where models' files are looked for besides an addon (packs, loose folders)
    readonly Dictionary<string, string> gwAddonOf = new Dictionary<string, string>(); // an unpacked folder -> its .gma
    readonly List<string> gwFound = new List<string>();                 // what was found: each addon and what came of it (Mods > Weapons)
    readonly List<string> gwErrs = new List<string>();                  // the Lua's first errors, to show
    readonly Dictionary<string, List<string>> gwErrsOf = new Dictionary<string, List<string>>(); // each weapon's first errors
    int gwRootsLooked;
    readonly List<string> gwBad = new List<string>();                   // addons that couldn't be read, and why
    string gwSignature = "";
    volatile bool gwRescan;
    readonly Dictionary<string, string> gwModelGma = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // "models/x.mdl" -> its .gma
    int gwMainThread;
    bool OnMain => Thread.CurrentThread.ManagedThreadId == gwMainThread;
    int gwNextId = 1;
    int gwPlayer;               // the local player's entity
    int gwWeaponEnt = -1;       // the weapon in hand's entity
    string gwWeaponClass;
    static int kBuiltinGuns;    // kGuns' own (the phone's guns), GMod's after them
    string[] gwCategories = new string[0];
    int gwCategory;

    // input this frame
    bool gwAttack, gwAlt, gwReloadReq, gwUse, gwWasAttack;
    int gwKeysLast;
    float gwFov;                // the weapon's field of view (0: the game's)
    float gwFovFrom, gwFovT0, gwFovDur;

    // a thing of the Lua's in the world: a projectile, a prop
    sealed class GwEnt
    {
        public int Id;
        public string Kind, Class, Model;
        public GameObject Go;
        public Rigidbody Body;
        public GameObject Look;
        public bool Physics;
        public int LookMode = 1;     // 0 not drawn, 1 its model, 2 only its shadow: the Lua draws it
        public float Radius;
        public Vector3 Vel;          // without physics: moved by its velocity
        public int MoveType;
        public float Health = 100f;
        public int Owner = -1, Parent = -1;
        public Man Man;              // one of the men here
        public float Born;           // when the bullet's camera first saw it (GmodKillCam.cs)
    }
    readonly Dictionary<int, GwEnt> gwEnts = new Dictionary<int, GwEnt>();
    readonly Dictionary<Man, int> gwManIds = new Dictionary<Man, int>();
    readonly Dictionary<int, int> gwOwner = new Dictionary<int, int>();
    readonly List<(int id, int other, Vector3 at, Vector3 normal, float speed, Vector3 vel)> gwHits = new List<(int, int, Vector3, Vector3, float, Vector3)>();

    sealed class GwHit : MonoBehaviour
    {
        public Game G;
        public int Id;
        void OnCollisionEnter(Collision c)
        {
            if (G == null || c.contactCount == 0) return;
            var p = c.GetContact(0);
            int other = 0;
            var oh = c.collider.GetComponentInParent<GwHit>();
            if (oh != null) other = oh.Id;
            G.gwHits.Add((Id, other, p.point, p.normal, c.relativeVelocity.magnitude, c.relativeVelocity));
        }
    }

    // ------------------------------------------------------------------ loading
    // (the menu opened, the game started) the addons read on a thread, the Lua made and run there too
    void GmodWeaponsStart()
    {
        if (gwState != 0) return;
        gwMainThread = Thread.CurrentThread.ManagedThreadId;
        Script.GlobalOptions.Platform = new MoonSharp.Interpreter.Platforms.LimitedPlatformAccessor(); // (MoonSharp's setup here, on the main thread)
        // (Resources/Gmod/gmod.lua.txt: its name keeps ".lua", only ".txt" goes)
        var text = new List<(string name, string code)>();
        foreach (string n in new[] { "gmod", "gmod_draw", "gmod_view", "gmod_base" })
        {
            var lib = Resources.Load<TextAsset>("Gmod/" + n + ".lua") ?? Resources.Load<TextAsset>("Gmod/" + n);
            if (lib == null) { gwState = 3; gwNote = "no Garry's Mod library in the build"; return; }
            text.Add((n + ".lua", lib.text));
        }
        var roots = GwSearchRoots();
        string cache = Path.Combine(Application.temporaryCachePath, "gmod");
        // Garry's Mod's own content (its packs: c_ models, HL2's), when the folder's in a GarrysMod install (a PC)
        gwContent.Clear();
        foreach (string r in roots) gwContent.Add(r);
        try
        {
            if (!string.IsNullOrEmpty(gmodDir))
            {
                var up = Directory.GetParent(gmodDir.TrimEnd('/', '\\'));
                var top = up?.Parent;
                if (up != null && top != null && up.Name.Equals("garrysmod", StringComparison.OrdinalIgnoreCase)) gwContent.Add(top.FullName);
            }
        }
        catch (Exception) { }
        gwState = 1;
        gwNote = "reading your addons...";
        gwThread = new Thread(() => GwLoad(text, roots, cache)) { IsBackground = true, Name = "GMod weapons" };
        gwThread.Start();
    }

    // where the addons are looked for: the same folders as the maps and player models (Models.cs), every subfolder
    List<string> GwSearchRoots()
    {
        var roots = new List<string>();
        if (!string.IsNullOrEmpty(gmodDir)) roots.Add(gmodDir);
        if (!string.IsNullOrEmpty(filesDir)) roots.Add(filesDir);
        roots.Add(ModsDir());
        roots.Add(Application.persistentDataPath);
        return roots;
    }

    // every .gma under the folders, and every addon folder as it came (lua/weapons or lua/entities in it), however deep;
    // a folder that can't be read is passed over, not the rest
    static void GwWalk(List<string> roots, List<string> gmas, List<string> dirs, string skip)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<(string dir, int depth)>();
        foreach (string r in roots) if (!string.IsNullOrEmpty(r) && Directory.Exists(r)) stack.Push((r, 0));
        while (stack.Count > 0)
        {
            var (d, depth) = stack.Pop();
            string full;
            try { full = Path.GetFullPath(d).TrimEnd('/', '\\'); } catch (Exception) { continue; }
            if (!seen.Add(full) || (skip != null && full.StartsWith(skip, StringComparison.OrdinalIgnoreCase))) continue;
            try { foreach (string f in Directory.GetFiles(d, "*.gma")) if (!gmas.Contains(f)) gmas.Add(f); } catch (Exception) { }
            try
            {
                if (Directory.Exists(Path.Combine(d, "lua", "weapons")) || Directory.Exists(Path.Combine(d, "lua", "entities")))
                {
                    if (!dirs.Contains(d)) dirs.Add(d);
                    continue; // (an addon: not into its own folders)
                }
            }
            catch (Exception) { }
            if (depth >= 12) continue;
            try { foreach (string sub in Directory.GetDirectories(d)) stack.Push((sub, depth + 1)); } catch (Exception) { }
        }
    }

    // what's there now (file, size, date): to see when it changed
    static string GwSignature(List<string> gmas, List<string> dirs)
    {
        var parts = new List<string>();
        foreach (string g in gmas) { try { var fi = new FileInfo(g); parts.Add(g + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks); } catch (Exception) { parts.Add(g); } }
        foreach (string d in dirs) parts.Add(d);
        parts.Sort(StringComparer.Ordinal);
        return string.Join("\n", parts.ToArray());
    }

    void GwLoad(List<(string name, string code)> text, List<string> roots, string cache)
    {
        try
        {
            var found = new List<string>();
            var dirs = new List<string>();
            GwWalk(roots, found, dirs, cache);
            gwSignature = GwSignature(found, dirs);
            int looked = 0;
            foreach (string r in roots) { try { if (!string.IsNullOrEmpty(r) && Directory.Exists(r)) looked++; } catch (Exception) { } }
            gwRootsLooked = looked;
            lock (gwFound) { gwFound.Clear(); foreach (string d in dirs) gwFound.Add(Path.GetFileName(d.TrimEnd('/', '\\')) + ": a folder with weapons"); }
            Directory.CreateDirectory(cache);
            int done = 0;
            var packs = new List<string>();
            foreach (string g in found)
            {
                done++;
                gwNote = "reading your addons... " + done + "/" + found.Count;
                var fi = new FileInfo(g);
                string name = Path.GetFileNameWithoutExtension(g);
                foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                string dir = Path.Combine(cache, name + "_" + fi.Length + "_" + (fi.LastWriteTimeUtc.Ticks / 10000000));
                string list = Path.Combine(dir, "_files.txt");
                string ver = Path.Combine(dir, "_v3");
                if (!File.Exists(list) || !File.Exists(ver))
                {
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
                    // its Lua and sounds (its models and pictures are read out of the .gma when they're needed)
                    int n = dgma_extract(Z(g), Z("lua/|sound/"), Z(dir));
                    if (n < 0) { Debug.LogWarning("[GMod] " + g + ": " + NativeError()); gwBad.Add(Path.GetFileName(g) + ": " + NativeError()); lock (gwFound) gwFound.Add(Path.GetFileName(g) + ": couldn't be read (" + NativeError() + ")"); continue; }
                    try { File.WriteAllText(ver, "3"); } catch (Exception) { }
                }
                string whole = Path.Combine(dir, "_whole.gma"); // (a Workshop download comes packed: here unpacked, so a file can be read out of it)
                string from = File.Exists(whole) ? whole : g;
                packs.Add(from);
                string[] files;
                try { files = File.ReadAllLines(list); } catch (Exception e) { lock (gwFound) gwFound.Add(Path.GetFileName(g) + ": " + e.Message); continue; }
                bool lua = false;
                foreach (string f in files)
                {
                    if (f.StartsWith("lua/weapons/") || f.StartsWith("lua/entities/") || f.StartsWith("lua/effects/")) lua = true;
                    if (f.EndsWith(".mdl") && f.StartsWith("models/")) lock (gwModelGma) if (!gwModelGma.ContainsKey(f)) gwModelGma[f] = from;
                }
                if (lua) { dirs.Add(dir); lock (gwAddonOf) gwAddonOf[dir] = g; }
                lock (gwFound) gwFound.Add(Path.GetFileName(g) + (lua ? ": has weapons" : ": no weapons in it (" + files.Length + " files)"));
            }
            // the model's in an addon folder as it came: under it
            foreach (string d in dirs)
            {
                string m = Path.Combine(d, "models");
                if (!Directory.Exists(m)) continue;
                try
                {
                    foreach (string f in Directory.EnumerateFiles(m, "*.mdl", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(d.TrimEnd('/', '\\').Length + 1).Replace('\\', '/').ToLowerInvariant();
                        lock (gwModelGma) if (!gwModelGma.ContainsKey(rel)) gwModelGma[rel] = f;
                    }
                }
                catch (Exception) { }
            }
            if (dirs.Count == 0) { gwNote = "no weapon addons found (subscribe in the Workshop: GarrysMod/garrysmod/addons)"; gwState = 3; return; }
            gwNote = "running their Lua...";
            lock (gwNative) dpack_set(Z(string.Join("\n", packs.ToArray())));
            var lua2 = new GmodLua();
            lua2.Log = GwLog;
            GwHost(lua2);
            GwMaterialsHost(lua2);
            GwRenderHost(lua2);
            GwKillCamHost(lua2);
            GwModelsHost(lua2);
            GwViewHost(lua2);
            GwMoreHost(lua2);
            foreach (var (n, code) in text) lua2.Run(code, n);
            gw = lua2; // (its files looked for as they run: a material's, a texture's)
            foreach (string d in dirs) { lua2.AddRoot(d); lock (gwRoots) gwRoots.Add(d); }
            lua2.LoadAll();
            gwNote = lua2.Weapons.Count + " weapons from " + dirs.Count + " addons";
            if (lua2.Weapons.Count == 0) gwState = 2; // (the list below says why: the Lua's errors)
            gwState = 2;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GMod] " + e);
            gwNote = "the addons failed: " + e.Message;
            gwState = 3;
        }
    }

    // the Lua's messages, each said at most 3 times (an error in a weapon's Think would say it every frame)
    readonly Dictionary<string, int> gwSaid = new Dictionary<string, int>();
    void GwLog(string s)
    {
        int n;
        lock (gwSaid)
        {
            gwSaid.TryGetValue(s, out n);
            if (n >= 3 || gwSaid.Count > 2000) return;
            gwSaid[s] = n + 1;
        }
        if (n == 0 && s.StartsWith("["))
        {
            // the weapon or entity it came from ("[m9k_ak47:PrimaryAttack] ..."): shown beside that weapon in Mods > Weapons
            int end = s.IndexOfAny(new[] { ':', ']', ' ' }, 1);
            string who = end > 1 ? s.Substring(1, end - 1) : "";
            lock (gwErrsOf)
            {
                if (!gwErrsOf.TryGetValue(who, out var l)) gwErrsOf[who] = l = new List<string>();
                if (l.Count < 4) l.Add(s.Length > 200 ? s.Substring(0, 200) : s);
            }
        }
        lock (gwErrs) if (gwErrs.Count < 6 && n == 0 && (s.Contains("error") || s.Contains("attempt") || s.Contains("Exception") || s.StartsWith("["))) gwErrs.Add(s.Length > 160 ? s.Substring(0, 160) : s);
        Debug.Log("[GMod] " + s);
    }

    // (each frame) the weapons in the menu once the Lua's ready
    bool gwListed;
    void GwListWeapons()
    {
        if (gwListed || gwState != 2 || gw == null) return;
        gwListed = true;
        if (gwBefore == null) { gwBefore = cam.gameObject.AddComponent<GwBeforeView>(); gwBefore.G = this; }
        AfterViewMake();
        View(); // (Settings.cs: into a picture, for the weapons' own drawing)
        // the local player
        gwPlayer = gwNextId++;
        gw.Call("__makeEnt", gwPlayer, "Player", "player");
        gw.Call("__setLocalPlayer", gwPlayer);
        gw.Now = Time.time; gw.Real = Time.realtimeSinceStartup;
        gw.Call("__gmod_begin");
        if (kBuiltinGuns == 0) kBuiltinGuns = kGuns.Length;
        var list = new List<Gun>(kGuns);
        var cats = new List<string>();
        int i = 0;
        foreach (var w in gw.Weapons)
        {
            string ht = w.HoldType ?? "pistol";
            string low = (w.Class + " " + w.Category + " " + w.Name).ToLowerInvariant();
            bool melee = ht == "melee" || ht == "melee2" || ht == "knife" || ht == "fist" || ht == "normal" || ht == "slam" || ht == "grenade";
            bool sniper = low.Contains("sniper") || low.Contains("scout") || low.Contains("awp") || low.Contains("barrett") || low.Contains("m24") || low.Contains("intervention");
            bool shotgun = ht == "shotgun" || w.Shots > 2;
            bool longGun = ht == "ar2" || ht == "smg" || ht == "shotgun" || ht == "rpg" || ht == "crossbow" || ht == "physgun" || ht == "passive";
            int aim = melee ? 0 : sniper ? 5 : shotgun ? 4 : ht == "smg" ? 2 : longGun ? 3 : ht == "revolver" ? 1 : 0;
            string set = ht == "smg" ? "SMG_WEAPON" : (ht == "pistol" || ht == "revolver" || ht == "duel") && w.Damage < 40f ? "PISTOL_WEAPON" : "POWERFUL_WEAPON";
            float dmg = Mathf.Clamp(w.Damage > 0f ? w.Damage : 20f, 1f, 500f);
            float rpm = w.Rpm > 0f ? w.Rpm : 300f;
            int ms = Mathf.Clamp(Mathf.RoundToInt(60000f / rpm), 30, 3000);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            list.Add(new Gun
            {
                Name = "gm" + i,
                Label = string.IsNullOrEmpty(w.Name) ? w.Class : w.Name,
                Set = set,
                Push = Mathf.Clamp(dmg * 0.55f, 5f, 55f),
                Row = dmg.ToString("0.##", inv) + ":1:" + ms + ":" + Mathf.Max(1, w.Clip) + ":0.5:" + (sniper ? 200 : 70),
                Between = ms / 1000f,
                Damage = dmg,
                Long = longGun && !melee,
                AimClip = aim,
                Swep = w.Class,
                SwepBase = w.Base,
                Look = new[] { "pistol", "deagle", "smg", "ak47", "shotgun", "sniper" }[aim],
                Category = string.IsNullOrEmpty(w.Category) ? "Other" : w.Category,
                WorldModel = w.WorldModel,
                ViewModel = w.ViewModel,
                MuzzleName = w.Muzzle,
                ClipSize = w.Clip,
                AutoFire = w.Auto,
            });
            if (!cats.Contains(list[list.Count - 1].Category)) cats.Add(list[list.Count - 1].Category);
            i++;
        }
        cats.Sort(StringComparer.OrdinalIgnoreCase);
        gwCategories = cats.ToArray();
        kGuns = list.ToArray();
        weapons = new string[kGuns.Length];
        weaponLabels = new string[kGuns.Length];
        for (int k = 0; k < kGuns.Length; k++) { weapons[k] = kGuns[k].Name; weaponLabels[k] = kGuns[k].Label; }
        LoadGuns();
        // the one picked last time
        string last = PlayerPrefs.GetString(kPrefGmodGun, "");
        if (last != "") for (int k = kBuiltinGuns; k < kGuns.Length; k++) if (kGuns[k].Swep == last) { weapon = k; gwCategory = Mathf.Max(0, Array.IndexOf(gwCategories, kGuns[k].Category)); }
    }
    const string kPrefGmodGun = "delirium.gmodGun";

    // (RefreshFiles: a folder picked, Refresh, an addon added) the addons looked at again on a thread: read again
    // when they've changed
    void GmodWeaponsLookAgain()
    {
        if (gwState == 0 || gwState == 1) return;
        var roots = GwSearchRoots();
        string cache = Path.Combine(Application.temporaryCachePath, "gmod");
        string was = gwSignature;
        new Thread(() =>
        {
            try
            {
                var g = new List<string>(); var d = new List<string>();
                GwWalk(roots, g, d, cache);
                if (GwSignature(g, d) != was) gwRescan = true;
            }
            catch (Exception) { }
        }) { IsBackground = true, Name = "GMod addons look" }.Start();
    }

    // the Lua made again from the addons there now (the weapon in hand put away, the game's own guns kept)
    void GwRescanNow()
    {
        gwRescan = false;
        if (gw != null && gwWeaponEnt >= 0) gw.Call("__gmod_holster", gwWeaponEnt);
        gwWeaponEnt = -1;
        gwWeaponClass = null;
        GmodWeaponsReset();
        string keep = weapon < kGuns.Length ? kGuns[weapon].Swep : null;
        if (kBuiltinGuns > 0 && kGuns.Length > kBuiltinGuns)
        {
            Array.Resize(ref kGuns, kBuiltinGuns);
            weapons = new string[kGuns.Length];
            weaponLabels = new string[kGuns.Length];
            for (int k = 0; k < kGuns.Length; k++) { weapons[k] = kGuns[k].Name; weaponLabels[k] = kGuns[k].Label; }
            LoadGuns();
        }
        if (keep != null) { weapon = 1; PlayerPrefs.SetString(kPrefGmodGun, keep); }
        gw = null;
        gwListed = false;
        View();
        gwState = 0;
        lock (gwRoots) gwRoots.Clear();
        lock (gwModelGma) gwModelGma.Clear();
        lock (gwAddonOf) gwAddonOf.Clear();
        gwBad.Clear();
        GwCbClear();
        GwCbAttach(false);
        GwBodyShown(true);
        GwWorldBack();
        gwMats.Clear(); gwMatOf.Clear(); gwLuaProxies.Clear(); gwrPlain = null;
        gwRigs.Clear(); gwParts.Clear(); gwTrails.Clear(); gwKept.Clear();
        foreach (var k in gwLamps) if (k.L != null) Destroy(k.L.gameObject);
        gwLamps.Clear();
        lock (gwMdls) gwMdls.Clear();
        gwVmEnt = -1; gwVmModel = null; gwPrepWant = null;
        GwChansClear();
        lock (gwFound) gwFound.Clear();
        lock (gwErrs) gwErrs.Clear();
        lock (gwErrsOf) gwErrsOf.Clear();
        lock (gwSaid) gwSaid.Clear();
        gwIcons.Clear();
        gwTex.Clear();
        GmodWeaponsStart();
    }

    // ------------------------------------------------------------------ the menu
    void GmodWeaponsMenu()
    {
        GmodWeaponsStart();
        Head("Garry's Mod weapons");
        var g = kGuns[weapon % kGuns.Length];
        Info((g.Swep != null && heroThrow == 0 ? "In hand: " + g.Label + ". " : "") + "Pick them in Mods > Weapons" + (gwNote != "" ? " (" + gwNote + ")." : "."));
    }

    // Mods > Weapons: every weapon of your addons, its icon and name (Garry's Mod's spawn menu), the one touched on the
    // right with Take it
    string gwBrowserSel;
    Vector2 gwBrowserScroll;
    void GwWeaponsBrowser(Rect grid, Rect detail)
    {
        var e = Event.current;
        string q = browserSearch.Trim().ToLowerInvariant();
        var list = new List<int>();
        for (int k = kBuiltinGuns > 0 ? kBuiltinGuns : kGuns.Length; k < kGuns.Length; k++)
        {
            var g = kGuns[k];
            if (g.Swep == null) continue;
            if (q != "" && !g.Label.ToLowerInvariant().Contains(q) && !(g.Category ?? "").ToLowerInvariant().Contains(q) && !g.Swep.Contains(q)) continue;
            list.Add(k);
        }
        list.Sort((a, b) => { int c = string.Compare(kGuns[a].Category, kGuns[b].Category, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : string.Compare(kGuns[a].Label, kGuns[b].Label, StringComparison.OrdinalIgnoreCase); });
        string status = gwState == 1 ? gwNote : gwState == 3 ? gwNote : gwState == 2 ? gwNote + (gw != null && gw.Errors > 0 ? " · " + gw.Errors + " Lua errors (the Console)" : "") : "";
        if (gwBad.Count > 0) status += " · couldn't read: " + string.Join(", ", gwBad.ToArray());
        if (status != "")
        {
            GUI.Label(new Rect(grid.x, grid.y, grid.width, 22f), status, dim);
            grid.y += 24f;
            grid.height -= 24f;
        }
        int per = Mathf.Max(1, Mathf.FloorToInt((grid.width - 14f) / (kTileW + 8f)));
        float contentH = Mathf.Ceil(list.Count / (float)per) * (kTileH + 8f) + 8f;
        if (e.type == EventType.MouseDrag && grid.Contains(e.mousePosition) && Mathf.Abs(e.delta.y) > Mathf.Abs(e.delta.x))
        {
            gwBrowserScroll.y = Mathf.Clamp(gwBrowserScroll.y - e.delta.y, 0f, Mathf.Max(0f, contentH - grid.height));
            e.Use();
        }
        gwBrowserScroll = GUI.BeginScrollView(grid, gwBrowserScroll, new Rect(0f, 0f, grid.width - 16f, contentH), false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
        for (int i = 0; i < list.Count; i++)
        {
            var r = new Rect((i % per) * (kTileW + 8f), (i / per) * (kTileH + 8f), kTileW, kTileH);
            if (r.yMax < gwBrowserScroll.y - 10f || r.y > gwBrowserScroll.y + grid.height + 10f) continue;
            var g = kGuns[list[i]];
            if (GUI.Button(r, GUIContent.none, g.Swep == gwBrowserSel ? btnOn : btn)) gwBrowserSel = g.Swep;
            var pic = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, r.width - 12f);
            var icon = GwIcon(g.Swep);
            if (icon != null) GUI.DrawTexture(pic, icon, ScaleMode.ScaleToFit, true);
            else GUI.Label(pic, "no picture", tileNone);
            GUI.Label(new Rect(r.x + 4f, r.y + r.width - 4f, r.width - 8f, 40f), g.Label, tileName);
            if (list[i] == weapon % kGuns.Length && heroThrow == 0) GUI.Label(new Rect(r.x + 4f, r.y + 4f, r.width - 8f, 20f), "In hand", tileUse);
        }
        GUI.EndScrollView();
        if (list.Count == 0 && gwState != 1)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("No weapons yet. Looked in " + gwRootsLooked + " folders (your GMod folder, Delirium Sandbox > mods, every subfolder).");
            lock (gwFound)
            {
                if (gwFound.Count == 0) sb.Append("\nNo .gma addons found there.");
                else { sb.Append("\nFound:"); for (int i = 0; i < gwFound.Count && i < 8; i++) sb.Append("\n  " + gwFound[i]); if (gwFound.Count > 8) sb.Append("\n  and " + (gwFound.Count - 8) + " more"); }
            }
            lock (gwErrs) if (gwErrs.Count > 0) { sb.Append("\nTheir Lua said:"); foreach (string m in gwErrs) sb.Append("\n  " + m); }
            GUI.Label(new Rect(grid.x, grid.y + 4f, grid.width - 8f, grid.height - 60f), sb.ToString(), new GUIStyle(dim) { wordWrap = true });
        }
        if (gwState != 1 && GUI.Button(new Rect(grid.xMax - 150f, grid.yMax - 44f, 140f, 40f), "Look again", btn)) gwRescan = true;

        // the one touched
        GUI.Box(detail, GUIContent.none, chip);
        int sel = -1;
        for (int k = 0; k < kGuns.Length; k++) if (kGuns[k].Swep != null && kGuns[k].Swep == gwBrowserSel) sel = k;
        if (sel < 0) { GUI.Label(new Rect(detail.x + 12f, detail.y + 12f, detail.width - 24f, 80f), "Touch a weapon.", dim); return; }
        var w = kGuns[sel];
        float x = detail.x + 10f, y = detail.y + 10f, wd = detail.width - 20f;
        GUI.Label(new Rect(x, y, wd, 30f), w.Label, new GUIStyle(label) { fontStyle = FontStyle.Bold });
        y += 30f;
        GUI.Label(new Rect(x, y, wd, 44f), (w.Category ?? "") + "\n" + w.Swep, dim);
        y += 46f;
        var big = GwIcon(w.Swep);
        if (big != null) { GUI.DrawTexture(new Rect(x, y, wd, wd * 0.6f), big, ScaleMode.ScaleToFit, true); y += wd * 0.6f + 6f; }
        bool inHand = sel == weapon % kGuns.Length && heroThrow == 0;
        if (GUI.Button(new Rect(x, y, wd, 44f), inHand ? "In hand" : "Take it", inHand ? btnOn : btn))
        {
            weapon = sel;
            heroThrow = 0;
            tool = Tool.Shoot;
            PlayerPrefs.SetString(kPrefGmodGun, w.Swep);
        }
        y += 50f;
        if (GUI.Button(new Rect(x, y, wd, 36f), gwFpPref ? "First person: on" : "First person: off", gwFpPref ? btnOn : btn))
        {
            gwFpPref = !gwFpPref;
            PlayerPrefs.SetInt("delirium.gmodFirstPerson", gwFpPref ? 1 : 0);
        }
        y += 42f;
        string about = "Damage " + w.Damage.ToString("0") + (w.ClipSize > 0 ? " · clip " + w.ClipSize : "") + (w.AutoFire ? " · automatic" : "");
        GwMdl seen;
        lock (gwMdls) gwMdls.TryGetValue(GwMdlKey(w.ViewModel), out seen);
        if (seen != null && seen.State == 2) about += "\nIts first-person model (" + w.ViewModel + ") isn't in the addon: it's Garry's Mod's or HL2's own. Put their garrysmod_*.vpk (or hl2_*.vpk) files in your GMod folder and it will be used; till then you hold the game's gun.";
        else if (!string.IsNullOrEmpty(w.ModelWhy)) about += "\nIts model: " + w.ModelWhy;
        lock (gwErrsOf)
        {
            var said = new List<string>();
            if (gwErrsOf.TryGetValue(w.Swep, out var errs)) said.AddRange(errs);
            if (!string.IsNullOrEmpty(w.SwepBase) && gwErrsOf.TryGetValue(w.SwepBase, out var berrs)) said.AddRange(berrs); // (its base's: one missing)
            if (said.Count > 0) about += "\nIts Lua said:\n" + string.Join("\n", said.ToArray());
        }
        GUI.Label(new Rect(x, y, wd, detail.yMax - y - 6f), about, new GUIStyle(dim) { wordWrap = true, fontSize = 12 });
    }

    // ------------------------------------------------------------------ each frame
    void GmodWeaponsUpdate()
    {
        if (gwRescan && gwState != 1) GwRescanNow();
        if (gwState == 2 && !gwListed) GwListWeapons();
        if (gw == null || !gwListed) return;
        float dt = Time.deltaTime;
        gw.Now = Time.time;
        gw.Real = Time.realtimeSinceStartup;
        gw.Dt = dt;
        gw.Frame = Time.frameCount;
        gwScrW = Screen.width; gwScrH = Screen.height; gwTimeScale = Time.timeScale;
        var gun = kGuns[weapon % kGuns.Length];
        bool armed = gun.Swep != null && heroThrow == 0 && (heroOn ? hero != null && heroMode == 0 && !riding : tool == Tool.Shoot);
        string want = armed ? gun.Swep : null;
        if (want != gwWeaponClass)
        {
            // (its view model read first: how long its animations are is asked for as it's drawn)
            bool ready = want == null || GwVmRead(gun);
            if (gwWeaponEnt >= 0) { gw.Call("__gmod_holster", gwWeaponEnt); gwWeaponEnt = -1; }
            gwFov = 0f;
            gwPunch = gwPunchV = Vector3.zero;
            if (!ready) { gwWeaponClass = ""; want = null; }
            else
            {
                gwWeaponClass = want;
                gwOwnAct = "";
                gwEvents.Clear();
                gwKeyNames = null;
                if (want != null)
                {
                    var r = gw.Call("__gmod_give", want, gwPlayer);
                    gwWeaponEnt = r != null && r.Type == DataType.Number ? (int)r.Number : -1;
                    GwPrepare(gun);
                }
            }
        }
        // the keys: what the hero's buttons say (VR's triggers, the PC's keys)
        if (!heroOn && armed)
        {
            Vector2 pos = Input.mousePosition;
            gwAttack = Input.GetMouseButton(0) && !OverUi(pos) || Input.GetKey(KeyCode.F);
            gwAlt = Input.touchCount == 0 && Input.GetMouseButton(1);
        }
        if (Input.GetKeyDown(KeyCode.R)) gwReloadReq = true;
        int keys = 0;
        if (gwAttack && kcOn == 0) keys |= 1; // IN_ATTACK (not while the bullet's camera is on)
        if (gwAlt) keys |= 2048;           // IN_ATTACK2
        if (gwReloadReq || gwReloadId != kNone || Input.GetKey(KeyCode.R)) keys |= 8192; // IN_RELOAD (held as long as the button is: some weapons do more with it)
        if (heroOn && Input.GetKey(KeyCode.E)) keys |= 32; // IN_USE
        if (heroOn && heroSprint) keys |= 131072; // IN_SPEED
        if (heroOn && (hStick.y > 0.2f || Input.GetKey(KeyCode.W))) keys |= 8;      // IN_FORWARD
        if (heroOn && (hStick.y < -0.2f || Input.GetKey(KeyCode.S))) keys |= 16;    // IN_BACK
        if (heroOn && (hStick.x < -0.2f || Input.GetKey(KeyCode.A))) keys |= 512;   // IN_MOVELEFT
        if (heroOn && (hStick.x > 0.2f || Input.GetKey(KeyCode.D))) keys |= 1024;   // IN_MOVERIGHT
        if (heroOn && (hJumpId != kNone || Input.GetKey(KeyCode.Space))) keys |= 2; // IN_JUMP (held)
        if (heroOn && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C))) keys |= 4; // IN_DUCK
        if (heroOn && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))) keys |= 262144; // IN_WALK
        if (gwWeaponEnt < 0) gwMoveOwned = false;
        gwReloadReq = false;
        gwKeysNow = keys;
        gwLookDelta = heroOn ? new Vector2(Mathf.DeltaAngle(gwLookYaw, hCamYaw), hCamPitch - gwLookPitch) : Vector2.zero;
        GwPunchUpdate(dt);
        if (gwWeaponEnt >= 0) gw.Call("__gmod_weapon_frame", gwWeaponEnt);
        gwLookYaw = hCamYaw; gwLookPitch = hCamPitch;
        gwKeysLast = keys;
        gwWasAttack = gwAttack;
        gw.Call("__gmod_frame");
        // collisions since
        if (gwHits.Count > 0)
        {
            var hits = gwHits.ToArray();
            gwHits.Clear();
            foreach (var h in hits)
            {
                Vector3 p = ToSrc(h.at), n = DirToSrc(h.normal), v = DirToSrc(h.vel) / kSrc;
                gw.Call("__gmod_collide", h.id, h.other, p.x, p.y, p.z, n.x, n.y, n.z, h.speed / kSrc, v.x, v.y, v.z);
            }
        }
        GwEntsMove(dt);
        GwKcProjectiles(); // (one that's going to hit a man: the bullet's camera goes with it: GmodKillCam.cs)
        GwParticlesUpdate(dt);
        GwRigEvents();
        GwLoopsUpdate();
    }
    int gwKeysNow;
    float gwLookYaw, gwLookPitch;
    Vector2 gwLookDelta;
    int gwScrW = 1280, gwScrH = 720;
    float gwTimeScale = 1f;

    // the camera's field of view while a weapon's zoomed (iron sights, a scope): the game's times its own over 75
    float GmodFov(float fov)
    {
        if (gwWeaponEnt < 0 || gwFov <= 0f) return fov;
        float k = gwFovDur > 0f ? Mathf.Clamp01((Time.time - gwFovT0) / gwFovDur) : 1f;
        float f = Mathf.Lerp(gwFovFrom > 0f ? gwFovFrom : 75f, gwFov, k);
        return Mathf.Clamp(fov * f / 75f, 2f, 120f);
    }

    // the gun picked: its model and its view model's sequences, read on a thread
    void GwPrepare(Gun gun)
    {
        if (gun.Prepared) return;
        gun.Prepared = true;
        string wm = (gun.WorldModel ?? "").Replace('\\', '/').ToLowerInvariant();
        string vm = (gun.ViewModel ?? "").Replace('\\', '/').ToLowerInvariant();
        string muzzle = gun.MuzzleName ?? "";
        string cache = Path.Combine(Application.temporaryCachePath, "gmod", "models");
        string roots = GwModelRoots();
        new Thread(() =>
        {
            try
            {
                Directory.CreateDirectory(cache);
                // its look: the view model's gun (as you see it in Garry's Mod, its arms left out), else the world model
                foreach (var (model, gunArg, tag) in new[] { (vm, "!v:" + muzzle, "v2_"), (wm, muzzle, "w_") })
                {
                    string spec = GwSpec(model);
                    if (spec == null) continue;
                    string glb = Path.Combine(cache, tag + Hash(spec) + ".glb");
                    string meta = glb + ".txt";
                    if (!File.Exists(meta))
                    {
                        int r = dmdl_static(Z(spec), Z(glb), Z(roots), OnQuest ? 512 : 1024, Z(gunArg));
                        if (r == 0) File.WriteAllText(meta, NativeError());
                        else { Debug.LogWarning("[GMod] " + model + ": " + NativeError()); gun.ModelWhy = NativeError(); continue; } // (tried again next time: you may add what it needs)
                    }
                    if (File.Exists(glb) && new FileInfo(glb).Length > 0)
                    {
                        gun.ModelGlb = glb;
                        gun.ModelLine = File.ReadAllText(meta);
                        break;
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[GMod] " + e.Message); }
            gun.Ready = true;
        }) { IsBackground = true, Name = "GMod model" }.Start();
    }
    List<string> gwRootsCopy() { lock (gwRoots) return new List<string>(gwRoots); }
    static string Hash(string s) { unchecked { ulong h = 1469598103934665603UL; foreach (char c in s) { h ^= c; h *= 1099511628211UL; } return h.ToString("x16"); } }

    // "models/x.mdl" -> "addon.gma#models/x.mdl" (or the loose file), the addon it's in
    string GwSpec(string model)
    {
        if (string.IsNullOrEmpty(model)) return null;
        string key = model.TrimStart('/');
        if (!key.EndsWith(".mdl")) key += ".mdl";
        lock (gwModelGma)
        {
            // not in an addon: Garry's Mod's own (its packs, HL2's, a folder of them you copied) under the folders
            if (!gwModelGma.TryGetValue(key, out string where)) return key;
            return where.EndsWith(".gma", StringComparison.OrdinalIgnoreCase) ? where + "#" + key : where;
        }
    }
    string GwModelRoots() { var l = gwRootsCopy(); lock (gwContent) foreach (string c in gwContent) if (!l.Contains(c)) l.Add(c); return string.Join("|", l.ToArray()); }

    // ------------------------------------------------------------------ the gun in his hand
    // (GunInHand) a GMod weapon: its world model, when it's been read (the boxes till then)
    bool GwDressGun(int k)
    {
        var gun = kGuns[k];
        if (gun.Swep == null || gunModel == null) return false;
        if (!gun.Ready || gun.ModelGlb == null) return false;
        if (gun.ModelGo != null && gun.ModelGo.transform.parent == gunModel.transform) return true;
        try
        {
            var made = GlbScene.Load(File.ReadAllBytes(gun.ModelGlb), gun.Label, matProp);
            if (made == null || made.Root == null) return false;
            // the boxes out
            for (int i = gunModel.transform.childCount - 1; i >= 0; i--) Destroy(gunModel.transform.GetChild(i).gameObject);
            made.Root.transform.SetParent(gunModel.transform, false);
            foreach (var c in made.Root.GetComponentsInChildren<Collider>()) Destroy(c);
            gun.ModelGo = made.Root;
            // "... muzzle x y z ..." (Unity metres, the gun's frame)
            var w = (gun.ModelLine ?? "").Split(' ');
            int m = Array.IndexOf(w, "muzzle");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (m >= 0 && m + 3 < w.Length && float.TryParse(w[m + 1], System.Globalization.NumberStyles.Float, inv, out float mx)
                && float.TryParse(w[m + 2], System.Globalization.NumberStyles.Float, inv, out float my) && float.TryParse(w[m + 3], System.Globalization.NumberStyles.Float, inv, out float mz))
                gunMuzzle = new Vector3(mx, my, mz);
            return true;
        }
        catch (Exception e) { Debug.LogWarning("[GMod] the gun's model: " + e.Message); gun.ModelGlb = null; return false; }
    }

    // where the weapon's shots start, and its barrel's way
    Vector3 GwMuzzle() => GwVmMuzzle(out Vector3 vmAt, out _) ? vmAt : gunModel != null ? gunModel.transform.TransformPoint(gunMuzzle) : heroOn && hero != null ? hero.Body.Bone("RightHand").position : cam.transform.position;
    Ray GwAimRay()
    {
        if (vrOn && gunModel != null) return new Ray(GwMuzzle(), gunModel.transform.right);
        if (!heroOn)
        {
            Vector2 pos = Input.mousePosition;
            return ViewRay(pos);
        }
        // in first person: from the eye, where the dot is (a punch of the view is the weapon's to add)
        if (GwFirstPerson) return new Ray(GwFpEye(), Quaternion.Euler(hCamPitch, hCamYaw, 0f) * Vector3.forward);
        // from his eyes (Source's shoot position) to what the camera's centre is on: the shots and what the weapon
        // spawns come from him, not from the camera above him (once a frame)
        if (gwAimFrame == Time.frameCount && gwAimCam == cam.transform.position) return gwAimRay;
        var r = new Ray(cam.transform.position, cam.transform.forward);
        if (hero != null && hero.Body != null)
        {
            float t = Vector3.Dot(hero.Body.Hips.position - r.origin, r.direction);
            Vector3 from = r.origin + r.direction * Mathf.Max(0f, t); // (past him: what's between the camera and him isn't aimed at)
            Vector3 target = r.GetPoint(Mathf.Max(0f, t) + 300f);
            var hits = Physics.RaycastAll(new Ray(from, r.direction), 300f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Transform me = hero.Body.transform.root;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(me) || (heroRb != null && h.collider.transform.IsChildOf(heroRb.transform))) continue;
                if (gunModel != null && h.collider.transform.IsChildOf(gunModel.transform)) continue;
                if (h.distance < best) { best = h.distance; target = h.point; }
            }
            var head = hero.Body.Bone("Head");
            Vector3 eye = head != null ? head.position + Vector3.up * 0.06f : hero.Body.Hips.position + Vector3.up * 0.6f;
            Vector3 dir = target - eye;
            r = dir.sqrMagnitude > 0.01f ? new Ray(eye, dir.normalized) : new Ray(eye, r.direction);
        }
        gwAimFrame = Time.frameCount;
        gwAimCam = cam.transform.position;
        gwAimRay = r;
        return r;
    }
    int gwAimFrame = -1;
    Vector3 gwAimCam;
    Ray gwAimRay;

    // First person with a GMod weapon (Mods > Weapons: on by default): only the view model and his hands on it (GmodView.cs)
    float gwRaisedUntil; // (third person: the weapon up till then)
    int gwFpPrefState = -1; // (read the first time: PlayerPrefs can't be read as the game is made)
    bool gwFpPref { get { if (gwFpPrefState < 0) gwFpPrefState = PlayerPrefs.GetInt("delirium.gmodFirstPerson", 1); return gwFpPrefState == 1; } set { gwFpPrefState = value ? 1 : 0; } }
    bool GwFirstPerson => gwFpPref && heroOn && !vrOn && hero != null && heroMode == 0 && !hero.Rising && !riding && heroThrow == 0 && grPhase == 0
        && kGuns[weapon % kGuns.Length].Swep != null;
    // Garry's Mod's walking (Source's player movement) in first person: 200 units a second, 400 with Sprint, quick to
    // start and stop (sv_accelerate 10, sv_friction 8, stopping at 100), little steering in the air (30 units,
    // sv_airaccelerate 10); he faces where you look and strafes, jumps standing (Hero.cs)
    void GwSourceMove(Vector3 wish, float mag, float dt)
    {
        const float accel = 10f, friction = 8f, airAccel = 10f;
        float stop = 100f * kSrc, maxWalk = gwWalk * kSrc, maxRun = gwRun * kSrc, airCap = 30f * kSrc;
        Vector3 v = new Vector3(heroVel.x, 0f, heroVel.z);
        Vector3 dir = wish.sqrMagnitude > 1e-6f ? wish.normalized : Vector3.zero;
        float wishSpeed = mag < 0.12f ? 0f : (heroSprint || Input.GetKey(KeyCode.LeftShift) ? maxRun : maxWalk) * Mathf.Clamp01(mag / 0.85f);
        if (heroGround)
        {
            float sp = v.magnitude;
            if (sp > 0.001f)
            {
                float drop = Mathf.Max(sp, stop) * friction * dt;
                v *= Mathf.Max(sp - drop, 0f) / sp;
            }
            float add = wishSpeed - Vector3.Dot(v, dir);
            if (add > 0f && wishSpeed > 0f) v += dir * Mathf.Min(add, accel * wishSpeed * dt);
        }
        else
        {
            float ws = Mathf.Min(wishSpeed, airCap);
            float add = ws - Vector3.Dot(v, dir);
            if (add > 0f && wishSpeed > 0f) v += dir * Mathf.Min(add, airAccel * wishSpeed * dt);
        }
        heroVel = v;
        heroTier = v.magnitude > maxWalk * 1.1f ? 2 : 1;
    }
    float gwWalk = 200f, gwRun = 400f; // (SetWalkSpeed, SetRunSpeed)

    // the HUD: the clip, the reload, the Alt and Reload buttons (Hero.cs draws Fire)
    void GmodWeaponsGui(float w, float h)
    {
        if (gw == null || gwWeaponEnt < 0) return;
        var st = gw.Call("__gmod_weapon_state", gwWeaponEnt);
        if (st == null || st.Type != DataType.Tuple || st.Tuple.Length < 3) return;
        int clip = (int)st.Tuple[0].Number, max = (int)st.Tuple[1].Number;
        bool reloading = st.Tuple[2].CastToBool();
        string text = reloading ? "Reloading" : max > 0 ? clip + " / " + max : "";
        if (text != "") GUI.Label(new Rect(w - 200f, h - 300f, 180f, 30f), text, new GUIStyle(chip) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold });
        if (!heroOn || vrOn) return;
        Disc(GwBtnReload(w, h), kBtnR * 0.8f, gwReloadId != kNone ? new Color(0.35f, 0.75f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.27f), "Reload");
        var names = GwKeyNames();
        for (int i = 0; i < names.Length; i++) Disc(GwBtnKey(i), kBtnR * 0.62f, gwKeyIds.ContainsKey(i) ? new Color(0.35f, 0.75f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.27f), names[i]);
    }
    Vector2 GwBtnReload(float w, float h) => new Vector2(85f, 255f); // (under Fire)
    static Vector2 GwBtnKey(int i) => new Vector2(165f + i * 62f, 262f); // (the keys its Lua asks for, beside Reload)
    bool GwArmed => gw != null && gwWeaponEnt >= 0;
    bool GwFires => GwArmed && heroOn && heroMode == 0 && heroThrow == 0 && !vrOn; // (Fire's always there: no aiming first)
    bool GwDraws => gwListed && !vrOn;
    int gwAltId = kNone, gwReloadId = kNone;
    readonly Dictionary<int, int> gwKeyIds = new Dictionary<int, int>(); // (a key's button -> the finger on it)
    string[] gwKeyNames;
    string[] GwKeyNames()
    {
        if (gwKeyNames != null) return gwKeyNames;
        var r = gw?.Call("__gmod_weapon_keys", gwWeaponClass ?? "");
        var l = new List<string>();
        foreach (string k in (r?.CastToString() ?? "").Split(' ')) if (k.StartsWith("KEY_") && k.Length <= 10 && GwKeyCode(k.Substring(4)) != 0 && l.Count < 6) l.Add(k.Substring(4));
        return gwKeyNames = l.ToArray();
    }
    // Garry's Mod's number of a key by its name (a letter, a number, F1...), and Unity's
    static int GwKeyCode(string n)
    {
        if (n.Length == 1) return n[0] >= '0' && n[0] <= '9' ? n[0] - '0' + 1 : n[0] >= 'A' && n[0] <= 'Z' ? n[0] - 'A' + 11 : 0;
        if (n[0] == 'F' && int.TryParse(n.Substring(1), out int f) && f >= 1 && f <= 12) return 91 + f;
        return n == "TAB" ? 67 : n == "LALT" ? 81 : n == "SPACE" ? 65 : n == "LSHIFT" ? 79 : n == "LCONTROL" ? 83 : n == "ENTER" ? 64 : 0;
    }
    static readonly KeyCode[] kGwLetters = GwLetters();
    static KeyCode[] GwLetters() { var k = new KeyCode[37]; for (int i = 0; i < 10; i++) k[i + 1] = KeyCode.Alpha0 + i; for (int i = 0; i < 26; i++) k[i + 11] = KeyCode.A + i; return k; }
    // what's held of Garry's Mod's keys now: the screen's, a keyboard's
    string GwKeysHeld()
    {
        var sb = new System.Text.StringBuilder();
        var names = GwKeyNames();
        foreach (var kv in gwKeyIds) if (kv.Key < names.Length) sb.Append(GwKeyCode(names[kv.Key])).Append(' ');
        if (Input.anyKey) for (int i = 1; i < kGwLetters.Length; i++) if (Input.GetKey(kGwLetters[i])) sb.Append(i).Append(' ');
        if (Input.anyKey) for (int i = 1; i <= 12; i++) if (Input.GetKey(KeyCode.F1 + i - 1)) sb.Append(91 + i).Append(' ');
        return sb.ToString();
    }

    // (HeroInput) a finger down: on Reload, on one of its keys?
    bool GwTap(Vector2 pos, int id, float w, float h)
    {
        if (!GwArmed) return false;
        if (Vector2.Distance(pos, GwBtnReload(w, h)) < kBtnR) { gwReloadReq = true; gwReloadId = id; return true; }
        var names = GwKeyNames();
        for (int i = 0; i < names.Length; i++) if (Vector2.Distance(pos, GwBtnKey(i)) < kBtnR * 0.7f) { gwKeyIds[i] = id; return true; }
        return false;
    }
    // (HeroInput) fingers lifted since
    void GwFingers()
    {
        if (!Has(gwReloadId)) gwReloadId = kNone;
        if (gwKeyIds.Count == 0) return;
        foreach (int i in new List<int>(gwKeyIds.Keys)) if (!Has(gwKeyIds[i])) gwKeyIds.Remove(i);
    }

    // ------------------------------------------------------------------ the host: what the Lua asks of the game
    void GwHost(GmodLua L)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        DynValue Nil = DynValue.Nil;
        Func<double, DynValue> N = DynValue.NewNumber;
        // entities
        L.Def("ent_new", a =>
        {
            int id = Interlocked.Increment(ref gwNextId) - 1;
            string cls = a[0].CastToString() ?? "", kind = a[1].CastToString() ?? "";
            var e = new GwEnt { Id = id, Kind = kind, Class = cls };
            lock (gwEnts) gwEnts[id] = e;
            return N(id);
        });
        L.Def("ent_valid", a => DynValue.NewBoolean(GwValid((int)a[0].Number)));
        L.Def("ent_remove", a => { GwRemove((int)a[0].Number); return Nil; });
        L.Def("ent_setowner", a => { gwOwner[(int)a[0].Number] = a[1].Type == DataType.Number ? (int)a[1].Number : -1; return Nil; });
        L.Def("ent_owner", a => gwOwner.TryGetValue((int)a[0].Number, out int o) && o >= 0 ? N(o) : Nil);
        L.Def("ent_pos", a => V3(ToSrc(GwPos((int)a[0].Number))));
        L.Def("ent_setpos", a => { GwSetPos((int)a[0].Number, FromSrc(a[1].Number, a[2].Number, a[3].Number)); return Nil; });
        L.Def("ent_ang", a => V3(RotToSrc(GwRot((int)a[0].Number))));
        L.Def("ent_setang", a => { var e = GwGo((int)a[0].Number); if (e != null) e.transform.rotation = RotFromSrc(a[1].Number, a[2].Number, a[3].Number); return Nil; });
        L.Def("ent_vel", a => V3(DirToSrc(GwVel((int)a[0].Number)) / kSrc));
        L.Def("ent_setvel", a => { GwSetVel((int)a[0].Number, DirFromSrc(a[1].Number, a[2].Number, a[3].Number) * kSrc, false); return Nil; });
        L.Def("ent_addvel", a => { GwSetVel((int)a[0].Number, DirFromSrc(a[1].Number, a[2].Number, a[3].Number) * kSrc, true); return Nil; });
        L.Def("ent_model", a => { GwModel((int)a[0].Number, a[1].CastToString()); return Nil; });
        L.Def("ent_physics", a => { GwPhysics((int)a[0].Number, a[1].Type == DataType.Number ? (int)a[1].Number : 6, a[2].Type == DataType.Number ? (float)a[2].Number * kSrc : 0f); return Nil; });
        L.Def("ent_hasphys", a => DynValue.NewBoolean(gwEnts.TryGetValue((int)a[0].Number, out var e) && e.Body != null));
        L.Def("ent_movetype", a => { if (gwEnts.TryGetValue((int)a[0].Number, out var e)) e.MoveType = (int)a[1].Number; return Nil; });
        L.Def("ent_getmovetype", a => (int)a[0].Number == gwPlayer ? N(heroNoclip ? 8 : 2) : N(gwEnts.TryGetValue((int)a[0].Number, out var e) ? e.MoveType : 0)); // (him: MOVETYPE_WALK, or NOCLIP)
        L.Def("ply_move", a =>
        {
            if (!OnMain || !heroOn || hero == null || vrOn) return Nil;
            gwMoveOwned = a[0].CastToBool();
            if (a[1].Type == DataType.Number) GwHeroTo(FromSrc(a[1].Number, a[2].Number, a[3].Number));
            if (a[4].Type == DataType.Number)
            {
                gwMoveVel = DirFromSrc(a[4].Number, a[5].Number, a[6].Number) * kSrc;
                GwSetVel(gwPlayer, gwMoveVel, false);
            }
            if (gwMoveOwned) heroGround = false;
            return Nil;
        });
        L.Def("ent_health", a => { int id = (int)a[0].Number; var m = GwMan(id); if (m != null) return N(m.Health); return N(gwEnts.TryGetValue(id, out var e) ? e.Health : 100); });
        L.Def("ent_sethealth", a => { int id = (int)a[0].Number; var m = GwMan(id); if (m != null) m.Health = (float)a[1].Number; else if (gwEnts.TryGetValue(id, out var e)) e.Health = (float)a[1].Number; return Nil; });
        L.Def("ent_dead", a => { var m = GwMan((int)a[0].Number); return DynValue.NewBoolean(m != null && m.Killed); });
        L.Def("ent_hide", a => { if (gwEnts.TryGetValue((int)a[0].Number, out var e)) { e.LookMode = a[1].CastToBool() ? 0 : 1; if (OnMain) GwLook(e); } return Nil; });
        L.Def("ent_scale", a => { var g = GwGo((int)a[0].Number); if (g != null) g.transform.localScale = Vector3.one * (float)a[1].Number; return Nil; });
        L.Def("ent_setparent", a => { if (gwEnts.TryGetValue((int)a[0].Number, out var e)) e.Parent = (int)a[1].Number; return Nil; });
        L.Def("ent_hurt", a =>
        {
            int id = (int)a[0].Number;
            float dmg = (float)a[1].Number;
            var m = GwMan(id);
            if (m != null && OnMain)
            {
                Vector3 at = FromSrc(a[6].Number, a[7].Number, a[8].Number), f = DirFromSrc(a[3].Number, a[4].Number, a[5].Number);
                GwHurtMan(m, at, f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.up, dmg);
            }
            else if (gwEnts.TryGetValue(id, out var e)) { e.Health -= dmg; if (OnMain) gw?.Call("__gmod_hurt", id, dmg, a[2].Number, a[9].Number); }
            return Nil;
        });
        L.Def("ent_ignite", a => { var m = GwMan((int)a[0].Number); if (m != null && OnMain && a[1].Number > 0) Ignite(m); return Nil; });
        L.Def("ent_onfire", a => { var m = GwMan((int)a[0].Number); return DynValue.NewBoolean(m != null && m.FireLeft > 0f); });
        L.Def("ent_onground", a => DynValue.NewBoolean(!heroOn || heroGround));
        L.Def("ent_water", a => N(0));
        L.Def("ent_eye", a => V3(ToSrc(GwPos((int)a[0].Number) + Vector3.up * 1.6f)));
        L.Def("ent_attach", a => N(1));
        L.Def("ent_attachpos", a =>
        {
            if (!OnMain) return Nil;
            Vector3 p = GwMuzzle(), ang = RotToSrc(gunModel != null ? gunModel.transform.rotation * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 180f, 0f) : cam.transform.rotation);
            Vector3 s = ToSrc(p);
            Vector3 fa = SrcAngles(DirToSrc(GwAimRay().direction), Vector3.forward);
            return DynValue.NewTuple(N(s.x), N(s.y), N(s.z), N(fa.x), N(fa.y), N(0));
        });
        L.Def("ent_mins", a => V3(new Vector3(-8, -8, 0)));
        L.Def("ent_maxs", a => V3(new Vector3(8, 8, 16)));
        L.Def("find_sphere", a =>
        {
            if (!OnMain) return Nil;
            Vector3 c = FromSrc(a[0].Number, a[1].Number, a[2].Number);
            float r = (float)a[3].Number * kSrc;
            var ids = new List<DynValue>();
            foreach (var m in men) if (m.Body != null && !m.Hero && Vector3.Distance(m.Body.Hips.position, c) < r) ids.Add(N(GwManId(m)));
            foreach (var kv in gwEnts) if (kv.Value.Go != null && Vector3.Distance(kv.Value.Go.transform.position, c) < r) ids.Add(N(kv.Key));
            return DynValue.NewTuple(ids.ToArray());
        });
        // physics
        L.Def("phys_force", a => { var e = GwBody((int)a[0].Number); if (e != null) e.AddForce(DirFromSrc(a[1].Number, a[2].Number, a[3].Number) * kSrc * 0.06f, ForceMode.Impulse); return Nil; });
        L.Def("phys_angvel", a => { var e = GwBody((int)a[0].Number); if (e != null) e.angularVelocity = DirFromSrc(a[1].Number, a[2].Number, a[3].Number) * Mathf.Deg2Rad; return Nil; });
        L.Def("phys_motion", a => { var e = GwBody((int)a[0].Number); if (e != null) e.isKinematic = !a[1].CastToBool(); return Nil; });
        L.Def("phys_mass", a => { var e = GwBody((int)a[0].Number); if (e != null) e.mass = Mathf.Max(0.01f, (float)a[1].Number); return Nil; });
        L.Def("phys_getmass", a => { var e = GwBody((int)a[0].Number); return N(e != null ? e.mass : 1); });
        L.Def("phys_wake", a => { var e = GwBody((int)a[0].Number); if (e != null) e.WakeUp(); return Nil; });
        L.Def("phys_damping", a => { var e = GwBody((int)a[0].Number); if (e != null) { e.linearDamping = (float)a[1].Number; e.angularDamping = (float)a[2].Number; } return Nil; });
        L.Def("ent_gravity", a => { var e = GwBody((int)a[0].Number); if (e != null) e.useGravity = a[1].Type != DataType.Number || a[1].Number != 0; return Nil; });
        // the player
        L.Def("ply_keys", a => DynValue.NewTuple(N(gwKeysNow), N(gwKeysLast)));
        L.Def("ply_weapon", a => gwWeaponEnt >= 0 ? N(gwWeaponEnt) : Nil);
        L.Def("ply_shootpos", a => OnMain ? V3(ToSrc(GwAimRay().origin)) : V3(Vector3.zero));
        L.Def("ply_aim", a => OnMain ? V3(DirToSrc(GwAimRay().direction)) : V3(Vector3.right));
        L.Def("ply_eyeang", a => { if (!OnMain) return V3(Vector3.zero); if (GwFirstPerson) return V3(new Vector3(hCamPitch, SrcAngles(DirToSrc(Quaternion.Euler(0f, hCamYaw, 0f) * Vector3.forward), Vector3.forward).y, 0f)); var d = DirToSrc(GwAimRay().direction); return V3(SrcAngles(d, Vector3.forward)); });
        L.Def("ply_seteyeang", a =>
        {
            if (!OnMain || !heroOn || vrOn) return Nil;
            SrcAxes(new Vector3((float)a[1].Number, (float)a[2].Number, 0f), out Vector3 f, out _, out _);
            var d = DirFromSrc(f.x, f.y, f.z);
            hCamPitch = -Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(d.x) + Mathf.Abs(d.z) > 1e-4f) hCamYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return Nil;
        });
        L.Def("ply_viewpunch", a =>
        {
            if (!OnMain || !heroOn || vrOn) return Nil;
            if (GwFirstPerson) gwPunchV += new Vector3((float)D(a[1]), (float)D(a[2]), (float)D(a[3])) * 20f;
            else { hCamPitch += (float)D(a[1]) * 0.35f; hCamYaw -= (float)D(a[2]) * 0.35f; }
            return Nil;
        });
        L.Def("ply_setfov", a =>
        {
            if (!OnMain) return Nil;
            float f = (float)a[1].Number;
            gwFovFrom = gwFov > 0f ? gwFov : 75f;
            gwFov = f;
            gwFovT0 = Time.time;
            gwFovDur = (float)a[2].Number;
            return Nil;
        });
        L.Def("ply_getfov", a => N(gwFov > 0f ? gwFov : 75f));
        L.Def("ply_crouch", a => DynValue.False);
        L.Def("ply_muzzle", a => { if (OnMain) GwMuzzleFlash(); return Nil; });
        L.Def("ply_anim", a => Nil);
        L.Def("ply_give", a => Nil);
        // the weapon
        L.Def("wep_hold", a => Nil);
        // bullets, traces
        L.Def("bullet", a => OnMain ? GwBullet(a) : DynValue.NewTuple(DynValue.False));
        L.Def("trace", a => OnMain ? GwTrace(a) : DynValue.NewTuple(DynValue.False));
        L.Def("contents", a => N(0));
        L.Def("blast", a => { if (OnMain) GwBlast(FromSrc(a[2].Number, a[3].Number, a[4].Number), (float)a[5].Number * kSrc, (float)a[6].Number); return Nil; });
        L.Def("shake", a => { if (OnMain) Kick(FromSrc(a[0].Number, a[1].Number, a[2].Number), Mathf.Clamp01((float)a[3].Number / 20f), (float)a[5].Number * kSrc); return Nil; });
        L.Def("effect", a => { if (OnMain) GwEffect(a); return Nil; });
        L.Def("tracer", a => { if (OnMain) { FxMake(); FxTracer(FromSrc(a[0].Number, a[1].Number, a[2].Number), FromSrc(a[3].Number, a[4].Number, a[5].Number)); } return Nil; });
        L.Def("particle", a => { if (OnMain) GwParticle(a); return Nil; });
        L.Def("decal", a => Nil);
        // sound
        L.Def("emit", a => { if (OnMain) GwSound((int)a[0].Number, a[1].CastToString(), (float)a[2].Number, (float)a[3].Number, Vector3.zero, false, a[5].Type == DataType.Number ? (int)a[5].Number : 0); return Nil; });
        L.Def("emit_at", a => { if (OnMain) GwSound(-1, a[0].CastToString(), (float)a[4].Number, (float)a[5].Number, FromSrc(a[1].Number, a[2].Number, a[3].Number), true); return Nil; });
        L.Def("loop", a => { if (OnMain) GwLoop((int)a[0].Number, a[1].CastToString(), (float)a[2].Number, (float)a[3].Number, a[4].CastToBool()); return Nil; });
        L.Def("shot_every", a => { gwShotEvery = Mathf.Clamp((float)a[0].Number, 0.02f, 2f); return Nil; });
        L.Def("stopsound", a => { if (OnMain) { GwLoopStopped((int)a[0].Number, a[1].CastToString()); GwLoop((int)a[0].Number, a[1].CastToString(), 0f, 1f, false); GwQuiet((int)a[0].Number, a[1].CastToString(), -1); } return Nil; });
        L.Def("has_sound", a => DynValue.NewBoolean(GwHasSound(a[0].CastToString())));
        // the screen
        L.Def("scrw", a => N(gwScrW));
        L.Def("scrh", a => N(gwScrH));
        L.Def("timescale", a => N(gwTimeScale));
        L.Def("bones", a => OnMain ? GwBonesRead(L.Lua) : Nil);
        L.Def("trail", a => { if (OnMain) GwTrail(a); return Nil; });
        L.Def("impact", a => { if (OnMain) GwImpact(a); return Nil; });
        L.Def("notify", a => { note = a[0].CastToString(); return Nil; });
    }

    // ------------------------------------------------------------------ the entities
    bool GwValid(int id)
    {
        if (id == gwPlayer) return true;
        if (id == gwWeaponEnt) return true;
        if (GwMan(id) != null) return true;
        lock (gwEnts) return gwEnts.ContainsKey(id);
    }
    Man GwMan(int id)
    {
        if (!OnMain) return null;
        if (id == gwPlayer) return heroOn ? hero : null;
        foreach (var kv in gwManIds) if (kv.Value == id) return men.Contains(kv.Key) ? kv.Key : null;
        return null;
    }
    int GwManId(Man m)
    {
        if (m == null) return 0;
        if (m.Hero) return gwPlayer;
        if (gwManIds.TryGetValue(m, out int id)) return id;
        id = gwNextId++;
        gwManIds[m] = id;
        gw?.Call("__makeEnt", id, "NPC", "npc_citizen");
        return id;
    }
    GameObject GwGo(int id) => gwEnts.TryGetValue(id, out var e) ? e.Go : null;
    Rigidbody GwBody(int id) => gwEnts.TryGetValue(id, out var e) ? e.Body : null;
    Gun GwGunOf(int id) { var g = kGuns[weapon % kGuns.Length]; return id == gwWeaponEnt ? g : g.Swep != null ? g : null; }

    GwEnt GwMake(int id)
    {
        if (!gwEnts.TryGetValue(id, out var e)) return null;
        if (e.Go == null && OnMain)
        {
            e.Go = new GameObject("GMod " + e.Class);
            e.Go.AddComponent<GwHit>().G = this;
            e.Go.GetComponent<GwHit>().Id = id;
        }
        return e;
    }
    Vector3 GwPos(int id)
    {
        if (!OnMain) return Vector3.zero;
        if (id == gwPlayer) return heroOn && hero != null ? heroPos : cam.transform.position - Vector3.up * 1.6f;
        if (id == gwWeaponEnt) return GwMuzzle();
        if (id == gwVmEnt) return cam.transform.position;
        var m = GwMan(id);
        if (m != null && m.Body != null) return m.Body.Hips.position - Vector3.up * 0.9f;
        var e = GwMake(id);
        return e != null && e.Go != null ? e.Go.transform.position : Vector3.zero;
    }
    Quaternion GwRot(int id)
    {
        if (!OnMain) return Quaternion.identity;
        if (id == gwPlayer || id == gwWeaponEnt) return Quaternion.LookRotation(GwAimRay().direction) * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 0f);
        var e = GwMake(id);
        return e != null && e.Go != null ? e.Go.transform.rotation : Quaternion.identity;
    }
    void GwSetPos(int id, Vector3 p)
    {
        if (id == gwPlayer) { GwHeroTo(p); return; } // (a teleport, a dash: him, through what's solid no more than his mover lets him)
        var e = GwMake(id);
        if (e == null || e.Go == null) return;
        if (e.Body != null) { e.Body.position = p; e.Go.transform.position = p; }
        else e.Go.transform.position = p;
    }
    // the hero put somewhere by the Lua: his mover moved there (it stops at walls as he would)
    void GwHeroTo(Vector3 p)
    {
        if (!OnMain || !heroOn || hero == null || vrOn) return;
        var cc = HeroMover();
        if (cc == null) return;
        PlaceMover();
        cc.Move(p - heroPos);
        heroPos = cc.transform.position;
    }
    // a Move hook that moved him itself (flight): where it put him, how fast; his own walking and gravity left out
    // till the next frame says otherwise
    bool gwMoveOwned;
    Vector3 gwMoveVel;
    Vector3 GwVel(int id)
    {
        if (id == gwPlayer && heroOn) return gwMoveOwned ? gwMoveVel : new Vector3(heroVel.x, heroVy, heroVel.z);
        var e = gwEnts.TryGetValue(id, out var x) ? x : null;
        if (e == null) return Vector3.zero;
        return e.Body != null ? e.Body.linearVelocity : e.Vel;
    }
    void GwSetVel(int id, Vector3 v, bool add)
    {
        if (id == gwPlayer)
        {
            if (!OnMain || !heroOn || hero == null) return;
            Vector3 now = new Vector3(heroVel.x, heroVy, heroVel.z), want = add ? now + v : v;
            heroVel = new Vector3(want.x, 0f, want.z);
            heroVy = want.y;
            if (want.y > 0.5f) heroGround = false; // (a push up: off the ground)
            return;
        }
        var e = GwMake(id);
        if (e == null) return;
        if (e.Body != null) e.Body.linearVelocity = add ? e.Body.linearVelocity + v : v;
        else e.Vel = add ? e.Vel + v : v;
    }
    void GwRemove(int id)
    {
        if (!gwEnts.TryGetValue(id, out var e)) return;
        lock (gwEnts) gwEnts.Remove(id);
        gwOwner.Remove(id);
        if (e.Go != null && OnMain) Destroy(e.Go);
        GwLoop(id, null, 0f, 1f, false);
        GwQuiet(id, null, -1, true); // (what it had going round and round; a shot's tail rings out)
    }

    // without physics: along its velocity (a rocket that flies itself); a parent's child with it
    void GwEntsMove(float dt)
    {
        foreach (var e in gwEnts.Values)
        {
            if (e.Go == null) continue;
            if (e.Parent >= 0)
            {
                var pg = GwGo(e.Parent);
                if (pg != null) e.Go.transform.position = pg.transform.position;
                continue;
            }
            if (e.Body == null && e.Vel.sqrMagnitude > 0f) e.Go.transform.position += e.Vel * dt;
        }
    }

    // its model (a prop's, a projectile's): read on a thread, put in when it's there
    void GwModel(int id, string model)
    {
        var e = GwMake(id);
        if (e == null || e.Go == null) return;
        e.Model = (model ?? "").Replace('\\', '/').ToLowerInvariant();
        string spec = GwSpec(e.Model);
        if (spec == null) return;
        string glb = Path.Combine(Application.temporaryCachePath, "gmod", "models", "p_" + Hash(spec) + ".glb");
        string roots = string.Join("|", gwRootsCopy());
        if (File.Exists(glb)) { GwPutModel(e, glb); return; }
        new Thread(() =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(glb));
                if (dmdl_static(Z(spec), Z(glb), Z(roots), 256, null) != 0) Debug.LogWarning("[GMod] " + e.Model + ": " + NativeError());
            }
            catch (Exception) { }
            lock (gwModelsDone) gwModelsDone.Enqueue((id, glb));
        }) { IsBackground = true, Name = "GMod prop" }.Start();
    }
    readonly Queue<(int id, string glb)> gwModelsDone = new Queue<(int, string)>();
    void GwPutModel(GwEnt e, string glb)
    {
        if (e.Go == null || !File.Exists(glb)) return;
        try
        {
            var made = GlbScene.Load(File.ReadAllBytes(glb), e.Class, matProp);
            if (made?.Root == null) return;
            if (e.Look != null) Destroy(e.Look);
            e.Look = made.Root;
            e.Look.transform.SetParent(e.Go.transform, false);
            foreach (var c in e.Look.GetComponentsInChildren<Collider>()) Destroy(c);
            GwLook(e);
            if (e.Physics) GwCollider(e);
        }
        catch (Exception ex) { Debug.LogWarning("[GMod] " + ex.Message); }
    }
    void GwPhysics(int id, int solid = 6, float radius = 0f)
    {
        var e = GwMake(id);
        if (e == null || e.Go == null || e.Body != null) return;
        e.Physics = true;
        if (solid < 0 && radius > 0f) e.Radius = radius; // (PhysicsInitSphere / Box: a ball that size)
        e.Body = e.Go.AddComponent<Rigidbody>();
        e.Body.mass = 2f;
        e.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        e.Body.linearVelocity = e.Vel;
        GwCollider(e);
    }
    void GwCollider(GwEnt e)
    {
        foreach (var c in e.Go.GetComponents<Collider>()) Destroy(c);
        if (e.Radius > 0f)
        {
            var ball = e.Go.AddComponent<SphereCollider>();
            ball.radius = e.Radius;
            GwNotOwner(ball);
            return;
        }
        var b = new Bounds(e.Go.transform.position, Vector3.one * 0.1f);
        bool any = false;
        if (e.Look != null)
            foreach (var r in e.Look.GetComponentsInChildren<Renderer>()) { if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true; }
        var box = e.Go.AddComponent<BoxCollider>();
        box.center = e.Go.transform.InverseTransformPoint(b.center);
        box.size = Vector3.Max(b.size, Vector3.one * 0.05f);
        GwNotOwner(box);
    }
    // not into the one who fired it (the engine's owner rule)
    void GwNotOwner(Collider box)
    {
        if (heroOn && hero != null && hero.Body != null)
            foreach (var c in hero.Body.transform.root.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, c);
        if (heroRb != null) foreach (var c in heroRb.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, c);
    }

    // ------------------------------------------------------------------ bullets
    // bullet(attacker, inflictor, src xyz, dir xyz, distance, damage, force, tracer name, tracer, ignore, hull):
    // hit, pos xyz, normal xyz, entity, fraction, material, sky, world, hitgroup
    DynValue GwBullet(CallbackArguments a)
    {
        Vector3 src = FromSrc(a[2].Number, a[3].Number, a[4].Number);
        Vector3 dir = DirFromSrc(a[5].Number, a[6].Number, a[7].Number).normalized;
        float dist = Mathf.Min((float)a[8].Number * kSrc, 400f);
        float dmg = (float)a[9].Number;
        int tracer = a[12].Type == DataType.Number ? (int)a[12].Number : 1;
        var ray = new Ray(src, dir);
        var gun = kGuns[weapon % kGuns.Length];
        int shooter = a[0].Type == DataType.Number ? (int)a[0].Number : 0;
        if (shooter == gwPlayer) { gwShotFrame = Time.frameCount; gwTailDone = null; }
        bool ownImpact = a[15].Type == DataType.Number && a[15].Number != 0, luaTracer = a[16].Type == DataType.Number && a[16].Number != 0;
        if ((tracer != 0 || luaTracer) && shooter == gwPlayer && fxMuzzleFrame != Time.frameCount) GwMuzzleFlash(); // (its tracer from the muzzle)
        if (luaTracer) tracer = 0; // (the addon's effect draws it)
        var man = Pick(ray, out Vector3 point);
        float manAt = man != null ? Vector3.Dot(point - src, dir) : float.MaxValue;
        if (man != null && (manAt > dist || manAt < 0f)) man = null;
        bool wall = Physics.Raycast(ray, out var hit, dist, VrWorldMask(), QueryTriggerInteraction.Ignore);
        if (wall && hit.collider.GetComponentInParent<Mannequin>() != null) wall = false; // (a man's own colliders: Pick's)
        if (man != null && (!wall || manAt <= hit.distance))
        {
            // (the bullet's camera flies it to him: it strikes when it gets there)
            bool held = shooter == gwPlayer && !man.Rising && GwKcTake(man, ray, gun, dmg, a[17].Type == DataType.Number ? (int)a[17].Number : 1, dist, luaTracer);
            if (!held && (tracer != 0 || luaTracer || dmg >= gun.Damage * 0.5f))
            {
                int flashed = fxMuzzleFrame;
                if (tracer == 0) fxMuzzleFrame = -1;
                Missed(ray, man, gun);
                fxMuzzleFrame = flashed;
            }
            if (!held && !man.Rising)
            {
                Attacked(man);
                if (man.Killed) nm.ShootAlong(man.Body.transform, ray.origin, ray.direction, 20f, "POWERFUL_WEAPON", 0f);
                else GwShootMan(man, ray, gun, dmg);
            }
            Vector3 ps = ToSrc(point), n = DirToSrc(-dir);
            return DynValue.NewTuple(DynValue.True, DynValue.NewNumber(ps.x), DynValue.NewNumber(ps.y), DynValue.NewNumber(ps.z),
                DynValue.NewNumber(n.x), DynValue.NewNumber(n.y), DynValue.NewNumber(n.z), DynValue.NewNumber(GwManId(man)),
                DynValue.NewNumber(manAt / Mathf.Max(dist, 0.01f)), DynValue.NewNumber(70 /* MAT_FLESH */), DynValue.False, DynValue.False, DynValue.NewNumber(2), DynValue.NewBoolean(held));
        }
        if (!ownImpact)
        {
            int flashed = fxMuzzleFrame;
            if (tracer == 0) fxMuzzleFrame = -1; // (FxBullet's tracer only with a muzzle flash this frame)
            Missed(ray, null, gun);
            fxMuzzleFrame = flashed;
        }
        else if (tracer != 0 && fxMuzzleFrame == Time.frameCount) FxTracer(fxMuzzlePos, wall ? hit.point : src + dir * Mathf.Min(dist, 120f));
        if (wall)
        {
            var gh = hit.collider.GetComponentInParent<GwHit>();
            int ent = gh != null ? gh.Id : 0;
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic) hit.rigidbody.AddForceAtPosition(dir * Mathf.Min(dmg * 0.04f * gunPush, 8f), hit.point, ForceMode.Impulse);
            if (ent != 0) gw.Call("__gmod_hurt", ent, dmg, gwPlayer, 2 /* DMG_BULLET */);
            Vector3 ps = ToSrc(hit.point), n = DirToSrc(hit.normal);
            return DynValue.NewTuple(DynValue.True, DynValue.NewNumber(ps.x), DynValue.NewNumber(ps.y), DynValue.NewNumber(ps.z),
                DynValue.NewNumber(n.x), DynValue.NewNumber(n.y), DynValue.NewNumber(n.z), ent != 0 ? DynValue.NewNumber(ent) : DynValue.Nil,
                DynValue.NewNumber(hit.distance / Mathf.Max(dist, 0.01f)), DynValue.NewNumber(67 /* MAT_CONCRETE */), DynValue.False, DynValue.NewBoolean(ent == 0), DynValue.NewNumber(0));
        }
        Vector3 end = ToSrc(src + dir * dist);
        return DynValue.NewTuple(DynValue.False, DynValue.NewNumber(end.x), DynValue.NewNumber(end.y), DynValue.NewNumber(end.z),
            DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.Nil, DynValue.NewNumber(1), DynValue.NewNumber(0), DynValue.True, DynValue.False, DynValue.NewNumber(0));
    }

    // a bullet in him: Delirium's reaction to the gun, his health down by the bullet's own damage
    void GwShootMan(Man m, Ray ray, Gun gun, float dmg)
    {
        var owner = m.Body.transform;
        float before = m.Health;
        float left = nm.ShootWeapon(owner, ray.origin, ray.direction, gun.Name, god ? 200f + gun.Damage : m.Health);
        if (!god)
        {
            // Delirium took the table's damage (head shots more): scaled to this bullet's
            float took = left >= 0f ? before - left : gun.Damage;
            m.Health = Mathf.Max(0f, before - took * Mathf.Clamp(dmg / Mathf.Max(gun.Damage, 1f), 0.05f, 3f));
            if (m.Health <= 0f || nm.State(owner).Dead) m.Killed = true;
        }
    }

    void GwHurtMan(Man m, Vector3 at, Vector3 push, float dmg)
    {
        if (m.Body == null || m.Rising || m.Hero) return;
        Attacked(m);
        nm.Ragdoll(m.Body.transform, push * Mathf.Clamp(dmg * 0.6f, 5f, 120f));
        if (!god) { m.Health = Mathf.Max(0f, m.Health - dmg); if (m.Health <= 0f) m.Killed = true; }
    }

    DynValue GwTrace(CallbackArguments a)
    {
        Vector3 s = FromSrc(a[0].Number, a[1].Number, a[2].Number), e = FromSrc(a[3].Number, a[4].Number, a[5].Number);
        Vector3 d = e - s;
        float len = d.magnitude;
        float hull = a[7].Type == DataType.Number ? (float)a[7].Number * kSrc : 0f;
        var filter = new HashSet<int>();
        string f = a[6].CastToString() ?? "";
        foreach (string x in f.Split(',')) if (int.TryParse(x, out int id)) filter.Add(id);
        if (len < 1e-5f) return DynValue.NewTuple(DynValue.False, V3(ToSrc(e)).Tuple[0], V3(ToSrc(e)).Tuple[1], V3(ToSrc(e)).Tuple[2]);
        var ray = new Ray(s, d / len);
        RaycastHit best = default;
        bool got = false;
        var hits = hull > 0.01f ? Physics.SphereCastAll(ray, hull, len, VrWorldMask(), QueryTriggerInteraction.Ignore) : Physics.RaycastAll(ray, len, VrWorldMask(), QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            var gh = h.collider.GetComponentInParent<GwHit>();
            if (gh != null && filter.Contains(gh.Id)) continue;
            if (h.collider.GetComponentInParent<Mannequin>() != null) continue;
            if (!got || h.distance < best.distance) { best = h; got = true; }
        }
        // the men too (not the filtered: the shooter)
        var man = Pick(ray, out Vector3 point);
        float manAt = man != null ? Vector3.Dot(point - s, ray.direction) : float.MaxValue;
        if (man != null && manAt >= 0f && manAt <= len && (!got || manAt < best.distance) && !filter.Contains(GwManId(man)))
        {
            Vector3 p = ToSrc(point), n = DirToSrc(-ray.direction);
            return DynValue.NewTuple(DynValue.True, DynValue.NewNumber(p.x), DynValue.NewNumber(p.y), DynValue.NewNumber(p.z), DynValue.NewNumber(n.x), DynValue.NewNumber(n.y), DynValue.NewNumber(n.z),
                DynValue.NewNumber(GwManId(man)), DynValue.NewNumber(manAt / len), DynValue.NewNumber(70), DynValue.False, DynValue.False, DynValue.NewNumber(2));
        }
        if (got)
        {
            var gh = best.collider.GetComponentInParent<GwHit>();
            Vector3 p = ToSrc(best.point), n = DirToSrc(best.normal);
            return DynValue.NewTuple(DynValue.True, DynValue.NewNumber(p.x), DynValue.NewNumber(p.y), DynValue.NewNumber(p.z), DynValue.NewNumber(n.x), DynValue.NewNumber(n.y), DynValue.NewNumber(n.z),
                gh != null ? DynValue.NewNumber(gh.Id) : DynValue.Nil, DynValue.NewNumber(best.distance / len), DynValue.NewNumber(67), DynValue.False, DynValue.NewBoolean(gh == null), DynValue.NewNumber(0));
        }
        Vector3 pe = ToSrc(e);
        return DynValue.NewTuple(DynValue.False, DynValue.NewNumber(pe.x), DynValue.NewNumber(pe.y), DynValue.NewNumber(pe.z), DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.NewNumber(1),
            DynValue.Nil, DynValue.NewNumber(1), DynValue.NewNumber(0), DynValue.False, DynValue.False, DynValue.NewNumber(0));
    }

    // util.BlastDamage: this game's blast, its size the weapon's (the menu's blast look); the props pushed
    void GwBlast(Vector3 at, float radius, float damage)
    {
        float r0 = blastRadius;
        blastRadius = Mathf.Clamp(radius, 1f, 20f);
        try { Blast(at, damage); }
        finally { blastRadius = r0; }
        foreach (var c in Physics.OverlapSphere(at, radius, ~0, QueryTriggerInteraction.Ignore))
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) c.attachedRigidbody.AddExplosionForce(Mathf.Clamp(damage, 10f, 300f) * 0.15f, at, radius, 0.4f, ForceMode.Impulse);
        // the Lua's things in it (C4 sets off C4)
        var ids = new List<int>(gwEnts.Keys);
        foreach (int id in ids)
            if (gwEnts.TryGetValue(id, out var e) && e.Go != null && Vector3.Distance(e.Go.transform.position, at) < radius)
                gw.Call("__gmod_hurt", id, damage * (1f - Vector3.Distance(e.Go.transform.position, at) / radius), gwPlayer, 64 /* DMG_BLAST */);
    }

    // ------------------------------------------------------------------ effects
    // the engine's own effects by name (an addon's own are its Lua's): explosions, muzzle flashes
    void GwEffect(CallbackArguments a)
    {
        string name = (a[0].CastToString() ?? "").ToLowerInvariant();
        Vector3 o = FromSrc(a[1].Number, a[2].Number, a[3].Number);
        Vector3 n = DirFromSrc(a[4].Number, a[5].Number, a[6].Number);
        float scale = a[8].Type == DataType.Number ? (float)a[8].Number : 1f;
        if (name.Contains("explosion") || name.Contains("megabomb") || name.Contains("boom") || name.Contains("explode") || name == "cball_explode")
        {
            Play(Sfx.Boom, o, 1f);
            Flash(o, Mathf.Clamp(2f * scale, 1f, 6f));
            BlastAfter(o, Mathf.Clamp(scale, 0.4f, 1.5f), blastLook);
            Kick(o, 0.8f, 20f);
        }
        else if (name.Contains("muzzle")) GwMuzzleFlash();
        else if (name.Contains("spark") || name == "impact" || name.Contains("ricochet"))
        {
            FxMake();
            if (fx.Sparks != null) fx.Sparks.Emit(new ParticleSystem.EmitParams { position = o, velocity = (n + UnityEngine.Random.insideUnitSphere * 0.6f) * 3f, startLifetime = 0.4f, startSize = 0.02f }, 6);
        }
        else if (name.Contains("blood")) FxBlood(o, n, 0.5f);
        else if (name.Contains("smoke") || name.Contains("dust")) FxLanded(o, 0.6f * scale);
    }

    void GwMuzzleFlash()
    {
        var gun = kGuns[weapon % kGuns.Length];
        if (gun.Fists) return;
        Vector3 m = GwMuzzle();
        bool fp = GwFirstPerson;
        gwFlashAt = Time.time; gwFlashPos = fp ? cam.transform.position + cam.transform.forward * 0.7f + cam.transform.right * 0.12f - cam.transform.up * 0.05f : m;
        Vector3 fwd = fp ? GwAimRay().direction : gunModel != null ? gunModel.transform.right : GwAimRay().direction;
        Vector3 side = fp ? cam.transform.right + cam.transform.up * 0.3f : gunModel != null ? gunModel.transform.TransformDirection(new Vector3(0f, 0.5f, -1f)) : Vector3.up;
        var look = gun;
        if (gun.Swep != null) foreach (var g in kGuns) if (g.Name == gun.Look) { look = g; break; }
        if (fxMuzzleFrame != Time.frameCount) FxMuzzle(m, fwd, side, look);
        if (heroOn && !vrOn)
        {
            float kick = Mathf.Clamp(gun.Damage / 60f, 0.2f, 1.1f);
            Kick(cam.transform.position, 0.1f + 0.2f * kick, 10f);
        }
        if (vrOn && vrR != null) vrR.HapticPulse(gun.Long ? 0.9f : 0.6f, 0.06f);
    }

    // ------------------------------------------------------------------ the view model's sequences
    // what happens in the sequence that's playing (a sound, a flash), as it's passed
    readonly List<(int ev, string opt, string name)> gwEvents = new List<(int, string, string)>();
    void GwRigEvents()
    {
        var r = GwVmRig();
        if (gwWeaponEnt < 0 || r?.M == null || r.M.State != 1 || r.Seq < 0 || r.Seq >= r.M.Seqs.Length) return;
        var q = r.M.Seqs[r.Seq];
        float now = r.Now(Time.time);
        if (r.EvStart != r.Start && now < r.EvLast || r.EvFor != r.Seq || r.Began) { r.EvLast = -1f; r.EvFor = r.Seq; r.Began = false; }
        r.EvStart = r.Start;
        gwEvents.Clear();
        foreach (var (c, ev, opt, name) in q.Events)
            if (now >= r.EvLast ? c > r.EvLast && c <= now : c > r.EvLast || c <= now) gwEvents.Add((ev, opt, name)); // (round again: a loop's)
        r.EvLast = now;
        if (gwEvents.Count == 0) return;
        foreach (var (ev, opt, name) in gwEvents.ToArray()) gw.Call("__gmod_vm_event", gwWeaponEnt, ev, opt, name);
    }

    // ------------------------------------------------------------------ sounds
    readonly Dictionary<string, AudioClip> gwClips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
    AudioClip GwClip(string path)
    {
        if (string.IsNullOrEmpty(path) || gw == null) return null;
        if (gwClips.TryGetValue(path, out var c)) return c;
        string file = gw.Find("sound/" + path.Replace('\\', '/').TrimStart('/'));
        AudioClip clip = null;
        if (file != null)
        {
            try
            {
                var info = new int[2];
                int frames, n = 0;
                short[] pcm = null;
                lock (gwSnd)
                {
                    frames = dsnd_decode(Z(file), info);
                    if (frames > 0 && info[0] > 0) { pcm = new short[frames * info[0]]; n = dsnd_pcm(pcm, pcm.Length); }
                }
                if (pcm != null && info[1] > 0)
                {
                    var data = new float[n];
                    for (int i = 0; i < n; i++) data[i] = pcm[i] / 32768f;
                    clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), n / info[0], info[0], info[1], false);
                    clip.SetData(data, 0);
                    int ls = -1, le = -1;
                    GwWavLoop(file, ref ls, ref le);
                    gwPcm[path] = new GwPcmData { Data = data, Ch = info[0], Rate = info[1], LoopStart = ls, LoopEnd = le };
                }
                else Debug.LogWarning("[GMod] " + path + ": " + NativeError());
            }
            catch (Exception e) { Debug.LogWarning("[GMod] " + path + ": " + e.Message); }
        }
        gwClips[path] = clip;
        return clip;
    }
    // a sound's samples and its loop (a .wav's smpl or cue chunk: Source plays it from the start, then loops from there
    // till it's told to stop, however it was started)
    sealed class GwPcmData { public float[] Data; public int Ch, Rate, LoopStart, LoopEnd; public bool Loops => LoopStart >= 0; }
    readonly Dictionary<string, GwPcmData> gwPcm = new Dictionary<string, GwPcmData>(StringComparer.OrdinalIgnoreCase);
    static void GwWavLoop(string file, ref int start, ref int end)
    {
        if (!file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var b = File.ReadAllBytes(file);
            int i = 12;
            while (i + 8 <= b.Length)
            {
                int size = BitConverter.ToInt32(b, i + 4);
                if (size < 0) return;
                if (b[i] == 's' && b[i + 1] == 'm' && b[i + 2] == 'p' && b[i + 3] == 'l' && size >= 36 + 24 && i + 8 + 60 <= b.Length)
                {
                    int loops = BitConverter.ToInt32(b, i + 8 + 28);
                    if (loops > 0) { start = Mathf.Max(0, BitConverter.ToInt32(b, i + 8 + 36 + 8)); end = BitConverter.ToInt32(b, i + 8 + 36 + 12); return; }
                }
                else if (b[i] == 'c' && b[i + 1] == 'u' && b[i + 2] == 'e' && b[i + 3] == ' ' && size >= 28 && start < 0 && i + 8 + 28 <= b.Length && BitConverter.ToInt32(b, i + 8) > 0)
                    start = Mathf.Max(0, BitConverter.ToInt32(b, i + 8 + 4 + 20)); // (its first cue's sample, to the end)
                i += 8 + size + (size & 1);
            }
        }
        catch (Exception) { }
    }
    // a looping sound's clip: the whole sound, then its loop part again and again (read on the audio thread)
    AudioClip GwLoopClip(string path)
    {
        var clip = GwClip(path);
        if (clip == null || !gwPcm.TryGetValue(path, out var d)) return clip;
        int frames = d.Data.Length / d.Ch;
        int ls = d.LoopStart, le = d.LoopEnd;
        if (ls <= 0 || ls >= frames - 1) return clip; // (no loop part: the whole of it loops)
        if (le <= ls || le >= frames) le = frames - 1;
        int cur = 0;
        var data = d.Data;
        int ch = d.Ch;
        return AudioClip.Create(clip.name + " loop", frames, ch, d.Rate, true, buf =>
        {
            for (int i = 0; i < buf.Length; i += ch)
            {
                for (int c = 0; c < ch && i + c < buf.Length; c++) buf[i + c] = data[cur * ch + c];
                cur++;
                if (cur > le) cur = ls;
            }
        });
    }
    // a voice at work: whose sound, on which channel, which file (StopSound and the next sound on its channel find it)
    sealed class GwSaid { public AudioSource S; public int Ent = -1, Chan; public string Path = ""; public float Pitch = 1f, Vol, Born, Dying = -1f; public bool Loop, Gun, Shut; public float Since; public AudioClip Own; }
    GwSaid[] gwVoiced;
    GwSaid GwVoice()
    {
        if (gwVoiced == null)
        {
            var root = new GameObject("GMod sounds");
            gwVoiced = new GwSaid[OnQuest ? 16 : 28];
            for (int i = 0; i < gwVoiced.Length; i++)
            {
                var s = root.AddComponent<AudioSource>();
                s.playOnAwake = false;
                gwVoiced[i] = new GwSaid { S = s };
            }
        }
        // one that's done, else the oldest that isn't a loop
        GwSaid old = null;
        foreach (var v in gwVoiced)
        {
            if (!v.S.isPlaying && !v.Shut && (!gwHushed || !v.Loop)) { old = v; break; }
            if (old == null || (old.Loop && !v.Loop) || (old.Loop == v.Loop && v.Born < old.Born)) old = v;
        }
        GwSaidEnd(old);
        return old;
    }
    static void GwSaidEnd(GwSaid v)
    {
        v.S.Stop();
        v.S.clip = null;
        v.S.loop = false;
        if (v.Own != null) Destroy(v.Own);
        v.Own = null;
        v.Ent = -1; v.Path = ""; v.Loop = v.Gun = v.Shut = false; v.Dying = -1f;
    }
    // an entity's sounds stopped (a few milliseconds' fade: no click): by file, by channel (>= 0), only its loops, or all
    void GwQuiet(int ent, string path, int chan, bool loops = false)
    {
        if (gwVoiced == null) return;
        foreach (var v in gwVoiced)
            if (v.Ent == ent && v.Dying < 0f && (path == null || string.Equals(v.Path, path, StringComparison.OrdinalIgnoreCase)) && (chan < 0 || v.Chan == chan) && (!loops || v.Loop)) v.Dying = 0f;
    }
    bool gwHushed; // (the game paused: its loops wait)
    void GwVoicesUpdate(float dt)
    {
        bool hush = paused || Time.timeScale <= 0f;
        if (hush != gwHushed)
        {
            gwHushed = hush;
            foreach (var s in gwLoops.Values) if (s != null) { if (hush) s.Pause(); else s.UnPause(); }
            if (gwVoiced != null) foreach (var v in gwVoiced) if (v.Loop) { if (hush) v.S.Pause(); else v.S.UnPause(); }
        }
        if (gwVoiced == null || hush) return;
        foreach (var v in gwVoiced)
        {
            if (v.Ent == -1) continue;
            if (v.Dying >= 0f)
            {
                v.Dying += dt;
                float k = 1f - v.Dying / 0.035f;
                if (k <= 0f) { GwSaidEnd(v); continue; }
                v.S.volume = v.Vol * k;
            }
            else if (!v.S.isPlaying && !v.Shut) { GwSaidEnd(v); continue; }
            if (!v.Loop) continue;
            v.S.pitch = v.Pitch * GwSlowPitch(true);
            GwGunLoop(v, dt);
        }
    }
    // An automatic's fire as one looping sound (EmitSound a "..._loop" as it starts, StopSound and its tail once it's let
    // go): the loop has a shot every so often whatever is fired, the script stops it a moment late, and the tail starts
    // with a shot of its own, so one tap was a little burst. Here it's as many shots as were fired: with the trigger up,
    // it's cut just before its next shot, and the tail goes on from after its own.
    float gwShotEvery = 0.1f;   // s between its shots (what the Lua set its next fire to)
    int gwShotFrame = -9;       // the hero's last bullet
    string gwTailDone;          // the tail played already: the script's own call for it is let pass
    GwSaid gwEndVoice;          // the weapon's last sound that wasn't a loop, and when
    int gwEndFrame = -9;
    readonly Dictionary<string, string> gwTails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // a loop's tail
    void GwGunLoop(GwSaid v, float dt)
    {
        if (v.Ent != gwWeaponEnt || v.Dying >= 0f) return;
        if (Time.frameCount == gwShotFrame) { v.Gun = true; v.Since = 0f; if (v.Shut) { v.Shut = false; v.S.UnPause(); } return; }
        if (!v.Gun || v.Shut) return;
        v.Since += dt * v.S.pitch;
        if ((gwKeysNow & 1) != 0 || v.Since < gwShotEvery - 0.014f) return;
        v.Shut = true;
        v.S.Pause();
        if (gwTails.TryGetValue(v.Path, out string tail)) { gwTailDone = null; GwSound(v.Ent, tail, v.Vol / Mathf.Max(volume, 0.01f), 100f, Vector3.zero, false, 6, true); gwTailDone = tail; }
    }
    // where a tail starts when its loop has been playing: after the shot it begins with
    float GwTailFrom(string path)
    {
        if (!gwPcm.TryGetValue(path, out var d)) return 0f;
        int n = Mathf.Min((int)(0.025f * d.Rate), d.Data.Length / d.Ch / 4) * d.Ch, at = (int)(gwShotEvery * d.Rate) * d.Ch;
        if (n <= 0 || at + n * 2 >= d.Data.Length) return 0f;
        float a = 0f, b = 0f;
        for (int i = 0; i < n; i++) { a += Mathf.Abs(d.Data[i]); b += Mathf.Abs(d.Data[at + i]); }
        return a > b * 0.85f ? gwShotEvery : 0f;
    }
    // the script stops the loop: its tail is what the weapon has just played (or plays in a moment)
    void GwLoopStopped(int ent, string path)
    {
        if (ent != gwWeaponEnt || gwVoiced == null) return;
        foreach (var v in gwVoiced)
            if (v.Ent == ent && v.Loop && v.Gun && v.Dying < 0f && string.Equals(v.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                gwLoopOff = path; gwLoopOffFrame = Time.frameCount;
                if (gwEndFrame == Time.frameCount && gwEndVoice != null && !gwEndVoice.Loop && gwEndVoice.Ent == ent) { gwTails[path] = gwEndVoice.Path; gwEndVoice.S.time = GwTailFrom(gwEndVoice.Path); }
                return;
            }
    }
    string gwLoopOff;
    int gwLoopOffFrame = -9;

    // in slow motion a sound's lower; a loop (an automatic's fire) goes as slow as its shots do
    float GwSlowPitch(bool loop) { float k = SoundSpeed; return k >= 0.99f ? 1f : loop ? Mathf.Clamp(k, 0.3f, 1f) : Mathf.Lerp(0.55f, 1f, k); }
    bool GwHasSound(string path)
    {
        if (string.IsNullOrEmpty(path) || gw == null) return false;
        return gw.Find("sound/" + path.Replace('\\', '/').TrimStart('/')) != null;
    }
    // Source's channels: a new sound on an entity's weapon, voice, item or body channel takes the place of the one
    // there; on CHAN_AUTO (0) and CHAN_STATIC (6) they're side by side
    void GwSound(int ent, string path, float vol, float pitch, Vector3 at, bool hasAt, int chan = 0, bool tail = false)
    {
        if (!hasAt && !tail && ent == gwWeaponEnt && gwTailDone != null && string.Equals(path, gwTailDone, StringComparison.OrdinalIgnoreCase)) { gwTailDone = null; return; }
        if (chan >= 1 && chan <= 5 && !hasAt) GwQuiet(ent, null, chan);
        var clip = GwClip(path);
        if (volume <= 0f) return;
        if (clip == null) { GwOwnSound(path); return; }
        Vector3 p = hasAt ? at : GwPos(ent);
        bool mine = !hasAt && (ent == gwWeaponEnt || ent == gwPlayer || ent == gwVmEnt || ent == 0);
        float far = mine ? 0f : Vector3.Distance(Ear, p);
        float v = Mathf.Clamp01(volume * Mathf.Clamp01(vol <= 0f ? 1f : vol) / (1f + far * 0.06f));
        if (v < 0.01f) return;
        bool loop = !hasAt && gwPcm.TryGetValue(path, out var d) && d.Loops;
        if (loop) GwQuiet(ent, path, -1); // (started again)
        var s = GwVoice();
        if (loop)
        {
            var round = GwLoopClip(path);
            if (round != clip) s.Own = round;
            clip = round;
        }
        s.Ent = hasAt ? -2 : ent; s.Path = path; s.Chan = chan; s.Loop = loop; s.Born = Time.unscaledTime; s.Vol = v; s.Dying = -1f;
        s.Pitch = Mathf.Clamp((pitch > 0f ? pitch : 100f) / 100f, 0.3f, 3f);
        s.S.clip = clip;
        s.S.loop = loop;
        s.S.volume = v;
        s.S.pitch = s.Pitch * GwSlowPitch(loop);
        s.S.Play();
        if (hasAt || ent != gwWeaponEnt || loop) return;
        if (tail) { s.S.time = GwTailFrom(path); return; }
        gwEndVoice = s; gwEndFrame = Time.frameCount;
        if (gwLoopOffFrame == Time.frameCount) { gwTails[gwLoopOff] = path; s.S.time = GwTailFrom(path); }
    }
    // a shot whose sound isn't in the addon (Garry's Mod's or HL2's own: "Weapon_AR2.Single"): one of the game's like it
    int gwOwnSoundFrame = -1;
    void GwOwnSound(string path)
    {
        string n = (path ?? "").ToLowerInvariant();
        if (!n.StartsWith("weapon") || gwOwnSoundFrame == Time.frameCount) return;
        bool Has(params string[] w) { foreach (string x in w) if (n.Contains(x)) return true; return false; }
        if (Has("empty", "dryfire", "clipempty")) { Play(Sfx.Clunk, Ear, 0.35f); return; }
        if (!Has("single", "fire", "shoot", "shot1", "burst", "double") || Has("reload", "loop", "draw", "bolt", "clip", "slide", "special", "end")) return;
        gwOwnSoundFrame = Time.frameCount;
        string of = Has("357", "deagle", "revolver") ? "deagle" : Has("shotgun", "m3", "xm1014") ? "shotgun" : Has("awp", "scout", "sniper", "crossbow", "sg550", "g3sg1") ? "sniper"
            : Has("ar2", "ak47", "m4a1", "famas", "galil", "aug", "sg552", "m249") ? "ak47" : Has("smg", "mp5", "mac10", "tmp", "ump", "p90") ? "smg" : Has("pistol", "glock", "usp", "p228", "elite", "fiveseven") ? "pistol" : kGuns[weapon % kGuns.Length].Name;
        foreach (var g in kGuns) if (g.Swep == null && g.Name == of) { PlayGunOf(g, Ear); return; }
    }
    // CreateSound: a loop of its own per entity and file
    readonly Dictionary<string, AudioSource> gwLoops = new Dictionary<string, AudioSource>();
    void GwLoop(int ent, string path, float vol, float pitch, bool on)
    {
        if (path == null)
        {
            foreach (var kv in new List<KeyValuePair<string, AudioSource>>(gwLoops))
                if (kv.Key.StartsWith(ent + "|")) { if (kv.Value != null) Destroy(kv.Value.gameObject); gwLoops.Remove(kv.Key); }
            return;
        }
        string key = ent + "|" + path;
        gwLoops.TryGetValue(key, out var s);
        if (!on)
        {
            if (s != null) { Destroy(s.gameObject); gwLoops.Remove(key); }
            return;
        }
        // (ChangeVolume(0) leaves it going, quiet, as Garry's Mod does: turned up again, it goes on where it was)
        if (s == null)
        {
            var clip = GwLoopClip(path);
            if (clip == null) return;
            s = new GameObject("GMod loop " + path).AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            gwLoopPitch[s] = 1f;
            s.spatialBlend = ent == gwWeaponEnt || ent == gwPlayer || ent == gwVmEnt ? 0f : 1f;
            gwLoops[key] = s;
        }
        s.volume = Mathf.Clamp01(vol) * volume;
        gwLoopPitch[s] = Mathf.Clamp(pitch, 0.3f, 3f);
        s.pitch = gwLoopPitch[s] * GwSlowPitch(true);
        if (!s.isPlaying) s.Play();
    }
    readonly Dictionary<AudioSource, float> gwLoopPitch = new Dictionary<AudioSource, float>();
    void GwLoopsUpdate()
    {
        GwVoicesUpdate(Time.unscaledDeltaTime);
        if (gwLoopPitch.Count > gwLoops.Count) { gwLoopPitch.Clear(); foreach (var s in gwLoops.Values) if (s != null) gwLoopPitch[s] = s.pitch / GwSlowPitch(true); }
        foreach (var kv in gwLoops)
        {
            if (kv.Value == null) continue;
            int bar = kv.Key.IndexOf('|');
            if (bar > 0 && int.TryParse(kv.Key.Substring(0, bar), out int id)) kv.Value.transform.position = GwPos(id);
            if (gwLoopPitch.TryGetValue(kv.Value, out float of)) kv.Value.pitch = of * GwSlowPitch(true);
        }
        // the props' models read since
        lock (gwModelsDone)
            while (gwModelsDone.Count > 0)
            {
                var d = gwModelsDone.Dequeue();
                if (gwEnts.TryGetValue(d.id, out var e)) GwPutModel(e, d.glb);
            }
    }

    // (ResetAll) everything the Lua made: gone
    void GmodWeaponsReset()
    {
        foreach (var e in new List<GwEnt>(gwEnts.Values)) if (e.Go != null) Destroy(e.Go);
        gwEnts.Clear();
        foreach (var s in gwLoops.Values) if (s != null) Destroy(s.gameObject);
        gwLoops.Clear();
        gwLoopPitch.Clear();
        if (gwVoiced != null) foreach (var v in gwVoiced) GwSaidEnd(v);
        gwParts.Clear();
        gwTrails.Clear();
        gwManIds.Clear();
        gwHeld.Clear();
        gwLooked.Clear();
        kcEnt = -1;
        gw?.Call("__gmod_kc_drop");
    }
}
