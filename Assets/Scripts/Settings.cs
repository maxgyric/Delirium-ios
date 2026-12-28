// Settings: the picture's resolution (the 3D view drawn smaller and stretched to the screen; the buttons stay sharp),
// how far shadows reach, a frame-rate cap and an FPS counter. Kept between runs.
using UnityEngine;

public partial class Game
{
    const string kPrefUi = "delirium.uiZoom";
    float uiZoomPending = 1f;
    const string kPrefSprings = "delirium.springBones";
    const string kPrefScale = "delirium.renderScale", kPrefShadows = "delirium.shadowDistance", kPrefFps = "delirium.showFps", kPrefCap = "delirium.fpsCap";
    float renderScale = 1f, shadowDistance = 60f;
    bool showFps;
    int fpsCap = 60;
    float fpsSmooth;
    RenderTexture view;          // the 3D view at renderScale
    bool viewPost;               // (made for the soft look: brighter than white kept)
    Camera present;              // puts it on the screen

    // The view as a camera ray: a point on the screen (pixels) in the view's own pixels.
    Ray ViewRay(Vector2 screen)
    {
        float k = cam.targetTexture != null ? (float)cam.targetTexture.width / Mathf.Max(Screen.width, 1) : 1f;
        return cam.ScreenPointToRay(new Vector3(screen.x * k, screen.y * k, 0f));
    }

    void SettingsLoad()
    {
        renderScale = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefScale, 1f), 0.4f, 1f);
        shadowDistance = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefShadows, 60f), 0f, 150f);
        showFps = PlayerPrefs.GetInt(kPrefFps, 0) == 1;
        holdFps = PlayerPrefs.GetInt(kPrefHoldFps, 1) == 1;
        fpsCap = PlayerPrefs.GetInt(kPrefCap, 60);
        uiZoom = uiZoomPending = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefUi, 1f), 0.6f, 1.5f);
        SpringBones.Enabled = PlayerPrefs.GetInt(kPrefSprings, 1) == 1;
        blastLook = Mathf.Clamp(PlayerPrefs.GetInt(kPrefBlastLook, 1), 0, 3);
        blastFire = PlayerPrefs.GetInt(kPrefBlastFire, 1) == 1;
        DiveSettingsLoad();
        SettingsApply();
    }

    void SettingsSave()
    {
        PlayerPrefs.SetFloat(kPrefScale, renderScale);
        PlayerPrefs.SetFloat(kPrefShadows, shadowDistance);
        PlayerPrefs.SetInt(kPrefFps, showFps ? 1 : 0);
        PlayerPrefs.SetInt(kPrefHoldFps, holdFps ? 1 : 0);
        PlayerPrefs.SetInt(kPrefCap, fpsCap);
        PlayerPrefs.SetFloat(kPrefUi, uiZoomPending);
        PlayerPrefs.SetInt(kPrefSprings, SpringBones.Enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    void SettingsApply()
    {
        Application.targetFrameRate = fpsCap;
        QualitySettings.vSyncCount = 0; // the cap, not the screen's refresh, sets the pace
        // a phone's quality level bends skins by 2 bones a vertex: your own characters' (Mixamo: 4) look broken
        QualitySettings.skinWeights = SkinWeights.Unlimited;
        ShadowsApply(); // (Look.cs)
        View();
    }

    // The 3D view into a smaller texture when the scale is below 100%. A second camera only clears the screen; the
    // texture is put on it by OnGUI before the buttons (DrawView), so nothing can land on top of them (a camera's
    // OnRenderImage blit did on the iPhone: no buttons at all).
    void View()
    {
        if (cam == null) return;
        // (the soft look is done to the view once it's drawn, so it's drawn into a texture at any scale: Look.cs)
        bool post = PostOn;
        if (cornerShade && post) cam.depthTextureMode |= DepthTextureMode.Depth;
        else cam.depthTextureMode &= ~DepthTextureMode.Depth;
        if (!post) FreeFinished();
        if (ViewScale > 0.99f && !post && !GwDraws) // (a GMod weapon's drawing is put into the view's picture: GmodRender.cs)
        {
            cam.targetTexture = null;
            if (present != null) present.enabled = false;
            if (view != null) { view.Release(); Destroy(view); view = null; }
            return;
        }
        int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * ViewScale)), h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * ViewScale));
        int aa = post ? smoothEdges : Mathf.Max(1, QualitySettings.antiAliasing); // plain: the same smoothing the screen had
        var format = post ? ViewFormat() : RenderTextureFormat.Default;
        if (view == null || view.width != w || view.height != h || view.antiAliasing != aa || viewPost != post)
        {
            cam.targetTexture = null;
            if (view != null) { view.Release(); Destroy(view); }
            view = new RenderTexture(w, h, 24, format) { name = "View", filterMode = FilterMode.Bilinear };
            view.antiAliasing = aa;
            viewPost = post;
            view.Create();
        }
        cam.targetTexture = view;
        if (present == null)
        {
            var go = new GameObject("Present");
            DontDestroyOnLoad(go);
            present = go.AddComponent<Camera>();
            present.cullingMask = 0;               // draws nothing of its own
            present.clearFlags = CameraClearFlags.SolidColor;
            present.backgroundColor = Color.black;
            present.depth = cam.depth + 10;
        }
        present.enabled = true;
    }

    // First thing in OnGUI: the smaller 3D view stretched over the whole screen.
    void DrawView()
    {
        if (view == null || cam == null || cam.targetTexture != view || Event.current.type != EventType.Repaint) return;
        GUI.matrix = Matrix4x4.identity;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), viewPost && finished != null ? finished : view, ScaleMode.StretchToFill, false);
    }

    void SettingsUpdate()
    {
        // the cap is what's picked in Settings, always
        if (!vrOn && Application.targetFrameRate != fpsCap) Application.targetFrameRate = fpsCap;
        float dt = Time.unscaledDeltaTime;
        if (dt > 0f) fpsSmooth = fpsSmooth <= 0f ? 1f / dt : Mathf.Lerp(fpsSmooth, 1f / dt, 0.05f);
        PerfUpdate(); // (Perf.cs)
        if (uiZoomPending != uiZoom && Input.touchCount == 0 && !Input.GetMouseButton(0)) uiZoom = uiZoomPending;
        // a screen turned or resized: the view's texture follows
        if (view != null && (Mathf.Abs(view.width - Screen.width * ViewScale) > 2f || Mathf.Abs(view.height - Screen.height * ViewScale) > 2f)) View();
    }

    GUIStyle perfStyle;
    void FpsGui(float w)
    {
        if (!showFps) return;
        GUI.Label(new Rect(w - 96f, 60f, 88f, 24f), Mathf.RoundToInt(fpsSmooth) + " FPS", new GUIStyle(chip) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold });
        if (perfStyle == null) perfStyle = new GUIStyle(chip) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
        GUI.Label(new Rect(w - 268f, 88f, 260f, 20f), perfLine, perfStyle);
        GUI.Label(new Rect(w - 268f, 110f, 260f, 20f), perfLine2, perfStyle);
    }

    void SettingsTab()
    {
        LookTab(); // (Look.cs)
        if (!vrOn) FeelTab(); // (FxFeel.cs)

        Head("Picture");
        float s = Slide("Resolution", Mathf.Round(renderScale * 100f), 40f, 100f, "%") / 100f;
        if (Mathf.Abs(s - renderScale) > 0.004f) { renderScale = s; View(); SettingsSave(); }
        Info("Below 100% the 3D view is drawn smaller and stretched to the screen (the buttons stay sharp). On a phone 70% hardly shows and is much lighter.");
        float d = Slide("Shadows reach", Mathf.Round(shadowDistance), 0f, 150f, shadowDistance < 0.5f ? " (off)" : " m");
        if (Mathf.Abs(d - shadowDistance) > 0.5f) { shadowDistance = d; SettingsApply(); SettingsSave(); }
        Info("How far away shadows are still drawn. Less is lighter; 0 turns them off.");

        Head("Buttons");
        float z = Slide("Buttons size", Mathf.Round(uiZoomPending * 100f), 60f, 150f, "%") / 100f;
        if (Mathf.Abs(z - uiZoomPending) > 0.004f) { uiZoomPending = z; SettingsSave(); }
        Info("The menu, the sticks and every button. Takes effect when you let go.");
        if (GUILayout.Button("Buttons size: 100%", btn, GUILayout.Height(30f))) { uiZoomPending = 1f; SettingsSave(); }

        Head("Frame rate");
        int[] caps = { 30, 60, 120 };
        int pick = Grid(new[] { "30", "60", "120" }, 3, System.Array.IndexOf(caps, fpsCap));
        if (pick >= 0) { fpsCap = caps[pick]; SettingsApply(); SettingsSave(); }
        Info("The most frames a second it draws. 120 only on a 120 Hz screen (an iPhone Pro). The game keeps to it whatever the phone's heat; only iOS itself can go below it (Low Power Mode, or a very hot phone).");
        if (!vrOn && !OnQuest)
        {
            bool hold = Tick(holdFps, "Hold the frame rate");
            if (hold != holdFps) { holdFps = hold; SettingsSave(); }
            Info("When the phone can't draw that many frames, the 3D view is drawn a little smaller (never under 70% of the resolution above) till it can. The buttons stay sharp.");
        }
        bool f = Tick(showFps, "Show FPS");
        if (f != showFps) { showFps = f; SettingsSave(); }
        Info("And what a frame takes, in thousandths of a second: the processor, the graphics chip, and the game's three slowest parts.");

        Head("Characters");
        bool sp = Tick(SpringBones.Enabled, "Physics bones");
        if (sp != SpringBones.Enabled) { SpringBones.Enabled = sp; SettingsSave(); }
        Info("Hair, breasts, skirts, tails and accessories swing: a VRM's own spring bones, or a file's extra bones picked by name (hair, breast, skirt, tail, earring...).");

        DiveSettingsTab();

        Head("Sound");
        volume = Slide("Volume", volume, 0f, 1f);
    }
}
