// The weight of a hit: time holds for a few hundredths of a second as a blow lands, the camera gives, dust jumps off
// his clothes and sweat flies. And the camera's kick from shots, blasts and bodies coming down near you. Both can be
// turned off (Settings > Impact); never in VR.
using UnityEngine;

public partial class Game
{
    const string kPrefHold = "delirium.hitHold", kPrefShake = "delirium.shake";
    bool hitHold = true;
    float camShake = 1f;       // 0: none
    float holdUntil = -1f;     // unscaled: time's held till then
    float holdNext;
    float kickT;               // 0..1, dying away
    Vector3 kickPush, kickPushV; // a push of the view (pitch, yaw, roll in degrees) on a spring

    void FeelLoad()
    {
        hitHold = PlayerPrefs.GetInt(kPrefHold, 1) != 0;
        camShake = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefShake, 1f), 0f, 1.5f);
        slowLook = PlayerPrefs.GetInt(kPrefSlowLook, 1) != 0;
        killCam = Mathf.Clamp(PlayerPrefs.GetInt(kPrefKillCam, 2), 0, 2);
        grenFuse = Mathf.Clamp(PlayerPrefs.GetFloat(kPrefFuse, 3f), 1f, 6f);
        if (cam != null && cam.GetComponent<CamKick>() == null) cam.gameObject.AddComponent<CamKick>().G = this;
    }

    void FeelSave()
    {
        PlayerPrefs.SetInt(kPrefHold, hitHold ? 1 : 0);
        PlayerPrefs.SetFloat(kPrefShake, camShake);
        PlayerPrefs.SetInt(kPrefSlowLook, slowLook ? 1 : 0);
        PlayerPrefs.SetInt(kPrefKillCam, killCam);
        PlayerPrefs.Save();
    }

    // how fast time goes for the sounds (a held moment isn't slow motion)
    float SoundSpeed => holdUntil > 0f ? TimeWant : Time.timeScale;

    void Hold(float seconds)
    {
        if (!hitHold || vrOn || paused || TimeWant < 0.99f || Time.unscaledTime < holdNext) return;
        holdUntil = Time.unscaledTime + seconds;
        holdNext = holdUntil + 0.12f; // (a flurry isn't a slide show)
        Time.timeScale = 0.04f * speed;
    }

    void HoldEnd()
    {
        if (holdUntil < 0f) return;
        holdUntil = -1f;
        Time.timeScale = paused ? 0f : TimeWant;
    }

    // the camera shaken by something at `at` felt within `reach` metres
    void Kick(Vector3 at, float much, float reach)
    {
        if (cam == null) return;
        float near = 1f - Mathf.Clamp01(Vector3.Distance(cam.transform.position, at) / reach);
        kickT = Mathf.Clamp01(Mathf.Max(kickT, much * near) + much * near * 0.35f);
    }

    // the view pushed the way `dir` goes, `deg` degrees at most; it swings back
    void KickPush(Vector3 dir, float deg)
    {
        if (cam == null) return;
        Vector3 l = cam.transform.InverseTransformDirection(dir.normalized);
        kickPushV += new Vector3(-l.y * 0.8f - Mathf.Abs(l.z) * 0.35f, l.x, -l.x * 0.7f) * (deg * 26f);
    }

    // a fist (or a foot) on him. `power` 0..1; `felt`: by you or on you, so the moment's held and the view pushed
    void FxStruck(Man m, Vector3 at, Vector3 dir, float power, bool felt)
    {
        FxMake();
        if (cam == null) return;
        dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : cam.transform.forward;
        if ((cam.transform.position - at).sqrMagnitude < 30f * 30f)
        {
            float lit = SunAt(at + Vector3.up * 0.1f);
            Vector3 far = at - Vector3.up * 50f;
            // off his clothes: a quick flat puff round the fist, and what's knocked on past it
            var dust = new Color(0.80f, 0.76f, 0.71f, Mathf.Lerp(0.13f, 0.22f, power));
            Vector3 x = Vector3.Cross(dir, Vector3.up).normalized, y = Vector3.Cross(x, dir);
            int n = OnQuest ? 3 : 6;
            for (int i = 0; i < n; i++)
            {
                float th = (i + Random.value) * 6.283f / n, s = Random.Range(0.16f, 0.30f) * Mathf.Lerp(0.8f, 1.35f, power);
                PuffAdd(at, (x * Mathf.Cos(th) + y * Mathf.Sin(th)) * Random.Range(0.9f, 1.8f) + dir * 0.3f, s * 0.25f, s, Random.Range(0.3f, 0.55f), dust, far, Vector3.up, lit, 6f, 0f, Random.Range(16f, 28f));
            }
            float b = Mathf.Lerp(0.24f, 0.42f, power);
            dust.a *= 0.8f;
            PuffAdd(at + dir * 0.08f, dir * Mathf.Lerp(0.9f, 2f, power), b * 0.4f, b, 0.75f, dust, far, Vector3.up, lit, 4f, 0.05f, 20f);
            // sweat and spit off a face, less off the rest of him
            Transform head = m?.Body != null ? m.Body.Bone("Head") : null;
            bool face = head != null && (head.position - at).sqrMagnitude < 0.09f;
            int wet = Mathf.RoundToInt((face ? 16 : 6) * Mathf.Lerp(0.6f, 1.3f, power) * (OnQuest ? 0.5f : 1f));
            if (fx.Sweat != null)
                for (int i = 0; i < wet; i++)
                    Emit(fx.Sweat, P(at + Rnd(0.03f), (dir + Vector3.up * 0.35f + Rnd(0.55f)) * Random.Range(0.9f, 4.4f), Random.Range(0.004f, 0.010f), Random.Range(0.35f, 0.8f), new Color(0.95f, 0.98f, 1f, 0.85f)));
        }
        if (!felt) return;
        Hold(Mathf.Lerp(0.045f, 0.095f, power));
        Kick(at, Mathf.Lerp(0.16f, 0.4f, power), 14f);
        KickPush(dir, Mathf.Lerp(0.7f, 1.9f, power));
    }

    // (each frame, in real time)
    void FeelUpdate()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (holdUntil > 0f && Time.unscaledTime >= holdUntil) HoldEnd();
        SlowUpdate(dt); // (FxSlow.cs)
        kickT = Mathf.Max(0f, kickT - dt * 1.9f);
        // (small steps: a stiff spring at 30 frames a second)
        for (int i = 0; i < 4; i++)
        {
            float h = dt / 4f;
            kickPushV += (-kickPush * 420f - kickPushV * 26f) * h;
            kickPush += kickPushV * h;
        }
    }

    void FeelTab()
    {
        Head("Impact");
        bool h = Tick(hitHold, "A moment held on a hit");
        if (h != hitHold) { hitHold = h; HoldEnd(); FeelSave(); }
        float s = Slide("Camera shake", Mathf.Round(camShake * 100f), 0f, 150f, camShake < 0.005f ? " (off)" : "%") / 100f;
        if (Mathf.Abs(s - camShake) > 0.004f) { camShake = s; FeelSave(); }
        bool sl = Tick(slowLook, "Slow motion's own look");
        if (sl != slowLook) { slowLook = sl; FeelSave(); }
        KillCamTab(); // (FxKillCam.cs)
        Info("Shots, blows, blasts and falls near you shake the view a little. The aim isn't moved by it.");
    }

    // the view moved only while it's drawn (aiming, picking, the buttons: all by the camera where it really is)
    public class CamKick : MonoBehaviour
    {
        public Game G;
        Vector3 p;
        Quaternion q;
        bool moved;

        void OnPreCull()
        {
            moved = false;
            if (G == null || G.vrOn || G.camShake <= 0f || G.paused) return;
            float t = G.kickT * G.kickT, k = G.camShake;
            if (t < 1e-4f && G.kickPush.sqrMagnitude < 1e-5f) return;
            p = transform.localPosition;
            q = transform.localRotation;
            moved = true;
            float s = Time.unscaledTime * 21f;
            var turn = G.kickPush * k + new Vector3(N(s, 1f), N(s, 2f), N(s, 3f) * 1.3f) * (t * k * 2.4f);
            transform.localRotation = q * Quaternion.Euler(Vector3.ClampMagnitude(turn, 5f));
            transform.localPosition = p + q * new Vector3(N(s, 4f), N(s, 5f), 0f) * (t * k * 0.05f);
        }

        void OnPostRender()
        {
            if (!moved) return;
            moved = false;
            transform.localPosition = p;
            transform.localRotation = q;
        }

        static float N(float t, float row) => Mathf.PerlinNoise(t, row * 7.3f) * 2f - 1f;
    }

    // ------------------------------------------------------------------ all of it gone (Reset)
    void FxClean()
    {
        grenades.Clear();
        firePools.Clear();  // (the molotovs' fires: Molotov.cs)
        GrenStop();     // (Grenade.cs)
        KcEnd();        // (the bullet's camera: FxKillCam.cs)
        HoldEnd();
        kickT = 0f;
        kickPush = kickPushV = Vector3.zero;
        wounds.Clear();
        fallTrack.Clear();  // (stood up from a fall: not a landing)
        trails.Clear();
        FxClearMarks();     // blood and bullet marks on the map, what's flying and pouring
        puffs.Clear();
        bits.Clear();
        gunFlashes.Clear();
        burnt.Clear();
        wakes.Clear();
        skids.Clear();
        foreach (var l in skidLines) l.On = false;
        barrelHeat = gunGlow = 0f;
        if (fx != null)
            foreach (var ps in new[] { fx.Mist, fx.Drops, fx.Micro, fx.Sparks, fx.Dust, fx.Flash, fx.Tracer, fx.Splash, fx.Sweat })
                if (ps != null) { ps.Clear(true); ps.Play(); }
        foreach (var m in men) GoreClear(m); // whole and clean again
    }
}
