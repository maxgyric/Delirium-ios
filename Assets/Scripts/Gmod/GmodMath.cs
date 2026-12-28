// Garry's Mod's Vector, Angle and VMatrix as the Lua sees them, in C#: addons work on thousands of them a frame (every
// beam's point, every vertex), and as Lua tables each sum was a metamethod run by the interpreter and a table made.
// Their metatables are real Lua tables (FindMetaTable("Vector")): an addon can add functions of its own to them.
//
// Source's space: x forward, y left, z up; an Angle is pitch, yaw, roll in degrees. Plain C# (nothing of Unity).
using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

public sealed class GVec
{
    public double X, Y, Z;
    public GVec(double x, double y, double z) { X = x; Y = y; Z = z; }
    public double Len => Math.Sqrt(X * X + Y * Y + Z * Z);
    public double Dot(GVec b) => X * b.X + Y * b.Y + Z * b.Z;
    public GVec Norm() { double l = Len; return l < 1e-9 ? new GVec(0, 0, 0) : new GVec(X / l, Y / l, Z / l); }
    public GVec Cross(GVec b) => new GVec(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
}

public sealed class GAng { public double P, Y, R; public GAng(double p, double y, double r) { P = p; Y = y; R = r; } }

/// Rows of four; its columns are forward, left, up and where it is
public sealed class GMat
{
    public readonly double[] M;
    public GMat() { M = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }; }
    public GMat(double[] m) { M = m; }
}

public static class GmodMath
{
    sealed class Kind : IUserDataDescriptor, IGmodType
    {
        public string Name { get; set; }
        public Type Type { get; set; }
        public Table Meta { get; set; }
        public Func<object, string, DynValue> Get;
        public Func<object, int, DynValue> GetAt;
        public Func<object, string, double, bool> Set;
        public Func<object, int, double, bool> SetAt;
        public Func<object, string> Text;

        public DynValue Index(Script script, object obj, DynValue index, bool direct)
        {
            index = index.ToScalar();
            if (index.Type == DataType.String)
            {
                var v = Get?.Invoke(obj, index.String);
                if (v != null) return v;
            }
            else if (index.Type == DataType.Number && GetAt != null) return GetAt(obj, (int)index.Number) ?? DynValue.Nil;
            return Meta.RawGet(index) ?? DynValue.Nil;
        }
        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool direct)
        {
            index = index.ToScalar();
            double n;
            if (value.Type == DataType.Number) n = value.Number;
            else
            {
                double? c = value.CastToNumber();
                if (c == null) throw new ScriptRuntimeException("bad argument #3 to '__newindex' (number expected, got " + value.Type.ToLuaTypeString() + ")");
                n = c.Value;
            }
            if (index.Type == DataType.String && Set != null && Set(obj, index.String, n)) return true;
            if (index.Type == DataType.Number && SetAt != null && SetAt(obj, (int)index.Number, n)) return true;
            return true; // (a field it hasn't: Garry's Mod's ignores it)
        }
        public string AsString(object obj) => Text(obj);
        public DynValue MetaIndex(Script script, object obj, string metaname) => Meta.RawGet(metaname);
        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    static Kind vec, ang, mat; // (one Lua at a time)

    public static DynValue V(double x, double y, double z) => UserData.Create(new GVec(x, y, z), vec);
    public static DynValue V(GVec v) => UserData.Create(v, vec);
    public static DynValue A(double p, double y, double r) => UserData.Create(new GAng(p, y, r), ang);
    public static DynValue A(GAng a) => UserData.Create(a, ang);
    public static DynValue M(GMat m) => UserData.Create(m, mat);
    static DynValue N(double d) => DynValue.NewNumber(d);
    static DynValue B(bool b) => b ? DynValue.True : DynValue.False;

    /// The Vector an argument is (null: it isn't one)
    public static GVec Vec(DynValue v) => v.Type == DataType.UserData ? v.UserData.Object as GVec : null;
    public static GAng Ang(DynValue v) => v.Type == DataType.UserData ? v.UserData.Object as GAng : null;
    public static GMat Mat(DynValue v) => v.Type == DataType.UserData ? v.UserData.Object as GMat : null;
    static GVec Need(CallbackArguments a, int i, string fn)
    {
        var v = Vec(a[i]);
        if (v == null) throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + fn + "' (Vector expected, got " + (a[i].Type == DataType.Void ? "no value" : a[i].Type.ToLuaTypeString()) + ")");
        return v;
    }
    static GAng NeedA(CallbackArguments a, int i, string fn)
    {
        var v = Ang(a[i]);
        if (v == null) throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + fn + "' (Angle expected, got " + (a[i].Type == DataType.Void ? "no value" : a[i].Type.ToLuaTypeString()) + ")");
        return v;
    }
    static GMat NeedM(CallbackArguments a, int i, string fn)
    {
        var v = Mat(a[i]);
        if (v == null) throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + fn + "' (VMatrix expected)");
        return v;
    }
    static double Num(DynValue v, double d = 0) => v.Type == DataType.Number ? v.Number : v.CastToNumber() ?? d;

    const double Rad = Math.PI / 180.0, Deg = 180.0 / Math.PI;

    public static void Axes(GAng a, out GVec f, out GVec r, out GVec u)
    {
        double sp = Math.Sin(a.P * Rad), cp = Math.Cos(a.P * Rad), sy = Math.Sin(a.Y * Rad), cy = Math.Cos(a.Y * Rad), sr = Math.Sin(a.R * Rad), cr = Math.Cos(a.R * Rad);
        f = new GVec(cp * cy, cp * sy, -sp);
        r = new GVec(-sr * sp * cy + cr * sy, -sr * sp * sy - cr * cy, -sr * cp);
        u = new GVec(cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp);
    }
    /// Vector:Angle(): pitch and yaw 0-360, as Garry's Mod's
    public static GAng AngleOf(GVec v)
    {
        if (v.X == 0 && v.Y == 0) return new GAng(v.Z > 0 ? 270 : 90, 0, 0);
        double yaw = Math.Atan2(v.Y, v.X) * Deg;
        if (yaw < 0) yaw += 360;
        double pitch = Math.Atan2(-v.Z, Math.Sqrt(v.X * v.X + v.Y * v.Y)) * Deg;
        if (pitch < 0) pitch += 360;
        return new GAng(pitch, yaw, 0);
    }
    /// A forward and an up as an angle (MatrixAngles)
    public static GAng FromAxes(GVec f, GVec u)
    {
        f = f.Norm();
        double xy = Math.Sqrt(f.X * f.X + f.Y * f.Y);
        GVec left = u.Cross(f).Norm();
        double pitch = Math.Atan2(-f.Z, xy) * Deg;
        if (xy > 0.001) return new GAng(pitch, Math.Atan2(f.Y, f.X) * Deg, Math.Atan2(left.Z, f.X * left.Y - f.Y * left.X) * Deg);
        return new GAng(pitch, Math.Atan2(-left.X, left.Y) * Deg, 0);
    }
    static GVec Turn(GVec v, GVec k, double deg)
    {
        double c = Math.Cos(deg * Rad), s = Math.Sin(deg * Rad), d = v.Dot(k) * (1 - c);
        GVec x = k.Cross(v);
        return new GVec(v.X * c + x.X * s + k.X * d, v.Y * c + x.Y * s + k.Y * d, v.Z * c + x.Z * s + k.Z * d);
    }
    static double Wrap(double a) { a = (a + 180) % 360; if (a < 0) a += 360; return a - 180; }

    static double[] Mul(double[] a, double[] b)
    {
        var r = new double[16];
        for (int i = 0; i < 16; i += 4)
            for (int j = 0; j < 4; j++) r[i + j] = a[i] * b[j] + a[i + 1] * b[4 + j] + a[i + 2] * b[8 + j] + a[i + 3] * b[12 + j];
        return r;
    }
    static double[] RotM(GAng a)
    {
        Axes(a, out var f, out var r, out var u);
        return new[] { f.X, -r.X, u.X, 0, f.Y, -r.Y, u.Y, 0, f.Z, -r.Z, u.Z, 0, 0, 0, 0, 1 };
    }
    static GVec Col(GMat m, int c) => new GVec(m.M[c], m.M[4 + c], m.M[8 + c]);
    static GVec Scale(GMat m) => new GVec(Col(m, 0).Len, Col(m, 1).Len, Col(m, 2).Len);
    static void Put(GMat m, int c, GVec v, double k = 1) { m.M[c] = v.X * k; m.M[4 + c] = v.Y * k; m.M[8 + c] = v.Z * k; }
    static double[] Inverse(double[] m)
    {
        // an affine one's: its 3x3 turned back, its place with it
        double a = m[0], b = m[1], c = m[2], d = m[4], e = m[5], f = m[6], g = m[8], h = m[9], i = m[10];
        double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-18) return null;
        double k = 1 / det;
        var r = new double[16];
        r[0] = (e * i - f * h) * k; r[1] = (c * h - b * i) * k; r[2] = (b * f - c * e) * k;
        r[4] = (f * g - d * i) * k; r[5] = (a * i - c * g) * k; r[6] = (c * d - a * f) * k;
        r[8] = (d * h - e * g) * k; r[9] = (b * g - a * h) * k; r[10] = (a * e - b * d) * k;
        for (int q = 0; q < 12; q += 4) r[q + 3] = -(r[q] * m[3] + r[q + 1] * m[7] + r[q + 2] * m[11]);
        r[15] = 1;
        return r;
    }

    static readonly char[] kBlank = { ' ', '\t', '\n', ',' };
    static bool Three(string s, out double x, out double y, out double z)
    {
        x = y = z = 0;
        var p = (s ?? "").Trim('[', ']', ' ').Split(kBlank, StringSplitOptions.RemoveEmptyEntries);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return p.Length >= 3 && double.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out x) && double.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out y)
            && double.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out z);
    }
    static string F(double a, double b, double c) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.000000} {1:0.000000} {2:0.000000}", a, b, c);

    /// Vector, Angle, Matrix and what goes with them made globals of `lua`
    public static void Install(Script lua)
    {
        var g = lua.Globals;
        Table vm = new Table(lua), am = new Table(lua), mm = new Table(lua);
        vm["__name"] = "Vector"; am["__name"] = "Angle"; mm["__name"] = "VMatrix";
        vm["MetaName"] = "Vector"; am["MetaName"] = "Angle"; mm["MetaName"] = "VMatrix";
        vec = new Kind
        {
            Name = "Vector", Type = typeof(GVec), Meta = vm,
            Get = (o, k) => { if (k.Length != 1) return null; var v = (GVec)o; char c = k[0]; return c == 'x' ? N(v.X) : c == 'y' ? N(v.Y) : c == 'z' ? N(v.Z) : null; },
            GetAt = (o, i) => { var v = (GVec)o; return i == 1 ? N(v.X) : i == 2 ? N(v.Y) : i == 3 ? N(v.Z) : null; },
            Set = (o, k, n) => { var v = (GVec)o; if (k == "x") v.X = n; else if (k == "y") v.Y = n; else if (k == "z") v.Z = n; else return false; return true; },
            SetAt = (o, i, n) => { var v = (GVec)o; if (i == 1) v.X = n; else if (i == 2) v.Y = n; else if (i == 3) v.Z = n; else return false; return true; },
            Text = o => { var v = (GVec)o; return F(v.X, v.Y, v.Z); },
        };
        ang = new Kind
        {
            Name = "Angle", Type = typeof(GAng), Meta = am,
            Get = (o, k) => { var a = (GAng)o; switch (k) { case "p": case "pitch": case "x": return N(a.P); case "y": case "yaw": return N(a.Y); case "r": case "roll": case "z": return N(a.R); } return null; },
            GetAt = (o, i) => { var a = (GAng)o; return i == 1 ? N(a.P) : i == 2 ? N(a.Y) : i == 3 ? N(a.R) : null; },
            Set = (o, k, n) => { var a = (GAng)o; switch (k) { case "p": case "pitch": case "x": a.P = n; return true; case "y": case "yaw": a.Y = n; return true; case "r": case "roll": case "z": a.R = n; return true; } return false; },
            SetAt = (o, i, n) => { var a = (GAng)o; if (i == 1) a.P = n; else if (i == 2) a.Y = n; else if (i == 3) a.R = n; else return false; return true; },
            Text = o => { var a = (GAng)o; return F(a.P, a.Y, a.R); },
        };
        mat = new Kind { Name = "VMatrix", Type = typeof(GMat), Meta = mm, Text = o => { var s = new System.Text.StringBuilder(); var m = ((GMat)o).M; for (int i = 0; i < 16; i++) s.Append(m[i].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(i % 4 == 3 ? "\n" : "\t"); return s.ToString(); } };
        void DV(string n, Func<CallbackArguments, DynValue> f) => vm[n] = DynValue.NewCallback((c, a) => f(a), n);
        void DA(string n, Func<CallbackArguments, DynValue> f) => am[n] = DynValue.NewCallback((c, a) => f(a), n);
        void DM(string n, Func<CallbackArguments, DynValue> f) => mm[n] = DynValue.NewCallback((c, a) => f(a), n);
        void G(string n, Func<CallbackArguments, DynValue> f) => g[n] = DynValue.NewCallback((c, a) => f(a), n);
        DynValue Nil = DynValue.Nil;

        G("Vector", a =>
        {
            var a0 = a[0];
            if (a0.Type == DataType.Number) return V(a0.Number, Num(a[1]), Num(a[2]));
            var v = Vec(a0);
            if (v != null) return V(v.X, v.Y, v.Z);
            if (a0.Type == DataType.String && Three(a0.String, out double x, out double y, out double z)) return V(x, y, z);
            return V(Num(a0), Num(a[1]), Num(a[2]));
        });
        G("Angle", a =>
        {
            var v = Ang(a[0]);
            if (v != null) return A(v.P, v.Y, v.R);
            if (a[0].Type == DataType.String && Three(a[0].String, out double x, out double y, out double z)) return A(x, y, z);
            return A(Num(a[0]), Num(a[1]), Num(a[2]));
        });
        G("isvector", a => B(Vec(a[0]) != null));
        G("isangle", a => B(Ang(a[0]) != null));
        G("ismatrix", a => B(Mat(a[0]) != null));

        // ---------------------------------------------------------------- Vector
        DV("__add", a => { var p = Need(a, 0, "__add"); var q = Need(a, 1, "__add"); return V(p.X + q.X, p.Y + q.Y, p.Z + q.Z); });
        DV("__sub", a => { var p = Need(a, 0, "__sub"); var q = Need(a, 1, "__sub"); return V(p.X - q.X, p.Y - q.Y, p.Z - q.Z); });
        DV("__unm", a => { var p = Need(a, 0, "__unm"); return V(-p.X, -p.Y, -p.Z); });
        DV("__mul", a =>
        {
            GVec p = Vec(a[0]), q = Vec(a[1]);
            if (p != null && q != null) return V(p.X * q.X, p.Y * q.Y, p.Z * q.Z);
            if (q != null && Mat(a[0]) != null) return Apply(Mat(a[0]), q);
            var w = p ?? q;
            if (w == null) throw new ScriptRuntimeException("Tried to multiply a vector by a non-number");
            double? k = (p != null ? a[1] : a[0]).CastToNumber();
            if (k == null) throw new ScriptRuntimeException("Tried to multiply a vector by a " + (p != null ? a[1] : a[0]).Type.ToLuaTypeString());
            return V(w.X * k.Value, w.Y * k.Value, w.Z * k.Value);
        });
        DV("__div", a =>
        {
            var p = Need(a, 0, "__div");
            var q = Vec(a[1]);
            if (q != null) return V(p.X / q.X, p.Y / q.Y, p.Z / q.Z);
            double k = Num(a[1], 1);
            return V(p.X / k, p.Y / k, p.Z / k);
        });
        DV("__eq", a => { GVec p = Vec(a[0]), q = Vec(a[1]); return B(p != null && q != null && p.X == q.X && p.Y == q.Y && p.Z == q.Z); });
        DV("__tostring", a => DynValue.NewString(vec.Text(Need(a, 0, "tostring"))));
        DV("__concat", a => DynValue.NewString(a[0].ToPrintString() + a[1].ToPrintString()));
        DV("Length", a => N(Need(a, 0, "Length").Len));
        DV("LengthSqr", a => { var p = Need(a, 0, "LengthSqr"); return N(p.Dot(p)); });
        DV("Length2D", a => { var p = Need(a, 0, "Length2D"); return N(Math.Sqrt(p.X * p.X + p.Y * p.Y)); });
        DV("Length2DSqr", a => { var p = Need(a, 0, "Length2DSqr"); return N(p.X * p.X + p.Y * p.Y); });
        DV("GetNormalized", a => V(Need(a, 0, "GetNormalized").Norm()));
        vm["GetNormal"] = vm.Get("GetNormalized");
        DV("Normalize", a => { var p = Need(a, 0, "Normalize"); double l = p.Len; if (l > 1e-9) { p.X /= l; p.Y /= l; p.Z /= l; } return N(l); });
        DV("Dot", a => N(Need(a, 0, "Dot").Dot(Need(a, 1, "Dot"))));
        vm["DotProduct"] = vm.Get("Dot");
        DV("Cross", a => V(Need(a, 0, "Cross").Cross(Need(a, 1, "Cross"))));
        DV("Distance", a => { var p = Need(a, 0, "Distance"); var q = Need(a, 1, "Distance"); return N(new GVec(p.X - q.X, p.Y - q.Y, p.Z - q.Z).Len); });
        DV("DistToSqr", a => { var p = Need(a, 0, "DistToSqr"); var q = Need(a, 1, "DistToSqr"); double x = p.X - q.X, y = p.Y - q.Y, z = p.Z - q.Z; return N(x * x + y * y + z * z); });
        DV("Distance2D", a => { var p = Need(a, 0, "Distance2D"); var q = Need(a, 1, "Distance2D"); return N(Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y))); });
        DV("Distance2DSqr", a => { var p = Need(a, 0, "Distance2DSqr"); var q = Need(a, 1, "Distance2DSqr"); return N((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y)); });
        DV("Add", a => { var p = Need(a, 0, "Add"); var q = Need(a, 1, "Add"); p.X += q.X; p.Y += q.Y; p.Z += q.Z; return Nil; });
        DV("Sub", a => { var p = Need(a, 0, "Sub"); var q = Need(a, 1, "Sub"); p.X -= q.X; p.Y -= q.Y; p.Z -= q.Z; return Nil; });
        DV("Mul", a =>
        {
            var p = Need(a, 0, "Mul"); var q = Vec(a[1]); var m = Mat(a[1]);
            if (q != null) { p.X *= q.X; p.Y *= q.Y; p.Z *= q.Z; }
            else if (m != null) { var r = Vec(Apply(m, p)); p.X = r.X; p.Y = r.Y; p.Z = r.Z; }
            else { double k = Num(a[1], 1); p.X *= k; p.Y *= k; p.Z *= k; }
            return Nil;
        });
        DV("Div", a => { var p = Need(a, 0, "Div"); var q = Vec(a[1]); if (q != null) { p.X /= q.X; p.Y /= q.Y; p.Z /= q.Z; } else { double k = Num(a[1], 1); p.X /= k; p.Y /= k; p.Z /= k; } return Nil; });
        DV("Set", a => { var p = Need(a, 0, "Set"); var q = Need(a, 1, "Set"); p.X = q.X; p.Y = q.Y; p.Z = q.Z; return Nil; });
        DV("SetUnpacked", a => { var p = Need(a, 0, "SetUnpacked"); p.X = Num(a[1]); p.Y = Num(a[2]); p.Z = Num(a[3]); return Nil; });
        DV("Unpack", a => { var p = Need(a, 0, "Unpack"); return DynValue.NewTuple(N(p.X), N(p.Y), N(p.Z)); });
        DV("Zero", a => { var p = Need(a, 0, "Zero"); p.X = p.Y = p.Z = 0; return Nil; });
        DV("IsZero", a => { var p = Need(a, 0, "IsZero"); return B(p.X == 0 && p.Y == 0 && p.Z == 0); });
        DV("Negate", a => { var p = Need(a, 0, "Negate"); p.X = -p.X; p.Y = -p.Y; p.Z = -p.Z; return Nil; });
        DV("GetNegated", a => { var p = Need(a, 0, "GetNegated"); return V(-p.X, -p.Y, -p.Z); });
        DV("Random", a => { var p = Need(a, 0, "Random"); double lo = Num(a[1], -1), hi = Num(a[2], 1); p.X = lo + rng.NextDouble() * (hi - lo); p.Y = lo + rng.NextDouble() * (hi - lo); p.Z = lo + rng.NextDouble() * (hi - lo); return Nil; });
        DV("IsEqualTol", a => { var p = Need(a, 0, "IsEqualTol"); var q = Need(a, 1, "IsEqualTol"); double t = Num(a[2]); return B(Math.Abs(p.X - q.X) <= t && Math.Abs(p.Y - q.Y) <= t && Math.Abs(p.Z - q.Z) <= t); });
        DV("ToTable", a => { var p = Need(a, 0, "ToTable"); return DynValue.NewTable(lua, N(p.X), N(p.Y), N(p.Z)); });
        DV("ToColor", a => { var p = Need(a, 0, "ToColor"); return lua.Call(g.Get("Color"), N(p.X * 255), N(p.Y * 255), N(p.Z * 255)); });
        DV("Angle", a => A(AngleOf(Need(a, 0, "Angle"))));
        DV("AngleEx", a => A(FromAxes(Need(a, 0, "AngleEx"), Vec(a[1]) ?? new GVec(0, 0, 1))));
        DV("Rotate", a =>
        {
            var p = Need(a, 0, "Rotate");
            Axes(NeedA(a, 1, "Rotate"), out var f, out var r, out var u);
            double x = p.X, y = p.Y, z = p.Z;
            p.X = f.X * x - r.X * y + u.X * z; p.Y = f.Y * x - r.Y * y + u.Y * z; p.Z = f.Z * x - r.Z * y + u.Z * z;
            return Nil;
        });
        DV("WithinAABox", a => { var p = Need(a, 0, "WithinAABox"); var q = Need(a, 1, "WithinAABox"); var r = Need(a, 2, "WithinAABox");
            return B(p.X >= Math.Min(q.X, r.X) && p.X <= Math.Max(q.X, r.X) && p.Y >= Math.Min(q.Y, r.Y) && p.Y <= Math.Max(q.Y, r.Y) && p.Z >= Math.Min(q.Z, r.Z) && p.Z <= Math.Max(q.Z, r.Z)); });
        G("VectorRand", a => { double lo = Num(a[0], -1), hi = Num(a[1], 1); if (a[0].IsNil()) { lo = -1; hi = 1; } return V(lo + rng.NextDouble() * (hi - lo), lo + rng.NextDouble() * (hi - lo), lo + rng.NextDouble() * (hi - lo)); });
        G("LerpVector", a => { double t = Num(a[0]); var p = Need(a, 1, "LerpVector"); var q = Need(a, 2, "LerpVector"); return V(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Z + (q.Z - p.Z) * t); });
        G("OrderVectors", a => { var p = Need(a, 0, "OrderVectors"); var q = Need(a, 1, "OrderVectors"); double t;
            if (p.X > q.X) { t = p.X; p.X = q.X; q.X = t; } if (p.Y > q.Y) { t = p.Y; p.Y = q.Y; q.Y = t; } if (p.Z > q.Z) { t = p.Z; p.Z = q.Z; q.Z = t; } return Nil; });
        g["vector_origin"] = V(0, 0, 0); g["vector_up"] = V(0, 0, 1); g["vector_forward"] = V(1, 0, 0); g["vector_right"] = V(0, -1, 0); g["vector_down"] = V(0, 0, -1);

        // ---------------------------------------------------------------- Angle
        DA("__add", a => { var p = NeedA(a, 0, "__add"); var q = NeedA(a, 1, "__add"); return A(p.P + q.P, p.Y + q.Y, p.R + q.R); });
        DA("__sub", a => { var p = NeedA(a, 0, "__sub"); var q = NeedA(a, 1, "__sub"); return A(p.P - q.P, p.Y - q.Y, p.R - q.R); });
        DA("__unm", a => { var p = NeedA(a, 0, "__unm"); return A(-p.P, -p.Y, -p.R); });
        DA("__mul", a => { var p = Ang(a[0]) ?? NeedA(a, 1, "__mul"); double k = Num(Ang(a[0]) != null ? a[1] : a[0], 1); return A(p.P * k, p.Y * k, p.R * k); });
        DA("__div", a => { var p = NeedA(a, 0, "__div"); double k = Num(a[1], 1); return A(p.P / k, p.Y / k, p.R / k); });
        DA("__eq", a => { GAng p = Ang(a[0]), q = Ang(a[1]); return B(p != null && q != null && p.P == q.P && p.Y == q.Y && p.R == q.R); });
        DA("__tostring", a => DynValue.NewString(ang.Text(NeedA(a, 0, "tostring"))));
        DA("__concat", a => DynValue.NewString(a[0].ToPrintString() + a[1].ToPrintString()));
        DA("Forward", a => { Axes(NeedA(a, 0, "Forward"), out var f, out _, out _); return V(f); });
        DA("Right", a => { Axes(NeedA(a, 0, "Right"), out _, out var r, out _); return V(r); });
        DA("Up", a => { Axes(NeedA(a, 0, "Up"), out _, out _, out var u); return V(u); });
        DA("Normalize", a => { var p = NeedA(a, 0, "Normalize"); p.P = Wrap(p.P); p.Y = Wrap(p.Y); p.R = Wrap(p.R); return Nil; });
        DA("GetNormalized", a => { var p = NeedA(a, 0, "GetNormalized"); return A(Wrap(p.P), Wrap(p.Y), Wrap(p.R)); });
        DA("Set", a => { var p = NeedA(a, 0, "Set"); var q = NeedA(a, 1, "Set"); p.P = q.P; p.Y = q.Y; p.R = q.R; return Nil; });
        DA("Add", a => { var p = NeedA(a, 0, "Add"); var q = NeedA(a, 1, "Add"); p.P += q.P; p.Y += q.Y; p.R += q.R; return Nil; });
        DA("Sub", a => { var p = NeedA(a, 0, "Sub"); var q = NeedA(a, 1, "Sub"); p.P -= q.P; p.Y -= q.Y; p.R -= q.R; return Nil; });
        DA("Mul", a => { var p = NeedA(a, 0, "Mul"); double k = Num(a[1], 1); p.P *= k; p.Y *= k; p.R *= k; return Nil; });
        DA("Div", a => { var p = NeedA(a, 0, "Div"); double k = Num(a[1], 1); p.P /= k; p.Y /= k; p.R /= k; return Nil; });
        DA("Zero", a => { var p = NeedA(a, 0, "Zero"); p.P = p.Y = p.R = 0; return Nil; });
        DA("IsZero", a => { var p = NeedA(a, 0, "IsZero"); return B(p.P == 0 && p.Y == 0 && p.R == 0); });
        DA("Unpack", a => { var p = NeedA(a, 0, "Unpack"); return DynValue.NewTuple(N(p.P), N(p.Y), N(p.R)); });
        DA("SetUnpacked", a => { var p = NeedA(a, 0, "SetUnpacked"); p.P = Num(a[1]); p.Y = Num(a[2]); p.R = Num(a[3]); return Nil; });
        DA("ToTable", a => { var p = NeedA(a, 0, "ToTable"); return DynValue.NewTable(lua, N(p.P), N(p.Y), N(p.R)); });
        DA("Random", a => { var p = NeedA(a, 0, "Random"); double lo = Num(a[1], -90), hi = Num(a[2], 90); p.P = lo + rng.NextDouble() * (hi - lo); p.Y = lo + rng.NextDouble() * (hi - lo); p.R = lo + rng.NextDouble() * (hi - lo); return Nil; });
        DA("SnapTo", a => { var p = NeedA(a, 0, "SnapTo"); string k = a[1].CastToString(); double d = Num(a[2], 1); if (k == "p" || k == "pitch") p.P = Math.Round(p.P / d) * d; else if (k == "y" || k == "yaw") p.Y = Math.Round(p.Y / d) * d; else p.R = Math.Round(p.R / d) * d; return a[0]; });
        DA("IsEqualTol", a => { var p = NeedA(a, 0, "IsEqualTol"); var q = NeedA(a, 1, "IsEqualTol"); double t = Num(a[2]); return B(Math.Abs(p.P - q.P) <= t && Math.Abs(p.Y - q.Y) <= t && Math.Abs(p.R - q.R) <= t); });
        DA("RotateAroundAxis", a =>
        {
            var p = NeedA(a, 0, "RotateAroundAxis");
            var k = Need(a, 1, "RotateAroundAxis").Norm();
            double d = Num(a[2]);
            Axes(p, out var f, out _, out var u);
            var n = FromAxes(Turn(f, k, d), Turn(u, k, d));
            p.P = n.P; p.Y = n.Y; p.R = n.R;
            return Nil;
        });
        G("LerpAngle", a => { double t = Num(a[0]); var p = NeedA(a, 1, "LerpAngle"); var q = NeedA(a, 2, "LerpAngle"); return A(p.P + Wrap(q.P - p.P) * t, p.Y + Wrap(q.Y - p.Y) * t, p.R + Wrap(q.R - p.R) * t); });
        G("AngleRand", a => { if (a[0].Type == DataType.Number) { double lo = a[0].Number, hi = Num(a[1], 1); return A(lo + rng.NextDouble() * (hi - lo), lo + rng.NextDouble() * (hi - lo), lo + rng.NextDouble() * (hi - lo)); } return A(-90 + rng.NextDouble() * 180, -180 + rng.NextDouble() * 360, -180 + rng.NextDouble() * 360); });
        g["angle_zero"] = A(0, 0, 0);
        G("__angle_axes", a => { Axes(NeedA(a, 0, "axes"), out var f, out var r, out var u); return DynValue.NewTuple(V(f), V(r), V(u)); });
        G("__from_axes", a => A(FromAxes(Need(a, 0, "axes"), Need(a, 1, "axes"))));
        G("LocalToWorld", a =>
        {
            var lp = Need(a, 0, "LocalToWorld"); var la = NeedA(a, 1, "LocalToWorld"); var op = Need(a, 2, "LocalToWorld");
            Axes(NeedA(a, 3, "LocalToWorld"), out var f, out var r, out var u);
            GVec W(double x, double y, double z) => new GVec(f.X * x - r.X * y + u.X * z, f.Y * x - r.Y * y + u.Y * z, f.Z * x - r.Z * y + u.Z * z);
            var w = W(lp.X, lp.Y, lp.Z);
            Axes(la, out var af, out _, out var au);
            return DynValue.NewTuple(V(op.X + w.X, op.Y + w.Y, op.Z + w.Z), A(FromAxes(W(af.X, af.Y, af.Z), W(au.X, au.Y, au.Z))));
        });
        G("WorldToLocal", a =>
        {
            var p = Need(a, 0, "WorldToLocal"); var pa = NeedA(a, 1, "WorldToLocal"); var op = Need(a, 2, "WorldToLocal");
            Axes(NeedA(a, 3, "WorldToLocal"), out var f, out var r, out var u);
            GVec L(GVec d) => new GVec(d.Dot(f), -d.Dot(r), d.Dot(u));
            Axes(pa, out var af, out _, out var au);
            return DynValue.NewTuple(V(L(new GVec(p.X - op.X, p.Y - op.Y, p.Z - op.Z))), A(FromAxes(L(af), L(au))));
        });

        // ---------------------------------------------------------------- VMatrix
        G("Matrix", a =>
        {
            var m = Mat(a[0]);
            if (m != null) return M(new GMat((double[])m.M.Clone()));
            var n = new GMat();
            if (a[0].Type == DataType.Table)
                for (int i = 0; i < 4; i++)
                {
                    var row = a[0].Table.Get(i + 1);
                    if (row.Type == DataType.Table) for (int j = 0; j < 4; j++) n.M[i * 4 + j] = Num(row.Table.Get(j + 1));
                }
            return M(n);
        });
        DM("__mul", a =>
        {
            var p = NeedM(a, 0, "__mul");
            var v = Vec(a[1]);
            if (v != null) return Apply(p, v);
            return M(new GMat(Mul(p.M, NeedM(a, 1, "__mul").M)));
        });
        DM("__add", a => { var p = NeedM(a, 0, "__add"); var q = NeedM(a, 1, "__add"); var r = new double[16]; for (int i = 0; i < 16; i++) r[i] = p.M[i] + q.M[i]; return M(new GMat(r)); });
        DM("__sub", a => { var p = NeedM(a, 0, "__sub"); var q = NeedM(a, 1, "__sub"); var r = new double[16]; for (int i = 0; i < 16; i++) r[i] = p.M[i] - q.M[i]; return M(new GMat(r)); });
        DM("__eq", a => { GMat p = Mat(a[0]), q = Mat(a[1]); if (p == null || q == null) return DynValue.False; for (int i = 0; i < 16; i++) if (p.M[i] != q.M[i]) return DynValue.False; return DynValue.True; });
        DM("__tostring", a => DynValue.NewString(mat.Text(NeedM(a, 0, "tostring"))));
        DM("GetTranslation", a => V(Col(NeedM(a, 0, "GetTranslation"), 3)));
        DM("SetTranslation", a => { Put(NeedM(a, 0, "SetTranslation"), 3, Need(a, 1, "SetTranslation")); return Nil; });
        DM("Translate", a => { var m = NeedM(a, 0, "Translate"); var v = Need(a, 1, "Translate"); var w = Vec(Apply(m, v)); Put(m, 3, w); return Nil; });
        DM("GetScale", a => V(Scale(NeedM(a, 0, "GetScale"))));
        DM("SetScale", a => { var m = NeedM(a, 0, "SetScale"); var v = Need(a, 1, "SetScale"); Put(m, 0, Col(m, 0).Norm(), v.X); Put(m, 1, Col(m, 1).Norm(), v.Y); Put(m, 2, Col(m, 2).Norm(), v.Z); return Nil; });
        DM("Scale", a => { var m = NeedM(a, 0, "Scale"); var v = Need(a, 1, "Scale"); Put(m, 0, Col(m, 0), v.X); Put(m, 1, Col(m, 1), v.Y); Put(m, 2, Col(m, 2), v.Z); return Nil; });
        DM("ScaleTranslation", a => { var m = NeedM(a, 0, "ScaleTranslation"); Put(m, 3, Col(m, 3), Num(a[1], 1)); return Nil; });
        DM("GetForward", a => V(Col(NeedM(a, 0, "GetForward"), 0)));
        DM("GetRight", a => { var c = Col(NeedM(a, 0, "GetRight"), 1); return V(-c.X, -c.Y, -c.Z); });
        DM("GetUp", a => V(Col(NeedM(a, 0, "GetUp"), 2)));
        DM("SetForward", a => { Put(NeedM(a, 0, "SetForward"), 0, Need(a, 1, "SetForward")); return Nil; });
        DM("SetRight", a => { Put(NeedM(a, 0, "SetRight"), 1, Need(a, 1, "SetRight"), -1); return Nil; });
        DM("SetUp", a => { Put(NeedM(a, 0, "SetUp"), 2, Need(a, 1, "SetUp")); return Nil; });
        DM("GetAngles", a => { var m = NeedM(a, 0, "GetAngles"); return A(FromAxes(Col(m, 0), Col(m, 2))); });
        DM("SetAngles", a => { var m = NeedM(a, 0, "SetAngles"); var s = Scale(m); var r = RotM(NeedA(a, 1, "SetAngles")); for (int i = 0; i < 12; i += 4) { m.M[i] = r[i] * s.X; m.M[i + 1] = r[i + 1] * s.Y; m.M[i + 2] = r[i + 2] * s.Z; } return Nil; });
        DM("Rotate", a => { var m = NeedM(a, 0, "Rotate"); Array.Copy(Mul(m.M, RotM(NeedA(a, 1, "Rotate"))), m.M, 16); return Nil; });
        DM("Identity", a => { Array.Copy(new GMat().M, NeedM(a, 0, "Identity").M, 16); return Nil; });
        DM("IsIdentity", a => { var m = NeedM(a, 0, "IsIdentity"); for (int i = 0; i < 16; i++) if (m.M[i] != (i % 5 == 0 ? 1 : 0)) return DynValue.False; return DynValue.True; });
        DM("IsRotationMatrix", a => { var s = Scale(NeedM(a, 0, "IsRotationMatrix")); return B(Math.Abs(s.X - 1) < 0.01 && Math.Abs(s.Y - 1) < 0.01 && Math.Abs(s.Z - 1) < 0.01); });
        DM("Zero", a => { Array.Clear(NeedM(a, 0, "Zero").M, 0, 16); return Nil; });
        DM("IsZero", a => { foreach (double d in NeedM(a, 0, "IsZero").M) if (d != 0) return DynValue.False; return DynValue.True; });
        DM("Set", a => { Array.Copy(NeedM(a, 1, "Set").M, NeedM(a, 0, "Set").M, 16); return Nil; });
        DM("GetField", a => N(NeedM(a, 0, "GetField").M[Math.Max(0, Math.Min(15, ((int)Num(a[1], 1) - 1) * 4 + (int)Num(a[2], 1) - 1))]));
        DM("SetField", a => { NeedM(a, 0, "SetField").M[Math.Max(0, Math.Min(15, ((int)Num(a[1], 1) - 1) * 4 + (int)Num(a[2], 1) - 1))] = Num(a[3]); return Nil; });
        DM("ToTable", a => { var m = NeedM(a, 0, "ToTable").M; var t = new DynValue[4]; for (int i = 0; i < 4; i++) t[i] = DynValue.NewTable(lua, N(m[i * 4]), N(m[i * 4 + 1]), N(m[i * 4 + 2]), N(m[i * 4 + 3])); return DynValue.NewTable(lua, t); });
        DM("Unpack", a => { var m = NeedM(a, 0, "Unpack").M; var t = new DynValue[16]; for (int i = 0; i < 16; i++) t[i] = N(m[i]); return DynValue.NewTuple(t); });
        DM("SetUnpacked", a => { var m = NeedM(a, 0, "SetUnpacked").M; for (int i = 0; i < 16; i++) m[i] = Num(a[i + 1]); return Nil; });
        DM("Mul", a => { var m = NeedM(a, 0, "Mul"); Array.Copy(Mul(m.M, NeedM(a, 1, "Mul").M), m.M, 16); return Nil; });
        DM("Add", a => { var m = NeedM(a, 0, "Add").M; var q = NeedM(a, 1, "Add").M; for (int i = 0; i < 16; i++) m[i] += q[i]; return Nil; });
        DM("Sub", a => { var m = NeedM(a, 0, "Sub").M; var q = NeedM(a, 1, "Sub").M; for (int i = 0; i < 16; i++) m[i] -= q[i]; return Nil; });
        DM("Copy", a => M(new GMat((double[])NeedM(a, 0, "Copy").M.Clone())));
        DM("GetTransposed", a => { var m = NeedM(a, 0, "GetTransposed").M; var r = new double[16]; for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) r[i * 4 + j] = m[j * 4 + i]; return M(new GMat(r)); });
        DM("GetInverse", a => { var r = Inverse(NeedM(a, 0, "GetInverse").M); return r == null ? Nil : M(new GMat(r)); });
        mm["GetInverseTR"] = mm.Get("GetInverse");
        DM("Invert", a => { var m = NeedM(a, 0, "Invert"); var r = Inverse(m.M); if (r == null) return DynValue.False; Array.Copy(r, m.M, 16); return DynValue.True; });
        mm["InvertTR"] = mm.Get("Invert");

        // ---------------------------------------------------------------- the numbers used most
        var math = g.Get("math").Table;
        void DN(string n, Func<CallbackArguments, DynValue> f) => math[n] = DynValue.NewCallback((c, a) => f(a), n);
        DN("Clamp", a => { double v = Num(a[0]), lo = Num(a[1]), hi = Num(a[2]); return N(v < lo ? lo : v > hi ? hi : v); });
        DN("Rand", a => { double lo = Num(a[0]), hi = Num(a[1]); return N(lo + (hi - lo) * rng.NextDouble()); });
        DN("Remap", a => { double v = Num(a[0]), p = Num(a[1]), q = Num(a[2]), c = Num(a[3]), d = Num(a[4]); return N(c + (d - c) * (v - p) / (q - p)); });
        DN("Approach", a => { double c = Num(a[0]), t = Num(a[1]), i = Math.Abs(Num(a[2])); return N(c < t ? Math.Min(c + i, t) : c > t ? Math.Max(c - i, t) : t); });
        DN("NormalizeAngle", a => N(Wrap(Num(a[0]))));
        DN("AngleDifference", a => { double d = Wrap(Num(a[0]) - Num(a[1])); return N(d < 180 ? d : d - 360); });
        G("Lerp", a =>
        {
            double t = Num(a[0]);
            var p = Vec(a[1]); var q = Vec(a[2]);
            if (p != null && q != null) return V(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Z + (q.Z - p.Z) * t);
            double x = Num(a[1]), y = Num(a[2]);
            return N(t > 1 ? y : t < 0 ? x : x + (y - x) * t); // (Garry's Mod's stops at its ends)
        });
    }
    static DynValue Apply(GMat m, GVec v) => V(m.M[0] * v.X + m.M[1] * v.Y + m.M[2] * v.Z + m.M[3], m.M[4] * v.X + m.M[5] * v.Y + m.M[6] * v.Z + m.M[7], m.M[8] * v.X + m.M[9] * v.Y + m.M[10] * v.Z + m.M[11]);
    static readonly Random rng = new Random();
}
