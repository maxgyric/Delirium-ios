using System;
using System.Collections.Generic;
using UnityEngine;

namespace ToonVfx
{
    /// <summary>Plain vertex data. Motion lives in the shaders, so a mesh is built once and shared by all blasts.</summary>
    public class MeshData
    {
        public readonly List<Vector3> pos = new List<Vector3>();
        public readonly List<Vector4> a = new List<Vector4>(), b = new List<Vector4>(), c = new List<Vector4>(), d = new List<Vector4>();
        public readonly List<int> tri = new List<int>();

        public void Add(MeshData shape, Vector4 A, Vector4 B, Vector4 C, Vector4 D)
        {
            int o = pos.Count;
            foreach (var p in shape.pos) { pos.Add(p); a.Add(A); b.Add(B); c.Add(C); d.Add(D); }
            foreach (var t in shape.tri) tri.Add(t + o);
        }
    }

    public static class ToonBlastGeometry
    {
        public const float Length = 3.2f, Hit = .20f;

        class Lobe { public Vector3 p, bite = new Vector3(0, -1, 0); public float r, t0 = .24f, grow = .42f, rise = .25f, heat, es, ed, curl, k; }

        class Rng
        {
            long s; public Rng(int seed) { s = seed; for (int i = 0; i < 9; i++) Next(); }
            public float Next() { s = s * 16807 % 2147483647; return (float)(s / 2147483647.0); }
            public float R(float lo, float hi) { return lo + (hi - lo) * Next(); }
        }
        static float Cos(float x) { return (float)Math.Cos(x); }
        static float Sin(float x) { return (float)Math.Sin(x); }
        static float Sign(float x) { return x < 0 ? -1f : 1f; }

        // ---------------------------------------------------------------- cloud
        public static MeshData Cloud(int seed)
        {
            var g = new Rng(seed); var L = new List<Lobe>();
            // fireball: one dominant mass, medium lobes, small ones as accents
            L.Add(new Lobe { p = new Vector3(-.55f, 2.60f, -.20f), r = 1.42f, heat = .1f, es = 1.02f, ed = .52f, rise = .55f, bite = new Vector3(.35f, -.9f, .2f), k = 1 });
            L.Add(new Lobe { p = new Vector3(.95f, 2.05f, .35f), r = 1.30f, heat = .3f, es = .98f, ed = .48f, rise = .40f, bite = new Vector3(-.4f, -.85f, -.2f), k = 1 });
            L.Add(new Lobe { p = new Vector3(-.10f, 1.45f, .10f), r = 1.55f, heat = 1f, es = .92f, ed = .42f, rise = .20f, k = 1 });
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * 6.283f + g.R(-.2f, .2f), d = g.R(1.45f, 1.75f);
                L.Add(new Lobe { p = new Vector3(Cos(a) * d, g.R(.95f, 1.45f), Sin(a) * d), r = g.R(.92f, 1.18f), heat = g.R(.2f, .5f), es = g.R(1f, 1.18f), ed = g.R(.42f, .6f),
                    rise = g.R(.05f, .22f), bite = new Vector3(-Cos(a), g.R(-.7f, .1f), -Sin(a)), t0 = g.R(.23f, .27f), k = 1 });
            }
            for (int i = 0; i < 5; i++)
            {
                float a = i / 5f * 6.283f + g.R(-.3f, .3f), d = g.R(1.05f, 1.4f);
                L.Add(new Lobe { p = new Vector3(Cos(a) * d, g.R(1.9f, 2.4f), Sin(a) * d), r = g.R(.62f, .88f), heat = g.R(-.1f, .3f), es = g.R(.96f, 1.12f), ed = g.R(.35f, .5f),
                    rise = g.R(.25f, .5f), bite = new Vector3(-Cos(a), -.8f, -Sin(a)), t0 = g.R(.24f, .29f), k = 1 });
            }
            for (int i = 0; i < 9; i++)
            {
                float a = g.R(0, 6.283f), d = g.R(1.7f, 2.15f);
                L.Add(new Lobe { p = new Vector3(Cos(a) * d, g.R(.6f, 2.6f), Sin(a) * d), r = g.R(.20f, .36f), heat = g.R(.2f, .7f), es = g.R(.86f, 1.05f), ed = g.R(.25f, .4f),
                    bite = new Vector3(g.R(-1, 1), g.R(-1, 1), g.R(-1, 1)), t0 = g.R(.26f, .31f) });
            }
            // ground ring: clumps of curls with air between ring and fireball
            float[,] clump = { { 0, .60f, 0 }, { -.17f, .42f, .10f }, { .17f, .36f, -.08f } };
            for (int i = 0; i < 11; i++)
            {
                float a0 = i / 11f * 6.283f + g.R(-.10f, .10f), es = g.R(.80f, 1.02f), ed = g.R(.42f, .7f);
                for (int j = 0; j < 3; j++)
                {
                    float da = clump[j, 0], r = clump[j, 1], a = a0 + da, d = 3.85f + clump[j, 2] + g.R(-.06f, .06f);
                    L.Add(new Lobe { p = new Vector3(Cos(a) * d, r * .82f, Sin(a) * d), r = r * g.R(.92f, 1.08f), heat = -.9f, es = es + g.R(0, .10f), ed = ed, rise = .05f, grow = .52f,
                        bite = new Vector3(-Cos(a) * .7f - Sin(a) * da * 4, g.R(.3f, .9f), -Sin(a) * .7f + Cos(a) * da * 4), curl = 1, t0 = .26f });
                }
            }
            // the last wisps: big curls that stay to the end
            float[,] wisp = { { 1.75f, .45f, 2.95f }, { -1.85f, .25f, 2.75f }, { .30f, -1.85f, 2.5f }, { -.45f, 1.85f, 2.35f } };
            for (int i = 0; i < 4; i++)
            {
                float x = wisp[i, 0], z = wisp[i, 1], end = wisp[i, 2];
                L.Add(new Lobe { p = new Vector3(x, .80f, z), r = .84f, heat = .2f, es = .98f, ed = end - .98f, rise = .14f, bite = new Vector3(-x, 1.1f, -z), curl = 2, k = 1 });
                L.Add(new Lobe { p = new Vector3(x * 1.12f + .35f * Sign(z), .44f, z * 1.12f - .45f * Sign(x)), r = .55f, heat = 0, es = 1.05f, ed = end - 1.05f, rise = .06f, bite = new Vector3(-x, 1.6f, z), curl = 2 });
                L.Add(new Lobe { p = new Vector3(x * .95f, 1.62f, z * .95f), r = .62f, heat = .2f, es = .95f, ed = end - 1.1f, rise = .26f, bite = new Vector3(-x, -1.2f, -z), curl = 2 });
            }

            MeshData big = Sphere(14), small = Sphere(7), o = new MeshData();
            for (int i = 0; i < L.Count; i++)
            {
                var q = L[i]; float m = (float)Math.Sqrt(q.bite.x * q.bite.x + q.bite.y * q.bite.y + q.bite.z * q.bite.z);
                o.Add(q.k > .5f ? big : small, new Vector4(q.p.x, q.p.y, q.p.z, q.r), new Vector4(q.t0, q.grow, q.rise, i * 1.37f + .5f), new Vector4(q.es, q.ed, q.heat, q.curl),
                    new Vector4(q.bite.x / m, q.bite.y / m, q.bite.z / m, q.k));
            }
            return o;
        }

        // ---------------------------------------------------------------- rays, embers, darts, orb
        public static MeshData Bits(int seed)
        {
            var g = new Rng(seed + 977); MeshData needle = Octa(), ball = Sphere(2), o = new MeshData(); var zero = Vector4.zero;
            for (int i = 0; i < 15; i++)
            {
                float a = i / 15f * 6.283f + g.R(-.2f, .2f), y = g.R(.10f, .95f); var d = Unit(Cos(a), y, Sin(a));
                o.Add(needle, new Vector4(d.x, d.y, d.z, 0), new Vector4(g.R(0, .05f), g.R(.5f, 1.05f), g.R(.055f, .11f), g.R(3f, 4.3f)), new Vector4(0, 0, 0, i % 3 == 0 ? 1 : 0), zero);
            }
            for (int i = 0; i < 90; i++)
            {
                float a = g.R(0, 6.283f), up = g.R(2.2f, 7.2f), s = g.R(1.4f, 5.2f); bool chip = i % 3 == 0; var ax = Unit(g.R(-1, 1), g.R(-1, 1), g.R(-1, 1));
                o.Add(chip ? needle : ball, new Vector4(Cos(a) * s, up, Sin(a) * s, 1), new Vector4(g.R(.02f, .22f), g.R(.7f, 2f), g.R(.035f, .10f) * (i % 7 == 0 ? 1.5f : 1f), chip ? 1 : 0), new Vector4(ax.x, ax.y, ax.z, g.R(4, 11)), zero);
            }
            for (int i = 0; i < 7; i++) { float a = i / 7f * 6.283f; var d = Unit(Cos(a), g.R(.15f, 1.1f), Sin(a)); o.Add(needle, new Vector4(d.x, d.y, d.z, 2), zero, zero, zero); }
            o.Add(Sphere(5), new Vector4(0, 0, 0, 3), zero, zero, zero);
            return o;
        }

        public static MeshData Quad()
        {
            var o = new MeshData(); o.pos.Add(new Vector3(-1, -1, 0)); o.pos.Add(new Vector3(-1, 1, 0)); o.pos.Add(new Vector3(1, 1, 0)); o.pos.Add(new Vector3(1, -1, 0));
            o.tri.AddRange(new[] { 0, 1, 2, 0, 2, 3 }); return o;
        }

        // ---------------------------------------------------------------- shapes, triangles wound so that cross(b-a, c-a) points out
        static Vector3 Unit(float x, float y, float z) { float m = (float)Math.Sqrt(x * x + y * y + z * z); if (m < 1e-6f) return new Vector3(0, 1, 0); return new Vector3(x / m, y / m, z / m); }
        static void Tri(MeshData o, int i, int j, int k)
        {
            Vector3 a = o.pos[i], b = o.pos[j], c = o.pos[k]; float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
            bool outward = (uy * vz - uz * vy) * a.x + (uz * vx - ux * vz) * a.y + (ux * vy - uy * vx) * a.z > 0;
            o.tri.Add(i); o.tri.Add(outward ? j : k); o.tri.Add(outward ? k : j);
        }
        static MeshData Octa()
        {
            var o = new MeshData(); foreach (var s in new[] { 1f, -1f }) { o.pos.Add(new Vector3(s, 0, 0)); o.pos.Add(new Vector3(0, s, 0)); o.pos.Add(new Vector3(0, 0, s)); }
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++) Tri(o, x * 3, y * 3 + 1, z * 3 + 2);
            return o;
        }
        /// <summary>Icosphere with every edge split into n parts and shared vertices.</summary>
        static MeshData Sphere(int n)
        {
            const float t = 1.618034f; float[,] v = { { -1, t, 0 }, { 1, t, 0 }, { -1, -t, 0 }, { 1, -t, 0 }, { 0, -1, t }, { 0, 1, t }, { 0, -1, -t }, { 0, 1, -t }, { t, 0, -1 }, { t, 0, 1 }, { -t, 0, -1 }, { -t, 0, 1 } };
            int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var o = new MeshData(); var seen = new Dictionary<long, int>();
            for (int q = 0; q < 60; q += 3)
            {
                var id = new int[n + 1, n + 1];
                for (int i = 0; i <= n; i++) for (int j = 0; j <= n - i; j++)
                {
                    float A = (n - i - j) / (float)n, B = i / (float)n, C = j / (float)n; int a = f[q], b = f[q + 1], c = f[q + 2];
                    var p = Unit(v[a, 0] * A + v[b, 0] * B + v[c, 0] * C, v[a, 1] * A + v[b, 1] * B + v[c, 1] * C, v[a, 2] * A + v[b, 2] * B + v[c, 2] * C);
                    long key = (long)Math.Round((p.x + 2) * 1e4) * 100000L * 100000L + (long)Math.Round((p.y + 2) * 1e4) * 100000L + (long)Math.Round((p.z + 2) * 1e4); int at;
                    if (!seen.TryGetValue(key, out at)) { at = o.pos.Count; seen[key] = at; o.pos.Add(p); }
                    id[i, j] = at;
                }
                for (int i = 0; i < n; i++) for (int j = 0; j < n - i; j++) { Tri(o, id[i, j], id[i + 1, j], id[i, j + 1]); if (j < n - i - 1) Tri(o, id[i + 1, j], id[i + 1, j + 1], id[i, j + 1]); }
            }
            return o;
        }
    }
}
