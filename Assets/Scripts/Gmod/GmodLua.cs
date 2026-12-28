// Garry's Mod addons' Lua in the sandbox: one MoonSharp Lua (Assets/Plugins/MoonSharp, with Garry's Mod's own
// syntax: != ! && || // /* */ continue), Garry's Mod's library over it (Resources/Gmod/gmod.lua.txt), and the
// addons' files as Garry's Mod sees them: every addon's lua/, sound/, materials/ as one tree, case not mattering.
//
// Plain C# (nothing of Unity) so it runs the same on the phone and in a test. The game's side of it (bullets,
// sounds, explosions, entities, the hero's keys) is functions it hands in by name (Def): GmodWeapons.cs.
//
// Interpreted (no JIT on iOS): a weapon's Lua is small; what it does per frame is a few calls.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;

public sealed class GmodLua
{
    public readonly Script Lua;
    public readonly Table H; // __h: the sandbox's functions the library calls
    public Action<string> Log = s => { };
    public int Errors;

    // every addon's files: "lua/weapons/x/shared.lua" -> its full path (the first addon that has it wins)
    readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.Ordinal);
    // folders under each prefix ("lua/weapons/") -> their names
    readonly Dictionary<string, SortedSet<string>> dirs = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    public readonly List<string> Roots = new List<string>();

    public double Now, Real, Dt;
    public int Frame;

    static bool platformSet;

    public GmodLua()
    {
        if (!platformSet)
        {
            // no files, no environment: the phone's sandbox
            Script.GlobalOptions.Platform = new MoonSharp.Interpreter.Platforms.LimitedPlatformAccessor();
            platformSet = true;
        }
        Lua = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods | (Environment.GetEnvironmentVariable("GMODTRACE") != null ? CoreModules.Debug : CoreModules.None));
        Lua.Options.DebugPrint = s => Log(s);
        H = new Table(Lua);
        Lua.Globals["__h"] = H;
        Def("log", a => { Log(a.Count > 0 ? a[0].CastToString() ?? "" : ""); return DynValue.Nil; });
        Def("curtime", a => DynValue.NewNumber(Now));
        Def("realtime", a => DynValue.NewNumber(Real));
        Def("frametime", a => DynValue.NewNumber(Dt));
        Def("frame", a => DynValue.NewNumber(Frame));
        Def("file_exists", a => DynValue.NewBoolean(Find(a[0].CastToString(), Where(a)) != null || IsDir(a[0].CastToString(), Where(a))));
        Def("file_isdir", a => DynValue.NewBoolean(IsDir(a[0].CastToString(), Where(a))));
        Def("file_read", a =>
        {
            string p = Find(a[0].CastToString(), Where(a));
            if (p == null) return DynValue.Nil;
            try { return DynValue.NewString(File.ReadAllText(p)); } catch (Exception) { return DynValue.Nil; }
        });
        Def("fn_where", a => DynValue.NewString(a.Count > 0 && a[0].Type == DataType.Function ? a[0].Function.DefinedAt() : ""));
        Def("file_find", a =>
        {
            FindAll(a[0].CastToString(), Where(a), out var fs, out var ds);
            return DynValue.NewTuple(Strings(fs), Strings(ds));
        });
        // a function of ours the library asks for that isn't there: does nothing, said once
        var missing = new HashSet<string>();
        var mt = new Table(Lua);
        mt["__index"] = DynValue.NewCallback((ctx, args) =>
        {
            string k = args.Count > 1 ? args[1].CastToString() : "?";
            if (missing.Add(k)) Log("[gmod] the sandbox has no " + k + " yet");
            return DynValue.NewCallback((c2, a2) => DynValue.Nil, k);
        });
        H.MetaTable = mt;
        GmodMath.Install(Lua); // (Vector, Angle, VMatrix: before the library, which Run runs once the sandbox's functions are in)
    }

    DynValue Strings(List<string> list)
    {
        var t = new Table(Lua);
        for (int i = 0; i < list.Count; i++) t[i + 1] = list[i];
        return DynValue.NewTable(t);
    }

    static string Where(CallbackArguments a) => a.Count > 1 && a[1].Type == DataType.String ? a[1].String : "GAME";

    /// A function the library calls as __h.name(...): its arguments as they came, a value or a tuple back.
    public void Def(string name, Func<CallbackArguments, DynValue> f)
    {
        H[name] = DynValue.NewCallback((ctx, args) => f(args), name);
    }

    public void Run(string code, string name)
    {
        try { Lua.DoString(code, null, name); }
        catch (InterpreterException e) { Errors++; Log("[" + name + "] " + (e.DecoratedMessage ?? e.Message)); }
        catch (Exception e) { Errors++; Log("[" + name + "] " + e.GetType().Name + ": " + e.Message); } // (one file's failure isn't the rest's)
    }

    /// A function of the library's (a global) called; null when it isn't there or failed (the log says why).
    public DynValue Call(string fn, params object[] args)
    {
        var f = Lua.Globals.Get(fn);
        if (f.Type != DataType.Function) return null;
        try { return Lua.Call(f, args); }
        catch (InterpreterException e) { Errors++; Log("[" + fn + "] " + (e.DecoratedMessage ?? e.Message)); return null; }
        catch (Exception e) { Errors++; Log("[" + fn + "] " + e.Message + " " + (Environment.GetEnvironmentVariable("GMODTRACE") != null ? e.StackTrace : e.StackTrace?.Split('\n').FirstOrDefault())); return null; }
    }

    // ---------------------------------------------------------------------------------------------- the files
    /// An addon's folder (with its lua/, sound/, ...: unpacked from a .gma, or as it came): its files added (an
    /// earlier addon's file of the same path stays).
    public void AddRoot(string root)
    {
        if (!Directory.Exists(root) || Roots.Contains(root)) return;
        Roots.Add(root);
        int cut = root.TrimEnd('/', '\\').Length + 1;
        foreach (string top in new[] { "lua", "sound", "materials", "particles", "resource", "scripts", "data_static" })
        {
            string d = FindDir(root, top);
            if (d == null) continue;
            try
            {
                foreach (string f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(cut).Replace('\\', '/').ToLowerInvariant();
                    if (!files.ContainsKey(rel)) files[rel] = f;
                    // its folders, each in its parent's list
                    string p = rel;
                    while (true)
                    {
                        int s = p.LastIndexOf('/');
                        if (s <= 0) break;
                        string parent = p.Substring(0, s);
                        int s2 = parent.LastIndexOf('/');
                        string up = s2 < 0 ? "" : parent.Substring(0, s2 + 1);
                        string name = parent.Substring(s2 + 1);
                        if (!dirs.TryGetValue(up, out var set)) dirs[up] = set = new SortedSet<string>(StringComparer.Ordinal);
                        if (!set.Add(name)) break;
                        p = parent;
                    }
                }
            }
            catch (Exception e) { Log("[addon " + root + "] " + e.Message); }
        }
    }

    // a folder by name, its case whatever it is ("Lua", "lua")
    static string FindDir(string root, string name)
    {
        string d = Path.Combine(root, name);
        if (Directory.Exists(d)) return d;
        try { return Directory.EnumerateDirectories(root).FirstOrDefault(x => string.Equals(Path.GetFileName(x), name, StringComparison.OrdinalIgnoreCase)); }
        catch (Exception) { return null; }
    }

    static string Prefix(string where) => where == "LUA" || where == "lsv" || where == "lcl" ? "lua/" : "";

    string Norm(string path, string where)
    {
        string p = (path ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        while (p.Contains("//")) p = p.Replace("//", "/");
        return Prefix(where) + p;
    }

    /// A file's full path (Garry's Mod's path, "LUA" under lua/, else from the addon's top), or null.
    public string Find(string path, string where = "GAME")
    {
        files.TryGetValue(Norm(path, where), out string f);
        return f;
    }

    /// The addon's folder a file is from, or null.
    public string RootOf(string path)
    {
        string f = Find(path);
        if (f != null) foreach (string r in Roots) if (f.StartsWith(r, StringComparison.Ordinal)) return r;
        return null;
    }

    bool IsDir(string path, string where)
    {
        string p = Norm(path, where).TrimEnd('/');
        int s = p.LastIndexOf('/');
        string up = s < 0 ? "" : p.Substring(0, s + 1);
        return dirs.TryGetValue(up, out var set) && set.Contains(p.Substring(s + 1));
    }

    /// file.Find: "weapons/*" -> its files and folders (a * in the name part only)
    public void FindAll(string pattern, string where, out List<string> outFiles, out List<string> outDirs)
    {
        outFiles = new List<string>();
        outDirs = new List<string>();
        string p = Norm(pattern, where);
        int s = p.LastIndexOf('/');
        string dir = s < 0 ? "" : p.Substring(0, s + 1);
        string name = p.Substring(s + 1);
        string rx = "^" + System.Text.RegularExpressions.Regex.Escape(name).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        var re = new System.Text.RegularExpressions.Regex(rx);
        foreach (var kv in files)
        {
            if (!kv.Key.StartsWith(dir, StringComparison.Ordinal)) continue;
            string rest = kv.Key.Substring(dir.Length);
            if (rest.Contains('/')) continue;
            if (re.IsMatch(rest)) outFiles.Add(rest);
        }
        if (dirs.TryGetValue(dir, out var set))
            foreach (string d in set) if (re.IsMatch(d)) outDirs.Add(d);
        outFiles.Sort(StringComparer.Ordinal);
    }

    public int FileCount => files.Count;

    // ---------------------------------------------------------------------------------------------- loading
    public sealed class Weapon
    {
        public string Class, Name, Category, HoldType, WorldModel, ViewModel, Muzzle, Base;
        public float Damage, Rpm;
        public int Clip, Shots;
        public bool Auto;
    }

    public readonly List<Weapon> Weapons = new List<Weapon>();

    /// Every added addon's Lua run (autorun, then entities, effects, weapons) and the weapons listed.
    public void LoadAll()
    {
        Call("__gmod_load_autorun");
        Call("__gmod_load_classes");
        Weapons.Clear();
        var list = Call("__gmod_weapon_list");
        if (list == null || list.Type != DataType.String) return;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in list.String.Split('\n'))
        {
            var c = line.Split('\t');
            if (c.Length < 12) continue;
            float.TryParse(c[7], System.Globalization.NumberStyles.Float, inv, out float dmg);
            float.TryParse(c[8], System.Globalization.NumberStyles.Float, inv, out float rpm);
            int.TryParse(c[9], out int clip);
            int.TryParse(c[10], out int shots);
            Weapons.Add(new Weapon
            {
                Class = c[0], Name = c[1], Category = c[2], HoldType = c[3].ToLowerInvariant(), WorldModel = c[4], ViewModel = c[5], Muzzle = c[6],
                Damage = dmg, Rpm = rpm, Clip = clip, Shots = Math.Max(1, shots), Auto = c[11] == "1", Base = c.Length > 12 ? c[12] : "",
            });
        }
    }
}
