// Slow motion made to be looked at: time eases into it instead of snapping, a ring runs out over the view as it takes,
// the edges go quiet and cool, and the air stays bent for a moment where a bullet has gone through it (all of it in the
// last pass of Resources/DeliriumPost.shader).
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    const string kPrefSlowLook = "delirium.slowLook";
    bool slowLook = true;
    float slowK;              // 0 real time .. 1 slow, eased (real time)
    float slowPulse;          // 0: none, else 0..1 on its way out
    bool slowWas;
    struct Wake { public Vector3 A, B; public float Born; }
    readonly List<Wake> wakes = new List<Wake>();
    const int kWakes = 6;
    readonly Vector4[] wakeA = new Vector4[kWakes], wakeB = new Vector4[kWakes], wakeC = new Vector4[kWakes];
    static readonly int kIdSlow = Shader.PropertyToID("_Slow"), kIdPulse = Shader.PropertyToID("_Pulse"), kIdWakeA = Shader.PropertyToID("_WakeA"), kIdWakeB = Shader.PropertyToID("_WakeB"), kIdWakeC = Shader.PropertyToID("_WakeC");

    // (each frame, in real time: after a held hit is let go)
    void SlowUpdate(float dt)
    {
        // time goes to its new speed over a quarter of a second
        if (!paused && holdUntil < 0f && !vrOn && Mathf.Abs(Time.timeScale - TimeWant) > 0.001f)
        {
            float want = TimeWant, t = Mathf.Lerp(Time.timeScale, want, 1f - Mathf.Exp(-dt * 11f));
            Time.timeScale = Mathf.Abs(t - want) < 0.012f ? want : t;
        }
        bool slow = TimeWant < 0.99f && !vrOn;
        if (slow != slowWas)
        {
            slowWas = slow;
            if (slowLook && running) { slowPulse = slow ? 0.001f : 0f; Play(slow ? Sfx.SlowIn : Sfx.SlowOut, Ear, 0.45f); }
        }
        slowK = Mathf.MoveTowards(slowK, slow && slowLook ? Mathf.Clamp01((1f - TimeWant) * 1.5f) : 0f, dt * 2.6f);
        if (slowPulse > 0f) { slowPulse += dt * 1.7f; if (slowPulse >= 1f) slowPulse = 0f; }
        for (int i = wakes.Count - 1; i >= 0; i--) if (Time.time - wakes[i].Born > 0.3f) wakes.RemoveAt(i);
    }

    // a bullet's way through the air
    void WakeAdd(Vector3 a, Vector3 b)
    {
        if (slowK < 0.1f) return;
        // (from a little past the muzzle: the gun itself isn't bent)
        Vector3 d = b - a;
        if (d.magnitude < 1.4f) return;
        a += d.normalized * 0.6f;
        if (wakes.Count >= kWakes) wakes.RemoveAt(0);
        wakes.Add(new Wake { A = a, B = b, Born = Time.time });
    }

    // onto the last pass
    void SlowPost(Material m)
    {
        float k = Mathf.SmoothStep(0f, 1f, slowK);
        m.SetFloat(kIdSlow, slowPulse > 0f ? Mathf.Max(k, 0.002f) : k);
        if (k <= 0f && slowPulse <= 0f) return;
        m.SetFloat(kIdPulse, slowPulse);
        var c = cam.transform;
        float up = 0.5f / Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f), across = up / Mathf.Max(cam.aspect, 0.01f);
        for (int i = 0; i < kWakes; i++)
        {
            wakeC[i] = Vector4.zero;
            if (i >= wakes.Count) continue;
            var w = wakes[i];
            float age = Time.time - w.Born, wide = 0.07f + 0.62f * Mathf.Sqrt(age);
            Vector3 a = c.InverseTransformPoint(w.A), b = c.InverseTransformPoint(w.B);
            // what's behind the eye is cut off
            const float near = 0.35f;
            if (a.z < near && b.z < near) continue;
            if (a.z < near) a = Vector3.Lerp(a, b, (near - a.z) / (b.z - a.z));
            else if (b.z < near) b = Vector3.Lerp(b, a, (near - b.z) / (a.z - b.z));
            wakeA[i] = new Vector4(0.5f + a.x / a.z * across, 0.5f + a.y / a.z * up, wide / a.z * up, 1f / a.z);
            wakeB[i] = new Vector4(0.5f + b.x / b.z * across, 0.5f + b.y / b.z * up, wide / b.z * up, 1f / b.z);
            wakeC[i] = new Vector4(k * 1.35f * Mathf.Clamp01(1f - age / 0.3f), age, (b - a).magnitude, 0f);
        }
        m.SetVectorArray(kIdWakeA, wakeA);
        m.SetVectorArray(kIdWakeB, wakeB);
        m.SetVectorArray(kIdWakeC, wakeC);
    }
}
