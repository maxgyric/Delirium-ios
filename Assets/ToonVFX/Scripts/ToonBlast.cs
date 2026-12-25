using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

namespace ToonVfx
{
    /// <summary>
    /// Stylized cel-shaded explosion. Add to an empty GameObject on the ground, or call
    /// ToonBlast.Spawn(point, 1f, ToonRamp.Look.Green). The cloud is about 5 units tall and 9 wide at scale 1.
    /// In edit mode drag "Time" to scrub the effect.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("VFX/Toon Blast")]
    public class ToonBlast : MonoBehaviour
    {
        [Header("Colour")]
        public ToonRamp.Look look = ToonRamp.Look.Green;
        [Tooltip("Used when Look = From Color")] public Color baseColor = new Color(.2f, .55f, 1f);
        [Header("Playback")]
        [Range(0f, ToonBlastGeometry.Length)] public float time = .62f;
        [Range(.05f, 3f)] public float speed = 1f;
        public bool playOnEnable = true, loop, destroyWhenDone;
        [Min(0f)] public float loopGap = .5f;
        public bool ignoreTimeScale;
        [Header("Scene")]
        public bool castLight = true;
        [Min(0f)] public float lightIntensity = 6f;
        [Tooltip("Change for another arrangement of the cloud")] public int seed = 11;
        [Tooltip("Impact moment: camera shake, sound, damage")] public UnityEvent onHit = new UnityEvent();

        public bool IsPlaying { get; private set; }

        const string RootName = "~ToonBlast";
        static readonly int IdT = Shader.PropertyToID("_T"), IdHit = Shader.PropertyToID("_Hit"), IdRamp = Shader.PropertyToID("_Ramp"), IdLayer = Shader.PropertyToID("_Layer"), IdZ = Shader.PropertyToID("_ZTest");
        static readonly Dictionary<int, Mesh[]> Meshes = new Dictionary<int, Mesh[]>();
        static Material[] materials;

        readonly List<MeshRenderer> parts = new List<MeshRenderer>();
        MaterialPropertyBlock block; Light lamp; Transform root; Vector4[] ramp; Color lampColor; int builtSeed, rampKey; bool hitDone;

        public static ToonBlast Spawn(Vector3 position, float scale, ToonRamp.Look look) { return Spawn(position, scale, look, Color.white); }
        public static ToonBlast Spawn(Vector3 position, float scale, Color color) { return Spawn(position, scale, ToonRamp.Look.FromColor, color); }
        static ToonBlast Spawn(Vector3 position, float scale, ToonRamp.Look look, Color color)
        {
            var go = new GameObject("Toon Blast"); go.transform.position = position; go.transform.localScale = Vector3.one * scale;
            var b = go.AddComponent<ToonBlast>(); b.look = look; b.baseColor = color; b.destroyWhenDone = true; b.Play(); return b;
        }

        public void Play() { time = 0f; hitDone = false; IsPlaying = true; }
        public void Stop() { IsPlaying = false; time = ToonBlastGeometry.Length; }

        void OnEnable()
        {
            if (Application.isPlaying) { if (playOnEnable) Play(); else Stop(); }
            Show(true);
        }
        void OnDisable() { Show(false); }
        void Show(bool on) { foreach (var p in parts) if (p) p.enabled = on; if (lamp) lamp.enabled = on && castLight; }

        void Update()
        {
            if (Application.isPlaying && IsPlaying)
            {
                time += (ignoreTimeScale ? Time.unscaledDeltaTime : Time.deltaTime) * speed;
                if (!hitDone && time >= ToonBlastGeometry.Hit) { hitDone = true; onHit.Invoke(); }
                if (time >= ToonBlastGeometry.Length)
                {
                    if (loop) { if (time >= ToonBlastGeometry.Length + loopGap) Play(); }
                    else { Stop(); if (destroyWhenDone) { Destroy(gameObject); return; } }
                }
            }
            Render();
        }

        void Render()
        {
            if (root == null || parts.Count == 0 || builtSeed != seed) Build();
            if (parts.Count == 0) return;
            int key = ((int)look * 397) ^ baseColor.GetHashCode() ^ (int)QualitySettings.activeColorSpace;
            if (ramp == null || key != rampKey) { var c = ToonRamp.Get(look, baseColor); ramp = ToonRamp.ToShader(c); lampColor = c[10]; rampKey = key; }
            if (block == null) block = new MaterialPropertyBlock();
            block.SetFloat(IdT, Mathf.Min(time, ToonBlastGeometry.Length)); block.SetFloat(IdHit, ToonBlastGeometry.Hit); block.SetVectorArray(IdRamp, ramp);
            bool on = time < ToonBlastGeometry.Length;
            foreach (var p in parts) { p.enabled = on; p.SetPropertyBlock(block); }
            if (lamp)
            {
                float a = time - ToonBlastGeometry.Hit; lamp.enabled = castLight && on && a > 0f;
                lamp.intensity = lightIntensity * Mathf.Clamp01(a / .03f) * Mathf.Exp(-Mathf.Max(a - .05f, 0f) * 4f); lamp.range = 12f * transform.lossyScale.x; lamp.color = lampColor;
            }
        }

        void Build()
        {
            var old = transform.Find(RootName); if (old) Kill(old.gameObject);
            parts.Clear(); builtSeed = seed;
            if (!Prepare()) { enabled = false; return; }
            root = new GameObject(RootName).transform; root.gameObject.hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy; root.SetParent(transform, false); root.gameObject.layer = gameObject.layer;
            Mesh[] m; if (!Meshes.TryGetValue(seed, out m) || !m[0]) { m = new[] { ToMesh(ToonBlastGeometry.Cloud(seed), "Cloud"), ToMesh(ToonBlastGeometry.Bits(seed), "Bits"), ToMesh(ToonBlastGeometry.Quad(), "Quad") }; Meshes[seed] = m; }
            Part("Cloud", m[0], materials[0]); Part("Bits", m[1], materials[1]);
            for (int i = 0; i < 5; i++) Part("Layer " + i, m[2], materials[2 + i]);
            var go = new GameObject("Light"); go.hideFlags = HideFlags.DontSave; go.transform.SetParent(root, false); go.transform.localPosition = new Vector3(0, 2.5f, 0);
            lamp = go.AddComponent<Light>(); lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.enabled = false;
        }
        void Part(string n, Mesh mesh, Material mat)
        {
            var go = new GameObject(n); go.hideFlags = HideFlags.DontSave; go.layer = gameObject.layer; go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; parts.Add(r);
        }
        static bool Prepare()
        {
            if (materials != null && materials[0]) return true;
            Shader cloud = Resources.Load<Shader>("ToonBlastCloud"), bits = Resources.Load<Shader>("ToonBlastBits"), fx = Resources.Load<Shader>("ToonBlastFx");
            if (!cloud || !bits || !fx) { Debug.LogError("Toon Blast: shaders not found. Keep the ToonVFX/Resources folder in the project."); return false; }
            materials = new Material[7]; materials[0] = Mat(cloud, -1); materials[1] = Mat(bits, -1);
            int[] queue = { 2990, 2995, 3010, 3030, 3020 };          // ground, arcs, flare, star, glow
            for (int i = 0; i < 5; i++) { var m = Mat(fx, queue[i]); m.SetFloat(IdLayer, i); m.SetFloat(IdZ, (float)(i >= 3 ? CompareFunction.Always : CompareFunction.LessEqual)); materials[2 + i] = m; }
            return true;
        }
        static Material Mat(Shader s, int queue) { var m = new Material(s) { hideFlags = HideFlags.HideAndDontSave }; if (queue > 0) m.renderQueue = queue; return m; }
        static Mesh ToMesh(MeshData d, string n)
        {
            var m = new Mesh { name = "Toon Blast " + n, hideFlags = HideFlags.HideAndDontSave, indexFormat = d.pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(d.pos);
            if (d.a.Count > 0) { m.SetUVs(0, d.a); m.SetUVs(1, d.b); m.SetUVs(2, d.c); m.SetUVs(3, d.d); }
            m.SetTriangles(d.tri, 0, false); m.bounds = new Bounds(new Vector3(0, 3, 0), new Vector3(20, 14, 20)); m.UploadMeshData(true); return m;
        }
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
