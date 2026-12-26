// Blood in the air as a liquid you can see is one, in 3D:
//  - bursts (Resources/Blood/BloodBursts.bytes: sculpted in Blender, Tools/blender/blood_bursts.py): a crown back out of
//    the hole a bullet went in by, a long torn jet out of the far side, a fan off a blow, a crown up off a floor.
//    Several of each, turned at random; a mesh a frame, carried on between frames by each vertex's own speed (so
//    they're smooth at any frame rate and in slow motion); gravity and his own motion move the whole;
//  - an artery's stream: a tube of blood through points flung out of the wound with the heartbeat, each on its own
//    way through the air; it waves, thins, breaks into beads, and runs down whatever it hits.
// All lit by DeliriumBlood.cginc (the marks on walls and floors too: FxPools.cs).
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    enum Splash { Entry, Exit, Punch, Crown }

    class BurstSet { public string Name; public float Fps; public bool Floor; public Mesh[] Frames; }
    class Burst { public BurstSet S; public Vector3 At, Vel; public Quaternion Rot; public float Scale, Rate, Born; }
    readonly List<BurstSet> burstSets = new List<BurstSet>();
    readonly List<Burst> bursts = new List<Burst>();
    Material bloodMeshMat;
    MaterialPropertyBlock bloodBlock;
    static readonly int kIdDt = Shader.PropertyToID("_Dt"), kIdBloodNow = Shader.PropertyToID("_BloodNow");

    // ------------------------------------------------------------------ the bursts' file
    void BloodLoad()
    {
        var sh = Shader.Find("Hidden/Delirium/BloodMesh");
        var file = Resources.Load<TextAsset>("Blood/BloodBursts");
        if (sh == null || file == null) { Debug.LogWarning("[Blood] no " + (sh == null ? "Hidden/Delirium/BloodMesh shader" : "Blood/BloodBursts")); return; }
        bloodMeshMat = new Material(sh);
        bloodBlock = new MaterialPropertyBlock();
        try { BloodRead(file.bytes); }
        catch (Exception e) { Debug.LogWarning("[Blood] bursts: " + e.Message); burstSets.Clear(); }
        Resources.UnloadAsset(file);
    }

    void BloodRead(byte[] b)
    {
        // (the format: write() in Tools/blender/blood_bursts.py)
        if (b.Length < 8 || b[0] != 'B' || b[1] != 'L' || b[2] != 'D' || b[3] != '1') throw new Exception("not a BLD1 file");
        int o = 4, sets = BitConverter.ToInt32(b, o);
        o += 4;
        for (int s = 0; s < sets; s++)
        {
            int nl = b[o++];
            var set = new BurstSet { Name = System.Text.Encoding.ASCII.GetString(b, o, nl) };
            o += nl;
            set.Fps = BitConverter.ToSingle(b, o);
            set.Floor = b[o + 4] != 0;
            var lo = new Vector3(BitConverter.ToSingle(b, o + 5), BitConverter.ToSingle(b, o + 9), BitConverter.ToSingle(b, o + 13));
            float size = BitConverter.ToSingle(b, o + 17) / 65535f, vmax = BitConverter.ToSingle(b, o + 21) / 127f;
            set.Frames = new Mesh[BitConverter.ToUInt16(b, o + 25)];
            o += 27;
            for (int f = 0; f < set.Frames.Length; f++)
            {
                int nv = BitConverter.ToUInt16(b, o), ni = BitConverter.ToInt32(b, o + 2);
                o += 6;
                var pos = new Vector3[nv];
                var nrm = new Vector3[nv];
                var vel = new List<Vector3>(nv);
                var col = new Color32[nv];
                for (int i = 0; i < nv; i++, o += 14)
                {
                    pos[i] = lo + new Vector3(BitConverter.ToUInt16(b, o), BitConverter.ToUInt16(b, o + 2), BitConverter.ToUInt16(b, o + 4)) * size;
                    nrm[i] = new Vector3((sbyte)b[o + 6], (sbyte)b[o + 7], (sbyte)b[o + 8]) / 127f;
                    vel.Add(new Vector3((sbyte)b[o + 9], (sbyte)b[o + 10], (sbyte)b[o + 11]) * vmax);
                    col[i] = new Color32(b[o + 12], 0, 0, 255);
                }
                var tri = new int[ni];
                for (int i = 0; i < ni; i++, o += 2) tri[i] = BitConverter.ToUInt16(b, o);
                var m = new Mesh { name = set.Name + f, hideFlags = HideFlags.DontSave };
                m.vertices = pos;
                m.normals = nrm;
                m.colors32 = col;
                m.SetUVs(0, vel);
                m.triangles = tri;
                m.RecalculateBounds();
                var bo = m.bounds;
                bo.Expand(0.15f);
                m.bounds = bo;
                m.UploadMeshData(true);
                set.Frames[f] = m;
            }
            burstSets.Add(set);
        }
        Debug.Log($"[Blood] {burstSets.Count} bursts");
    }

    // ------------------------------------------------------------------ a burst
    // out of `at` the way `dir` (a crown: the floor's way up), with his speed `vel`; scale 1: a jet about a metre long
    void BloodBurst(Splash what, Vector3 at, Vector3 dir, Vector3 vel, float scale)
    {
        if (burstSets.Count == 0 || dir.sqrMagnitude < 1e-6f) return;
        string family = what.ToString();
        int n = 0;
        BurstSet pick = null;
        foreach (var s in burstSets)
            if (s.Name.StartsWith(family) && UnityEngine.Random.Range(0, ++n) == 0) pick = s;
        if (pick == null) return;
        if (bursts.Count >= (OnQuest ? 10 : 26)) bursts.RemoveAt(0);
        bursts.Add(new Burst
        {
            S = pick, At = at, Vel = vel, Born = Time.time, Scale = scale,
            Rot = Quaternion.FromToRotation(Vector3.up, dir.normalized) * Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f),
            Rate = Mathf.Clamp(1f / Mathf.Sqrt(Mathf.Max(scale, 0.05f)), 0.85f, 1.7f), // (small ones are over sooner)
        });
    }

    void BurstsDraw()
    {
        float now = Time.time;
        for (int i = bursts.Count - 1; i >= 0; i--)
        {
            var u = bursts[i];
            float age = now - u.Born, t = age * u.Rate * u.S.Fps - 0.4f;
            int f = Mathf.Max(0, Mathf.RoundToInt(t));
            if (f >= u.S.Frames.Length) { bursts.RemoveAt(i); continue; }
            Vector3 p = u.At + u.Vel * age;
            if (!u.S.Floor) p += Physics.gravity * (0.5f * age * age);
            bloodBlock.SetFloat(kIdDt, (Mathf.Max(t, 0f) - f) / u.S.Fps);
            Graphics.DrawMesh(u.S.Frames[f], Matrix4x4.TRS(p, u.Rot, Vector3.one * u.Scale), bloodMeshMat, 0, null, 0, bloodBlock, false, false);
        }
    }

    // ------------------------------------------------------------------ an artery's stream
    struct StreamNode { public Vector3 P, V, From; public float R, Born, Break, Bead; public bool Joined, Dead; }
    class Stream { public readonly List<StreamNode> N = new List<StreamNode>(); public Wound W; public float Bead, Last; public Vector3 At; public bool Was; }
    readonly List<Stream> streams = new List<Stream>();
    readonly List<Vector3> strV = new List<Vector3>(), strN = new List<Vector3>(), strU = new List<Vector3>();
    readonly List<Color32> strC = new List<Color32>();
    readonly List<int> strI = new List<int>();
    Mesh streamMesh;
    float streamBudget;
    int streamTurn;
    const int kRing = 7;

    Stream StreamOf(Wound w)
    {
        foreach (var s in streams) if (s.W == w) return s;
        var made = new Stream { W = w };
        streams.Add(made);
        return made;
    }

    // out of the wound at `p` along `n` this frame, `speed` m/s, `r` m thick (none this frame: it's the pause between beats)
    void StreamPour(Wound w, Vector3 p, Vector3 n, Vector3 bodyVel, float speed, float r, float dt)
    {
        var s = StreamOf(w);
        float every = OnQuest ? 1f / 80f : 1f / 150f, now = Time.time;
        if (!s.Was || now - s.Last > 0.12f) { s.At = p; s.Last = now - dt; s.Was = false; }
        Vector3 side = Vector3.Cross(n, Vector3.up);
        side = side.sqrMagnitude > 1e-3f ? side.normalized : Vector3.right;
        Vector3 up = Vector3.Cross(side, n);
        float t = s.Last + every;
        int guard = 0;
        for (; t <= now && guard < 24; t += every, guard++)
        {
            float late = now - t;
            // it waves as he moves and the wound opens and closes: slowly turning, not shaking
            Vector3 way = n + side * ((Mathf.PerlinNoise(t * 5.5f, w.Start) - 0.5f) * 0.55f) + up * ((Mathf.PerlinNoise(w.Start, t * 4.5f) - 0.5f) * 0.5f)
                + side * ((Mathf.PerlinNoise(t * 26f, 1f) - 0.5f) * 0.09f) + up * ((Mathf.PerlinNoise(2f, t * 29f) - 0.5f) * 0.09f);
            Vector3 v = bodyVel + way.normalized * (speed * (0.94f + 0.12f * Mathf.PerlinNoise(t * 17f, 3f)));
            Vector3 from = Vector3.Lerp(p, s.At, Mathf.Clamp01(late / Mathf.Max(dt, 1e-4f))) + n * 0.004f;
            s.Bead += every * UnityEngine.Random.Range(17f, 27f);
            s.N.Add(new StreamNode
            {
                P = from + v * late + Physics.gravity * (0.5f * late * late), V = v + Physics.gravity * late, From = from,
                R = r * (0.8f + 0.4f * Mathf.PerlinNoise(t * 23f, 7f)), Born = t, Break = UnityEngine.Random.Range(0.09f, 0.13f), Bead = s.Bead, Joined = s.Was,
            });
            s.Was = true;
            s.Last = t;
        }
        s.At = p;
        if (s.N.Count > (OnQuest ? 90 : 220)) s.N.RemoveRange(0, s.N.Count - (OnQuest ? 90 : 220));
    }

    void StreamsUpdate()
    {
        streamBudget = Mathf.Min(streamBudget + Time.deltaTime * (OnQuest ? 14f : 30f), 8f);
        if (streams.Count == 0) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f), now = Time.time;
        streamTurn++;
        int mask = VrWorldMask();
        strV.Clear(); strN.Clear(); strU.Clear(); strC.Clear(); strI.Clear();
        for (int k = streams.Count - 1; k >= 0; k--)
        {
            var s = streams[k];
            var list = s.N;
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a.Dead) continue;
                if (now - a.Born > dt) // (made this frame: already where it should be)
                {
                    a.V += Physics.gravity * dt;
                    a.V *= 1f - 0.25f * dt;
                    a.P += a.V * dt;
                }
                if (now - a.Born > 3f) a.Dead = true;
                else if ((i + streamTurn) % 3 == 0)
                {
                    if (Physics.Linecast(a.From, a.P, out var hit, mask, QueryTriggerInteraction.Ignore))
                    {
                        a.Dead = true;
                        if (streamBudget >= 1f && FxCanMark(hit.collider))
                        {
                            streamBudget -= 1f;
                            FxDropLanded(hit.point, hit.normal, hit.collider, a.V, 1.5f, false);
                        }
                    }
                    a.From = a.P;
                }
                list[i] = a;
            }
            int gone = 0;
            while (gone < list.Count && list[gone].Dead) gone++;
            if (gone > 0) list.RemoveRange(0, gone);
            if (list.Count == 0) { if (!wounds.Contains(s.W)) streams.RemoveAt(k); continue; }
            StreamTube(list, now);
        }
        if (strI.Count == 0 || bloodMeshMat == null) return;
        if (streamMesh == null)
        {
            streamMesh = new Mesh { name = "Blood stream", hideFlags = HideFlags.DontSave };
            streamMesh.MarkDynamic();
        }
        streamMesh.Clear();
        streamMesh.SetVertices(strV);
        streamMesh.SetNormals(strN);
        streamMesh.SetColors(strC);
        streamMesh.SetUVs(0, strU);
        streamMesh.SetTriangles(strI, 0, true);
        bloodBlock.SetFloat(kIdDt, 0f);
        Graphics.DrawMesh(streamMesh, Matrix4x4.identity, bloodMeshMat, 0, null, 0, bloodBlock, false, false);
    }

    // how thick the stream is at a point of it now: thinning as it stretches, then pinched into beads
    static float StreamRadius(in StreamNode a, float now)
    {
        if (a.Dead) return 0f;
        float age = now - a.Born, k = Mathf.SmoothStep(0f, 1f, (age - a.Break) / 0.16f);
        float c = (Mathf.Repeat(a.Bead, 1f) - 0.5f) / 0.40f;
        float bead = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
        return a.R / Mathf.Sqrt(1f + 1.5f * age) * Mathf.Lerp(1f, 1.35f * bead, k) * Mathf.Clamp01(age / 0.02f + 0.45f);
    }

    void StreamTube(List<StreamNode> l, float now)
    {
        int prev = -1; // the first vertex of the ring before
        Vector3 u = Vector3.zero;
        for (int i = 0; i < l.Count; i++)
        {
            var a = l[i];
            bool joined = i > 0 && a.Joined && prev >= 0, next = i + 1 < l.Count && l[i + 1].Joined;
            if (!joined && !next) { prev = -1; continue; }
            float r = StreamRadius(a, now);
            // (its two ends closed)
            if (!joined || !next) r *= 0.05f;
            Vector3 t = (next ? l[i + 1].P : a.P) - (joined ? l[i - 1].P : a.P);
            float len = t.magnitude;
            t = len > 1e-6f ? t / len : Vector3.up;
            // the ring's first side carried along from the last one's (no twist)
            if (!joined) u = Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right;
            u = Vector3.ProjectOnPlane(u, t);
            u = u.sqrMagnitude > 1e-8f ? u.normalized : Vector3.Cross(t, Vector3.right).normalized;
            Vector3 v = Vector3.Cross(t, u);
            // the beads' ends lean the normals along it
            float slope = 0f;
            if (joined && next && len > 1e-5f) slope = Mathf.Clamp((StreamRadius(l[i - 1], now) - StreamRadius(l[i + 1], now)) / len * 2f, -2f, 2f);
            int ring = strV.Count;
            var col = new Color32((byte)Mathf.Clamp(r / 0.02f * 255f, 0f, 255f), 0, 0, 255);
            for (int j = 0; j < kRing; j++)
            {
                float an = j * (Mathf.PI * 2f / kRing);
                Vector3 o = u * Mathf.Cos(an) + v * Mathf.Sin(an);
                strV.Add(a.P + o * r);
                strN.Add((o + t * slope).normalized);
                strU.Add(Vector3.zero);
                strC.Add(col);
            }
            if (joined)
                for (int j = 0; j < kRing; j++)
                {
                    int j2 = (j + 1) % kRing;
                    strI.Add(prev + j); strI.Add(prev + j2); strI.Add(ring + j);
                    strI.Add(prev + j2); strI.Add(ring + j2); strI.Add(ring + j);
                }
            prev = ring;
        }
    }

    // (each frame, once the bodies are where they'll be drawn)
    void BloodUpdate()
    {
        Shader.SetGlobalFloat(kIdBloodNow, Time.time);
        PoolsUpdate();
        StreamsUpdate();
        if (bursts.Count > 0) BurstsDraw();
    }

    void BloodClear()
    {
        bursts.Clear();
        streams.Clear();
    }
}
