// How it looks (Settings > Look): the sandbox's sky, light, haze and the land round it; the materials' soft light
// (DeliriumSoft.cginc); and what's done to the picture once the 3D view is drawn (DeliriumPost.shader): shade in the
// corners, a glow, colours, smooth edges. "Plain" is the way it was. A GMod map keeps its own sky, light and fog
// (MapLook.cs); the rest is over it too. None of the picture's part in a headset.
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    const string kPrefSoft = "delirium.softLook", kPrefHour = "delirium.hour", kPrefShade = "delirium.cornerShade", kPrefGlow = "delirium.glow", kPrefSmooth = "delirium.smoothEdges";
    bool softLook = true, cornerShade = true;
    float glowMuch = 0.6f;
    int hour, smoothEdges = 4;
    static readonly string[] kHours = { "Day", "Golden evening", "Pink dusk" };

    class Hour
    {
        public Color Top, Mid, Low, Below, Sun, CloudLit, CloudShade, AmbSky, AmbSide, AmbGround;
        public float SunPower, Cover;
        public Vector2 SunAt; // how high, which way (degrees)
    }
    static Color Rgb(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    static readonly Hour[] kLooks =
    {
        new Hour { Top = Rgb(0x3f86dc), Mid = Rgb(0x8cc8f0), Low = Rgb(0xe9eee4), Below = Rgb(0xb9cdbb), Sun = Rgb(0xffe9c4), CloudLit = Rgb(0xfffaf2), CloudShade = Rgb(0xb7c5e4),
            AmbSky = Rgb(0xa5bfe8), AmbSide = Rgb(0xa9abb4), AmbGround = Rgb(0x7f7a68), SunPower = 1.27f, Cover = 0.50f, SunAt = new Vector2(47f, -34f) },
        new Hour { Top = Rgb(0x4a78c4), Mid = Rgb(0xd9bcae), Low = Rgb(0xffd9a0), Below = Rgb(0xd0ab86), Sun = Rgb(0xffc182), CloudLit = Rgb(0xffe3bd), CloudShade = Rgb(0xb48fb0),
            AmbSky = Rgb(0xa2a6c8), AmbSide = Rgb(0xb09a98), AmbGround = Rgb(0x86705f), SunPower = 1.30f, Cover = 0.52f, SunAt = new Vector2(27f, -58f) },
        new Hour { Top = Rgb(0x3d4f9c), Mid = Rgb(0xc394c6), Low = Rgb(0xffbea4), Below = Rgb(0x9c7f9c), Sun = Rgb(0xffa58e), CloudLit = Rgb(0xffc4bd), CloudShade = Rgb(0x7b69a8),
            AmbSky = Rgb(0x9a9ccb), AmbSide = Rgb(0xaa95b2), AmbGround = Rgb(0x7a6a82), SunPower = 1.25f, Cover = 0.55f, SunAt = new Vector2(23f, -125f) },
    };

    static readonly int kIdSoft = Shader.PropertyToID("_SoftLook");
    Material softSky;
    GameObject land;
    Material matLand, matTrees, matWallA, matWallB, matWallC, matWallD, matTrim;
    bool PostOn => softLook && !vrOn && postMat != null;

    void LookLoad()
    {
        softLook = PlayerPrefs.GetInt(kPrefSoft, 1) == 1;
        hour = Mathf.Clamp(PlayerPrefs.GetInt(kPrefHour, 0), 0, kLooks.Length - 1);
        cornerShade = PlayerPrefs.GetInt(kPrefShade, 1) == 1;
        glowMuch = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefGlow, 0.6f), 0f, 1.5f);
        smoothEdges = PlayerPrefs.GetInt(kPrefSmooth, 4);
        airOn = PlayerPrefs.GetInt(kPrefAir, 1) != 0;
        if (smoothEdges != 1 && smoothEdges != 2) smoothEdges = 4;
    }

    void LookSave()
    {
        PlayerPrefs.SetInt(kPrefSoft, softLook ? 1 : 0);
        PlayerPrefs.SetInt(kPrefHour, hour);
        PlayerPrefs.SetInt(kPrefShade, cornerShade ? 1 : 0);
        PlayerPrefs.SetFloat(kPrefGlow, glowMuch);
        PlayerPrefs.SetInt(kPrefSmooth, smoothEdges);
        PlayerPrefs.SetInt(kPrefAir, airOn ? 1 : 0);
        PlayerPrefs.Save();
    }

    // ------------------------------------------------------------------ sky, light, haze
    /// The sandbox's own (and any map's that has none of its own): haze only over the sandbox's own land.
    void SandboxLook()
    {
        Shader.SetGlobalFloat(kIdSoft, softLook ? 1f : 0f);
        if (cam == null) return;
        var sun = SunLight();
        var sh = softLook ? Shader.Find("Delirium/SoftSky") : null;
        if (sh == null) { PlainLook(); return; }
        var h = kLooks[hour];
        if (sun != null)
        {
            sun.color = h.Sun;
            sun.intensity = h.SunPower;
            sun.shadowStrength = 0.86f;
            sun.transform.rotation = Quaternion.Euler(h.SunAt.x, h.SunAt.y, 0f);
        }
        if (softSky == null) softSky = new Material(sh) { name = "Soft sky" };
        softSky.SetTexture("_Noise", Resources.Load<Texture2D>("Blood/BloodNoise"));
        softSky.SetColor("_Top", h.Top);
        softSky.SetColor("_Mid", h.Mid);
        softSky.SetColor("_Low", h.Low);
        softSky.SetColor("_Ground", h.Below);
        softSky.SetColor("_SunCol", h.Sun);
        softSky.SetColor("_CloudLit", h.CloudLit);
        softSky.SetColor("_CloudShade", h.CloudShade);
        softSky.SetFloat("_Cover", h.Cover);
        if (sun != null) softSky.SetVector("_SunDir", -sun.transform.forward);
        RenderSettings.skybox = softSky;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = h.Low;
        cam.farClipPlane = 900f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = h.AmbSky;
        RenderSettings.ambientEquatorColor = h.AmbSide;
        RenderSettings.ambientGroundColor = h.AmbGround;
        bool own = mapRoot == null;
        RenderSettings.fog = own;
        if (own)
        {
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(h.Low, h.Mid, 0.35f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 520f;
        }
        if (land != null) land.SetActive(true);
    }

    // the way it was: one colour behind, one sun
    void PlainLook()
    {
        RenderSettings.fog = false;
        RenderSettings.skybox = null;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.74f, 0.86f);
        cam.farClipPlane = 300f;
        // soft light from all round (sky above, a paler band at the horizon, the ground's bounce below), the sun's
        // shadows not black: closer to Sketchfab's look than one sun and grey
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.78f, 0.84f, 0.95f);
        RenderSettings.ambientEquatorColor = new Color(0.66f, 0.68f, 0.66f);
        RenderSettings.ambientGroundColor = new Color(0.42f, 0.40f, 0.36f);
        var sun = SunLight();
        if (sun != null)
        {
            sun.color = new Color(1f, 0.957f, 0.839f);
            sun.intensity = 1.05f;
            sun.shadowStrength = 0.55f;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
        if (land != null) land.SetActive(false);
    }

    Light sunLight;
    Light SunLight()
    {
        if (sunLight != null) return sunLight;
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) return sunLight = l;
        return null;
    }

    void ShadowsApply()
    {
        QualitySettings.shadowDistance = Mathf.Max(shadowDistance, 1f);
        var sun = SunLight();
        if (sun != null) sun.shadows = shadowDistance > 0.5f ? LightShadows.Soft : LightShadows.None;
        if (OnQuest || vrOn) return;
        // (a phone's quality level draws them hard and coarse)
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        if (sun == null) return;
        sun.shadowCustomResolution = 4096;
        sun.shadowBias = 0.03f;
        sun.shadowNormalBias = 0.35f;
    }

    // ------------------------------------------------------------------ the materials
    // a colour, softly lit; `second`: what its pattern is mixed with (DeliriumSoft.shader's _Pattern)
    Material SoftMat(Color c, int pattern, Color second, float sheen)
    {
        var m = Mat(c);
        if (m.HasProperty("_Pattern"))
        {
            m.SetFloat("_Pattern", pattern);
            m.SetColor("_Color2", second);
            m.SetFloat("_Sheen", sheen);
        }
        return m;
    }

    void LookMaterials()
    {
        matBody = SoftMat(new Color(0.80f, 0.47f, 0.19f), 0, Color.white, 0.55f);
        matGround = SoftMat(Rgb(0x9c9184), 1, Rgb(0x83868f), 0.12f);
        matProp = SoftMat(Rgb(0xbcb09c), 2, Rgb(0xcdc3b1), 0.12f);
        matWallA = SoftMat(Rgb(0x5d82ad), 2, Rgb(0x7b9fc4), 0.12f);  // dusty blue: the orange men stand out on it
        matWallB = SoftMat(Rgb(0x56908c), 2, Rgb(0x74a99c), 0.12f);  // teal
        matWallC = SoftMat(Rgb(0xcb9f49), 2, Rgb(0xd9b468), 0.12f);  // mustard
        matWallD = SoftMat(Rgb(0x7f77a6), 2, Rgb(0x9991bb), 0.12f);  // lilac
        matTrim = SoftMat(Rgb(0xa06a55), 2, Rgb(0xb27d66), 0.10f);
        matLand = SoftMat(Rgb(0x64894f), 3, Rgb(0x86a25a), 0f);
        matTrees = SoftMat(Color.white, 0, Color.white, 0f);
        if (matTrees.HasProperty("_Tint")) matTrees.SetFloat("_Tint", 1f);
        if (matTrees.HasProperty("_Sway")) matTrees.SetFloat("_Sway", 0.9f);
    }

    // ------------------------------------------------------------------ the land round it: a meadow, hills, trees
    // (only to look at: no colliders; it goes with the floor when a map comes)
    static float LandHeight(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float up = Mathf.Clamp01((r - 78f) / 300f);
        float n = Mathf.PerlinNoise(x * 0.0085f + 40f, z * 0.0085f + 17f) * 0.68f + Mathf.PerlinNoise(x * 0.024f + 9f, z * 0.024f + 71f) * 0.32f;
        return -1.02f + Mathf.PerlinNoise(x * 0.05f + 3f, z * 0.05f + 5f) * 1.1f * Mathf.Clamp01((r - 60f) / 40f) + up * up * (3f - 2f * up) * (n * 92f - 14f);
    }

    void MakeLand(Transform with)
    {
        land = new GameObject("Land");
        var parts = new List<Vector3>(); var nrm = new List<Vector3>(); var tri = new List<int>();
        const int around = 96, out_ = 34;
        for (int i = 0; i <= out_; i++)
        {
            float k = i / (float)out_, r = Mathf.Lerp(30f, 620f, k * k * 0.75f + k * 0.25f);
            for (int j = 0; j <= around; j++)
            {
                float a = j * Mathf.PI * 2f / around, x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                parts.Add(new Vector3(x, LandHeight(x, z), z));
                const float e = 1.5f;
                nrm.Add(new Vector3(LandHeight(x - e, z) - LandHeight(x + e, z), 2f * e, LandHeight(x, z - e) - LandHeight(x, z + e)).normalized);
            }
        }
        for (int i = 0; i < out_; i++)
            for (int j = 0; j < around; j++)
            {
                int a = i * (around + 1) + j, b = a + around + 1;
                tri.Add(a); tri.Add(a + 1); tri.Add(b);
                tri.Add(a + 1); tri.Add(b + 1); tri.Add(b);
            }
        LandPiece("Meadow", parts, nrm, null, tri, matLand, false);

        var rnd = new System.Random(12);
        Func<float, float, float> R = (lo, hi) => lo + (hi - lo) * (float)rnd.NextDouble();
        var tp = new List<Vector3>(); var tn = new List<Vector3>(); var tc = new List<Color32>(); var tt = new List<int>();
        int made = 0;
        for (int tries = 0; tries < 900 && made < 150; tries++)
        {
            float a = R(0f, 6.283f), r = Mathf.Lerp(50f, 260f, Mathf.Pow(R(0f, 1f), 1.5f));
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (Mathf.Abs(x) < 43.5f && Mathf.Abs(z) < 43.5f) continue; // (the floor's corners reach that far)
            // in groves, open ground between
            if (Mathf.PerlinNoise(x * 0.021f + 5f, z * 0.021f + 31f) < 0.52f) continue;
            made++;
            var at = new Vector3(x, LandHeight(x, z) - 0.1f, z);
            float s = R(0.75f, 1.35f);
            int kind = made % 5, first = tp.Count;
            var trunk = Rgb(0x8a5f4a);
            Color leaf = kind == 0 ? Rgb(0xd9a75a) : kind == 1 ? Rgb(0x6fa35c) : kind == 2 ? Rgb(0x5b9468) : kind == 3 ? Rgb(0x88b25c) : Rgb(0x4f8a6a);
            leaf = Color.Lerp(leaf, Color.white, R(0f, 0.10f));
            if (kind == 2 || kind == 4)
            {
                // a pointed one: cones over one another
                Cone(tp, tn, tc, tt, at, 0.22f * s, 0.16f * s, 1.6f * s, trunk, 6);
                for (int q = 0; q < 3; q++)
                    Cone(tp, tn, tc, tt, at + Vector3.up * (1.2f + q * 1.55f) * s, (2.05f - q * 0.5f) * s, 0.02f, (2.6f - q * 0.25f) * s, Color.Lerp(leaf, Color.white, q * 0.05f), 9);
            }
            else
            {
                // a round one: a few balls
                Cone(tp, tn, tc, tt, at, 0.30f * s, 0.18f * s, 2.8f * s, trunk, 6);
                Ball(tp, tn, tc, tt, at + new Vector3(0f, 4.1f * s, 0f), 1.95f * s, leaf);
                Ball(tp, tn, tc, tt, at + new Vector3(R(0.9f, 1.4f) * s, R(3.0f, 3.6f) * s, R(-0.7f, 0.7f) * s), 1.30f * s, Color.Lerp(leaf, Color.black, 0.06f));
                Ball(tp, tn, tc, tt, at + new Vector3(-R(0.8f, 1.3f) * s, R(3.2f, 3.9f) * s, R(-0.9f, 0.9f) * s), 1.35f * s, leaf);
            }
            // (how much the wind moves it, in the colour's alpha: nothing at its foot, its top the most)
            for (int q = first; q < tp.Count; q++) { var tcq = tc[q]; tcq.a = (byte)(255f * Mathf.Clamp01((tp[q].y - at.y) / (6.5f * s))); tc[q] = tcq; }
        }
        // bushes and stones near the floor's edge
        for (int i = 0; i < 70; i++)
        {
            float a = R(0f, 6.283f), r = R(59f, 90f), x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            var at = new Vector3(x, LandHeight(x, z), z);
            int first = tp.Count;
            if (i % 3 == 0) Ball(tp, tn, tc, tt, at + Vector3.up * 0.05f, R(0.35f, 0.9f), Rgb(0xb7b0a8), 0.6f);
            else Ball(tp, tn, tc, tt, at + Vector3.up * 0.25f, R(0.6f, 1.15f), Color.Lerp(Rgb(0x6c9c58), Rgb(0x9cb860), R(0f, 1f)), 0.8f);
            for (int q = first; q < tp.Count; q++) { var tcq = tc[q]; tcq.a = (byte)(i % 3 == 0 ? 0 : 70); tc[q] = tcq; }
        }
        LandPiece("Trees", tp, tn, tc, tt, matTrees, true);
        MakeGrass(land.transform); // (FxAir.cs)
        if (with != null) land.transform.SetParent(with, true);
        land.SetActive(softLook);
    }

    void LandPiece(string name, List<Vector3> pos, List<Vector3> nrm, List<Color32> col, List<int> tri, Material mat, bool shadows)
    {
        var m = new Mesh { name = name };
        if (pos.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(pos);
        m.SetNormals(nrm);
        if (col != null) m.SetColors(col);
        m.SetTriangles(tri, 0);
        m.RecalculateBounds();
        var g = new GameObject(name);
        g.transform.SetParent(land.transform, false);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static void Cone(List<Vector3> pos, List<Vector3> nrm, List<Color32> col, List<int> tri, Vector3 at, float r0, float r1, float h, Color c, int sides)
    {
        int o = pos.Count;
        for (int j = 0; j <= sides; j++)
        {
            float a = j * Mathf.PI * 2f / sides;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var n = new Vector3(d.x, (r0 - r1) / h, d.z).normalized;
            pos.Add(at + d * r0); nrm.Add(n); col.Add(Color.Lerp(c, Color.black, 0.18f));
            pos.Add(at + d * r1 + Vector3.up * h); nrm.Add(n); col.Add(c);
        }
        for (int j = 0; j < sides; j++)
        {
            int a = o + j * 2;
            tri.Add(a); tri.Add(a + 1); tri.Add(a + 2);
            tri.Add(a + 2); tri.Add(a + 1); tri.Add(a + 3);
        }
    }

    // a ball, a little lumpy, darker underneath
    static void Ball(List<Vector3> pos, List<Vector3> nrm, List<Color32> col, List<int> tri, Vector3 at, float r, Color c, float flat = 0.9f)
    {
        const int up = 7, round = 10;
        int o = pos.Count;
        for (int i = 0; i <= up; i++)
        {
            float th = i * Mathf.PI / up;
            for (int j = 0; j <= round; j++)
            {
                float a = j * Mathf.PI * 2f / round;
                var n = new Vector3(Mathf.Sin(th) * Mathf.Cos(a), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(a));
                float lump = 1f + 0.10f * Mathf.Sin(n.x * 5f + at.x) * Mathf.Sin(n.z * 5f + at.z + n.y * 3f);
                pos.Add(at + new Vector3(n.x, n.y * flat, n.z) * (r * lump));
                nrm.Add(n);
                col.Add(Color.Lerp(c, Color.black, 0.26f * Mathf.Clamp01(0.45f - n.y * 0.6f)));
            }
        }
        for (int i = 0; i < up; i++)
            for (int j = 0; j < round; j++)
            {
                int a = o + i * (round + 1) + j, b = a + round + 1;
                tri.Add(a); tri.Add(a + 1); tri.Add(b);
                tri.Add(a + 1); tri.Add(b + 1); tri.Add(b);
            }
    }

    // ------------------------------------------------------------------ the picture
    Material postMat;
    RenderTexture finished;      // the view with all that done: what DrawView shows
    const int kGlowSteps = 6;
    readonly RenderTexture[] glow = new RenderTexture[kGlowSteps];
    static readonly int kIdGlow = Shader.PropertyToID("_Glow"), kIdShade = Shader.PropertyToID("_Shade"), kIdLens = Shader.PropertyToID("_Lens"), kIdStep = Shader.PropertyToID("_Step"),
        kIdGlowMuch = Shader.PropertyToID("_GlowMuch"), kIdShadeMuch = Shader.PropertyToID("_ShadeMuch"), kIdGrade = Shader.PropertyToID("_Grade");

    void PostMake()
    {
        if (postMat != null || OnQuest) return;
        var sh = Shader.Find("Hidden/Delirium/Post");
        if (sh == null || !sh.isSupported) { Debug.LogWarning("[Look] no Hidden/Delirium/Post shader"); return; }
        postMat = new Material(sh) { hideFlags = HideFlags.DontSave };
        AfterViewMake();
    }
    void AfterViewMake() { if (cam != null && cam.GetComponent<AfterView>() == null) cam.gameObject.AddComponent<AfterView>().G = this; }

    static RenderTextureFormat ViewFormat()
    {
        if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)) return RenderTextureFormat.RGB111110Float;
        return SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR) ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default;
    }

    void FreeFinished()
    {
        if (finished == null) return;
        finished.Release();
        Destroy(finished);
        finished = null;
    }

    /// The main camera has just drawn the view (AfterView).
    void Post()
    {
        if (!PostOn || view == null || cam.targetTexture != view) return;
        int w = view.width, h = view.height;
        int deep = GwDraws ? 24 : 0; // (a GMod HUD's stencil)
        if (finished == null || finished.width != w || finished.height != h || finished.depth != deep)
        {
            FreeFinished();
            finished = new RenderTexture(w, h, deep, RenderTextureFormat.ARGB32) { name = "Finished", filterMode = FilterMode.Bilinear };
            finished.Create();
        }
        var was = RenderTexture.active;
        // what shines
        var f = ViewFormat();
        int steps = 0;
        if (glowMuch > 0.01f)
        {
            int gw = w / 2, gh = h / 2;
            RenderTexture from = view;
            for (int i = 0; i < kGlowSteps && gh >= 8; i++, gw /= 2, gh /= 2)
            {
                glow[i] = RenderTexture.GetTemporary(gw, gh, 0, f);
                glow[i].filterMode = FilterMode.Bilinear;
                glow[i].wrapMode = TextureWrapMode.Clamp;
                Graphics.Blit(from, glow[i], postMat, i == 0 ? 0 : 1);
                from = glow[i];
                steps++;
            }
            for (int i = steps - 1; i > 0; i--) Graphics.Blit(glow[i], glow[i - 1], postMat, 2);
        }
        // the corners
        RenderTexture ao = null;
        if (cornerShade)
        {
            float up = Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f);
            postMat.SetVector(kIdLens, new Vector4(up * w / h, up, 0.5f / w, 0.5f / h));
            int aw = Mathf.Max(8, w / 2), ah = Mathf.Max(8, h / 2);
            var r8 = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            ao = RenderTexture.GetTemporary(aw, ah, 0, r8, RenderTextureReadWrite.Linear);
            var ao2 = RenderTexture.GetTemporary(aw, ah, 0, r8, RenderTextureReadWrite.Linear);
            ao.filterMode = ao2.filterMode = FilterMode.Bilinear;
            postMat.SetVector(kIdStep, new Vector4(1f / aw, 1f / ah, 0f, 0f));
            Graphics.Blit(Texture2D.whiteTexture, ao, postMat, 3);
            postMat.SetVector(kIdStep, new Vector4(1f / aw, 0f, 0f, 0f));
            Graphics.Blit(ao, ao2, postMat, 4);
            postMat.SetVector(kIdStep, new Vector4(0f, 1f / ah, 0f, 0f));
            Graphics.Blit(ao2, ao, postMat, 4);
            RenderTexture.ReleaseTemporary(ao2);
        }
        postMat.SetTexture(kIdGlow, steps > 0 ? (Texture)glow[0] : Texture2D.blackTexture);
        postMat.SetTexture(kIdShade, ao != null ? (Texture)ao : Texture2D.whiteTexture);
        postMat.SetFloat(kIdGlowMuch, steps > 0 ? glowMuch * 0.28f : 0f);
        postMat.SetFloat(kIdShadeMuch, ao != null ? 0.85f : 0f);
        postMat.SetFloat(kIdGrade, 1f);
        SlowPost(postMat); // (slow motion: FxSlow.cs)
        Graphics.Blit(view, finished, postMat, 5);
        for (int i = 0; i < steps; i++) { RenderTexture.ReleaseTemporary(glow[i]); glow[i] = null; }
        if (ao != null) RenderTexture.ReleaseTemporary(ao);
        RenderTexture.active = was;
    }

    class AfterView : MonoBehaviour
    {
        public Game G;
        void OnPostRender() { if (G == null) return; G.Post(); G.GwAfterView(); }
    }

    // ------------------------------------------------------------------ Settings
    void LookTab()
    {
        Head("Look");
        bool s = Tick(softLook, "Soft look");
        if (s != softLook) { softLook = s; LookApply(); LookSave(); }
        Info("Sky, warm light, haze, smooth edges, a glow and colours. Off: a plain sky and light.");
        if (!softLook) return;
        int hr = Grid(kHours, 3, hour);
        if (hr >= 0 && hr != hour) { hour = hr; LookApply(); LookSave(); }
        bool ai = Tick(airOn, "Wind: grass, leaves, specks");
        if (ai != airOn) { airOn = ai; if (grass != null) grass.SetActive(airOn); LookSave(); }
        if (vrOn) return;
        bool c = Tick(cornerShade, "Shade in the corners");
        if (c != cornerShade) { cornerShade = c; View(); LookSave(); }
        float g = Slide("Glow", Mathf.Round(glowMuch * 100f), 0f, 150f, "%") / 100f;
        if (Mathf.Abs(g - glowMuch) > 0.004f) { glowMuch = g; LookSave(); }
        int[] aa = { 1, 2, 4 };
        int pick = Grid(new[] { "Edges: raw", "Smooth 2x", "Smooth 4x" }, 3, Array.IndexOf(aa, smoothEdges));
        if (pick >= 0 && aa[pick] != smoothEdges) { smoothEdges = aa[pick]; View(); LookSave(); }
    }

    // after a change in Settings: the sky and light of whatever is loaded, and the view
    void LookApply()
    {
        if (lookEnv == null) SandboxLook();
        else MapLook(lookEnv);
        ShadowsApply();
        View();
    }
}
