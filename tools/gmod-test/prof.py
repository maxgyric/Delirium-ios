
s=open('/home/claude/delirium-ios/Assets/Scripts/Gmod/GmodLua.cs').read()
s=s.replace('H[name] = DynValue.NewCallback((ctx, args) => f(args), name);','H[name] = DynValue.NewCallback((ctx, args) => { long t0=System.Diagnostics.Stopwatch.GetTimestamp(); try{ return f(args);} finally{ P("h:"+name,t0);} }, name);')
s=s.replace('try { return Lua.Call(f, args); }','long t0=System.Diagnostics.Stopwatch.GetTimestamp(); try { return Lua.Call(f, args); }',1)
s=s.replace('public void Run(string code','public static System.Collections.Generic.Dictionary<string,(double t,int n)> Pf=new System.Collections.Generic.Dictionary<string,(double,int)>(); static bool on=System.Environment.GetEnvironmentVariable("PROF")!=null; static void P(string n,long t0){ if(!on)return; double d=(System.Diagnostics.Stopwatch.GetTimestamp()-t0)*1000.0/System.Diagnostics.Stopwatch.Frequency; lock(Pf){Pf.TryGetValue(n,out var x);Pf[n]=(x.t+d,x.n+1);} }\n    public void Run(string code',1)
i=s.index('return null; }',s.index('try { return Lua.Call(f, args); }')); i=s.index('return null; }',i+5)+len('return null; }')
s=s[:i]+' finally { P("c:"+fn+(args.Length>0&&args[0] is string?":"+args[0]:""),t0); }'+s[i:]
open('GmodLuaP.cs','w').write(s)
