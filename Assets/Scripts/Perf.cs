// What a frame costs, on the phone itself (Settings > Show FPS): the processor's part, the graphics chip's, and which of
// the game's own parts took the most of it; and the resolution that follows it (Settings > Hold the frame rate): when
// the graphics chip can't keep up with the cap, the 3D view is drawn a step smaller, and back up once there's room.
using System.Diagnostics;
using UnityEngine;

public partial class Game
{
    const string kPrefHoldFps = "delirium.holdFps";
    bool holdFps = true;
    float autoScale = 1f;               // of the resolution picked in Settings
    float ViewScale => renderScale * autoScale;
    const float kAutoLow = 0.7f;

    // ------------------------------------------------------------------ the parts' times
    enum Cost { Men, Blood, Hero, GMod, Hostiles, Effects, Ragdolls, Buttons, Other }
    readonly long[] partTicks = new long[(int)Cost.Other];
    readonly float[] partMs = new float[(int)Cost.Other]; // (smoothed)
    float cpuMs, gpuMs, renderMs;       // (smoothed; 0: not told)
    long partFrom;
    void PartStart() { partFrom = Stopwatch.GetTimestamp(); }
    // what's been done since the last call was `p`'s
    void PartEnd(Cost p)
    {
        long now = Stopwatch.GetTimestamp();
        partTicks[(int)p] += now - partFrom;
        partFrom = now;
    }

    readonly FrameTiming[] frameTimes = new FrameTiming[1];
    string perfLine = "", perfLine2 = "";
    float perfSaid;

    // (each frame) the last frame's times
    void PerfUpdate()
    {
        partTicks[(int)Cost.Ragdolls] += Delirium.Ragdoll.DeliriumRagdolls.SpentTicks;
        Delirium.Ragdoll.DeliriumRagdolls.SpentTicks = 0;
        float toMs = 1000f / Stopwatch.Frequency;
        for (int i = 0; i < partTicks.Length; i++) { partMs[i] = Mathf.Lerp(partMs[i], partTicks[i] * toMs, 0.08f); partTicks[i] = 0; }
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, frameTimes) > 0)
        {
            var t = frameTimes[0];
            if (t.gpuFrameTime > 0.0 && t.gpuFrameTime < 500.0) gpuMs = gpuMs <= 0f ? (float)t.gpuFrameTime : Mathf.Lerp(gpuMs, (float)t.gpuFrameTime, 0.08f);
            double main = t.cpuMainThreadFrameTime - t.cpuMainThreadPresentWaitTime;
            if (main > 0.0 && main < 500.0) cpuMs = cpuMs <= 0f ? (float)main : Mathf.Lerp(cpuMs, (float)main, 0.08f);
            if (t.cpuRenderThreadFrameTime > 0.0 && t.cpuRenderThreadFrameTime < 500.0) renderMs = Mathf.Lerp(renderMs, (float)t.cpuRenderThreadFrameTime, 0.08f);
        }
        AutoScale();
        if (!showFps || Time.unscaledTime < perfSaid) return;
        perfSaid = Time.unscaledTime + 0.4f;
        perfLine = "CPU " + Ms(cpuMs) + "  GPU " + Ms(gpuMs) + "  " + Mathf.RoundToInt(ViewScale * 100f) + "%";
        // the three that take the most
        int a = -1, b = -1, c = -1;
        for (int i = 0; i < partMs.Length; i++)
        {
            if (a < 0 || partMs[i] > partMs[a]) { c = b; b = a; a = i; }
            else if (b < 0 || partMs[i] > partMs[b]) { c = b; b = i; }
            else if (c < 0 || partMs[i] > partMs[c]) c = i;
        }
        perfLine2 = (Cost)a + " " + Ms(partMs[a]) + "  " + (Cost)b + " " + Ms(partMs[b]) + "  " + (Cost)c + " " + Ms(partMs[c]);
    }
    static string Ms(float v) => v <= 0f ? "?" : v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ the resolution that holds the frame rate
    float autoT, autoRest;              // this look's seconds; when it may next go up
    int autoFrames;
    float autoWas;                      // the frame rate before the last step down
    bool autoTried;
    void AutoScale()
    {
        if (!holdFps || vrOn || OnQuest)
        {
            if (autoScale != 1f) { autoScale = 1f; View(); }
            return;
        }
        if (paused || !running || browserOpen || Time.unscaledDeltaTime > 0.2f) { autoT = 0f; autoFrames = 0; return; } // (a load, a menu)
        autoT += Time.unscaledDeltaTime;
        autoFrames++;
        if (autoT < 0.8f) return;
        float fps = autoFrames / autoT, budget = 1000f / Mathf.Max(fpsCap, 1), now = Time.unscaledTime;
        autoT = 0f;
        autoFrames = 0;
        if (autoTried)
        {
            // did the step down help? if not, it isn't the picture that's slow: back, and leave it a while
            autoTried = false;
            if (fps < autoWas * 1.03f && fps < fpsCap * 0.9f && gpuMs <= 0f) { autoRest = now + 25f; AutoStep(0.1f); return; }
        }
        bool gpuSlow = gpuMs > 0f ? gpuMs > budget * 0.92f && gpuMs > cpuMs * 0.8f : now > autoRest;
        if (fps < fpsCap * 0.93f && gpuSlow && autoScale > kAutoLow + 0.01f)
        {
            autoWas = fps;
            autoTried = true;
            autoRest = now + 6f;
            AutoStep(-0.1f);
            return;
        }
        if (autoScale > 0.99f || now < autoRest || fps < fpsCap * 0.97f) return;
        // room for a step up? (its pixels grow with the square)
        float up = (autoScale + 0.1f) / autoScale;
        if (gpuMs > 0f && gpuMs * up * up > budget * 0.85f) return;
        autoRest = now + (gpuMs > 0f ? 4f : 15f);
        AutoStep(0.1f);
    }
    void AutoStep(float by)
    {
        autoScale = Mathf.Clamp(Mathf.Round((autoScale + by) * 10f) / 10f, kAutoLow, 1f);
        View();
    }
}
