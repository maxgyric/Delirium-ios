// The sandbox's sounds, made in code (no sound files): steps, a jump, a landing, a body hitting something, each
// gun's shot, a punch, a blast. Played flat (2D) through a few sources, quieter with distance from the camera.
// GTA IV's own take their place once your game's audio files are read (GtaSounds.cs).
using System;
using Delirium.Ragdoll;
using UnityEngine;

public partial class Game
{
    enum Sfx { Step, Jump, Land, Impact, Punch, Boom, Pistol, Deagle, Smg, Ak47, Shotgun, Sniper, Squirt, Splash, Case, Ping, Scrape, SlowIn, SlowOut, Bullet, Pin, Clunk, Glass, Fireball, Flick, Count }

    AudioClip[] sfx;
    AudioSource[] voices;
    int voice;
    float volume = 1f;
    const int kRate = 44100;

    void SoundsInit()
    {
        if (sfx != null) return;
        var rng = new System.Random(7);
        sfx = new AudioClip[(int)Sfx.Count];
        //                         seconds  thump Hz  thump  noise  noise's decay  noise's cut  thump's decay
        sfx[(int)Sfx.Step] = Make("step", rng, 0.09f, 95f, 0.5f, 0.45f, 0.018f, 0.25f, 0.03f);
        sfx[(int)Sfx.Land] = Make("land", rng, 0.22f, 70f, 0.9f, 0.5f, 0.03f, 0.18f, 0.06f);
        sfx[(int)Sfx.Impact] = Make("impact", rng, 0.28f, 58f, 1f, 0.55f, 0.035f, 0.14f, 0.08f);
        sfx[(int)Sfx.Punch] = Make("punch", rng, 0.12f, 130f, 0.7f, 0.8f, 0.02f, 0.4f, 0.03f);
        sfx[(int)Sfx.Boom] = Make("boom", rng, 1.4f, 42f, 1f, 1f, 0.3f, 0.06f, 0.35f);
        sfx[(int)Sfx.Pistol] = Make("pistol", rng, 0.3f, 170f, 0.6f, 1f, 0.035f, 0.75f, 0.04f);
        sfx[(int)Sfx.Deagle] = Make("deagle", rng, 0.42f, 120f, 0.9f, 1f, 0.055f, 0.6f, 0.06f);
        sfx[(int)Sfx.Smg] = Make("smg", rng, 0.18f, 200f, 0.5f, 0.9f, 0.022f, 0.85f, 0.025f);
        sfx[(int)Sfx.Ak47] = Make("ak47", rng, 0.3f, 130f, 0.8f, 1f, 0.04f, 0.65f, 0.045f);
        sfx[(int)Sfx.Shotgun] = Make("shotgun", rng, 0.7f, 80f, 1f, 1f, 0.11f, 0.4f, 0.1f);
        sfx[(int)Sfx.Sniper] = Make("sniper", rng, 0.9f, 95f, 1f, 1f, 0.09f, 0.55f, 0.16f);
        sfx[(int)Sfx.Jump] = Whoosh("jump", rng, 0.2f);
        sfx[(int)Sfx.Splash] = Make("splash", rng, 0.75f, 55f, 0.35f, 1f, 0.2f, 0.45f, 0.05f);
        sfx[(int)Sfx.Case] = Ring("case", rng, 0.22f, new[] { 4100f, 6350f, 8900f, 11800f }, 0.045f, 0.25f);
        sfx[(int)Sfx.Ping] = Ring("ping", rng, 0.5f, new[] { 1250f, 2310f, 3720f, 5480f, 7900f }, 0.11f, 0.8f);
        sfx[(int)Sfx.Scrape] = Ring("scrape", rng, 0.24f, new[] { 910f, 1730f, 2890f, 4410f }, 0.12f, 0f, 0.9f);
        sfx[(int)Sfx.SlowIn] = Sweep("slow in", rng, 0.75f, 330f, 46f);
        sfx[(int)Sfx.Bullet] = Flyby("bullet", rng, 1.45f);
        sfx[(int)Sfx.Pin] = Ring("pin", rng, 0.16f, new[] { 2650f, 4380f, 7120f }, 0.03f, 0.9f);
        sfx[(int)Sfx.Clunk] = Ring("clunk", rng, 0.24f, new[] { 640f, 1180f, 2060f, 3350f }, 0.035f, 1.3f);
        sfx[(int)Sfx.SlowOut] = Sweep("slow out", rng, 0.4f, 60f, 300f);
        // a bottle breaking: bright tones that don't fit, gone fast, on a sharp tick and the shards' grit
        sfx[(int)Sfx.Glass] = Ring("glass", rng, 0.5f, new[] { 2870f, 4330f, 5790f, 7260f, 9130f, 11480f }, 0.07f, 1.6f, 0.35f);
        // the fuel catching: a soft low whump under a long rush of air
        sfx[(int)Sfx.Fireball] = Make("fireball", rng, 1.3f, 46f, 0.55f, 1f, 0.42f, 0.10f, 0.16f);
        // a lighter's wheel to the rag
        sfx[(int)Sfx.Flick] = Ring("flick", rng, 0.12f, new[] { 3300f, 5150f, 7700f }, 0.012f, 1.8f, 0.5f);
        // (the spurt you gave: Resources/BloodSquirt.wav; else a made-up one)
        sfx[(int)Sfx.Squirt] = Resources.Load<AudioClip>("BloodSquirt") ?? Squirt("squirt", rng, 0.3f);
        var go = new GameObject("Sounds");
        DontDestroyOnLoad(go);
        voices = new AudioSource[32]; // a GTA IV gunshot is half a dozen waves at once
        for (int i = 0; i < voices.Length; i++)
        {
            voices[i] = go.AddComponent<AudioSource>();
            voices[i].playOnAwake = false;
            voices[i].spatialBlend = 0f;
        }
    }

    // A knock: a low thump sliding down in pitch under a burst of noise (the noise's cut: 1 bright, 0.05 dull).
    static AudioClip Make(string name, System.Random rng, float seconds, float hz, float thump, float noise, float noiseDecay, float cut, float thumpDecay)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float low = 0f, phase = 0f, peak = 1e-6f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)kRate;
            low += cut * ((float)(rng.NextDouble() * 2.0 - 1.0) - low); // one-pole low pass
            phase += 2f * Mathf.PI * hz * (0.45f + 0.55f * Mathf.Exp(-t / (thumpDecay * 1.5f))) / kRate;
            float v = thump * Mathf.Sin(phase) * Mathf.Exp(-t / thumpDecay) + noise * low * Mathf.Exp(-t / noiseDecay);
            v *= Mathf.Clamp01(i / 40f) * Mathf.Clamp01((n - i) / 400f); // no click at either end
            data[i] = v;
            peak = Mathf.Max(peak, Mathf.Abs(v));
        }
        for (int i = 0; i < n; i++) data[i] *= 0.9f / peak;
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // A spurt: a wet hiss that opens and closes (noise through a low pass that brightens then dulls), a little
    // gurgle on it.
    static AudioClip Squirt(string name, System.Random rng, float seconds)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float low = 0f, low2 = 0f, peak = 1e-6f, gurgle = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n;
            float cut = 0.04f + 0.35f * Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.6f));
            low += cut * ((float)(rng.NextDouble() * 2.0 - 1.0) - low);
            low2 += 0.5f * (low - low2);
            if (i % 180 == 0) gurgle = 0.6f + 0.4f * (float)rng.NextDouble();
            float env = Mathf.Min(1f, k * 18f) * Mathf.Pow(1f - k, 1.6f);
            float v = low2 * env * gurgle * (1f + 0.35f * Mathf.Sin(i * 2f * Mathf.PI * 32f / kRate));
            data[i] = v;
            peak = Mathf.Max(peak, Mathf.Abs(v));
        }
        for (int i = 0; i < n; i++) data[i] *= 0.8f / peak;
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Struck metal: tones that don't fit one another, the higher the sooner gone, a tick at the start.
    static AudioClip Ring(string name, System.Random rng, float seconds, float[] hz, float decay, float tick, float grit = 0f)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float peak = 1e-6f, low = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)kRate, v = tick * (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.004f);
            for (int k = 0; k < hz.Length; k++) v += Mathf.Sin(2f * Mathf.PI * hz[k] * t + k) * Mathf.Exp(-t / (decay * (1f - 0.13f * k))) / (1f + 0.6f * k);
            // (dragged, not struck: the tones shaken by noise)
            if (grit > 0f) { low += 0.35f * ((float)(rng.NextDouble() * 2.0 - 1.0) - low); v = Mathf.Lerp(v, (0.35f * v + 2.2f * low) * Mathf.Sin(Mathf.PI * i / n), grit); }
            v *= Mathf.Clamp01(i / 12f) * Mathf.Clamp01((n - i) / 400f);
            data[i] = v;
            peak = Mathf.Max(peak, Mathf.Abs(v));
        }
        for (int i = 0; i < n; i++) data[i] *= 0.8f / peak;
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Time bending: a soft low tone sliding from one pitch to another under a breath of air.
    static AudioClip Sweep(string name, System.Random rng, float seconds, float from, float to)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float low = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n, hz = from * Mathf.Pow(to / from, Mathf.Sqrt(k));
            phase += 2f * Mathf.PI * hz / kRate;
            low += (0.02f + 0.10f * hz / 330f) * ((float)(rng.NextDouble() * 2.0 - 1.0) - low);
            data[i] = (Mathf.Sin(phase) * 0.5f + Mathf.Sin(phase * 0.5f) * 0.3f + low * 1.1f) * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.55f)), 1.5f) * 0.8f;
        }
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // A bullet ridden: a low rush with a turning flutter in it, rising a little till it's there.
    static AudioClip Flyby(string name, System.Random rng, float seconds)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float low = 0f, low2 = 0f, phase = 0f, turn = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n, hz = Mathf.Lerp(72f, 128f, k * k);
            phase += 2f * Mathf.PI * hz / kRate;
            turn += 2f * Mathf.PI * Mathf.Lerp(13f, 24f, k) / kRate;
            low += (0.05f + 0.12f * k) * ((float)(rng.NextDouble() * 2.0 - 1.0) - low);
            low2 += 0.35f * (low - low2);
            float env = Mathf.Clamp01(k * 14f) * Mathf.Clamp01((1f - k) * 22f) * Mathf.Lerp(0.55f, 1f, k);
            data[i] = Mathf.Clamp((low2 * 1.9f * (0.72f + 0.28f * Mathf.Sin(turn)) + Mathf.Sin(phase) * 0.16f + Mathf.Sin(phase * 1.503f) * 0.07f) * env, -0.95f, 0.95f);
        }
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Air: soft noise swelling and fading.
    static AudioClip Whoosh(string name, System.Random rng, float seconds)
    {
        int n = (int)(seconds * kRate);
        var data = new float[n];
        float low = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n;
            low += (0.08f + 0.25f * k) * ((float)(rng.NextDouble() * 2.0 - 1.0) - low);
            data[i] = low * Mathf.Sin(Mathf.PI * k) * 1.6f;
        }
        var clip = AudioClip.Create(name, n, 1, kRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void Play(Sfx what, Vector3 at, float loud = 1f)
    {
        if (what == Sfx.Land) FxLanded(at, loud); // (the dust of it: FxDust.cs)
        if (sfx == null || cam == null || volume <= 0f) return;
        float far = Vector3.Distance(Ear, at);
        float v = volume * loud / (1f + far * 0.09f);
        if (v < 0.01f) return;
        var s = voices[voice];
        voice = (voice + 1) % voices.Length;
        // a little off in pitch each time; lower in slow motion
        float pitch = UnityEngine.Random.Range(0.96f, 1.04f) * (SoundSpeed < 0.99f ? Mathf.Lerp(0.55f, 1f, SoundSpeed) : 1f);
        if (PlayGta(what, v, pitch)) return; // the game's own, when your GTA IV's audio files are there
        s.pitch = pitch * UnityEngine.Random.Range(0.96f, 1.04f);
        s.PlayOneShot(sfx[(int)what], Mathf.Clamp01(v));
    }

    void PlayGun(Vector3 at) => PlayGunOf(kGuns[weapon % kGuns.Length], at);

    void PlayGunOf(Gun gun, Vector3 at)
    {
        Sfx s;
        switch (gun.Name)
        {
            case "pistol": s = Sfx.Pistol; break;
            case "deagle": s = Sfx.Deagle; break;
            case "smg": s = Sfx.Smg; break;
            case "ak47": s = Sfx.Ak47; break;
            case "shotgun": s = Sfx.Shotgun; break;
            default: s = Sfx.Sniper; break;
        }
        Play(s, at, 1f);
    }

    // A ragdoll's body meeting the world (not its own parts: an arm swinging onto its chest in the air is no hit),
    // from its parts' own speeds: a step is a foot coming down while he's on his feet (staggering, balancing); a
    // hit is a part that was off the world a moment landing on it fast. Not every touch: rolling and sliding keep
    // parts flickering on and off the ground, so a part sounds only after a fifth of a second off it, and the body
    // at most every quarter second, louder the faster the part came in.
    void Contacts(Man m, DeliriumRagdolls.DollState st)
    {
        var now = st.Contacts;
        if (now == null || st.PartSpeed == null) return;
        var tr = TrailOf(m); // (for the dust he drags: FxDust.cs)
        tr.Touch = now;
        tr.Upright = !st.Fallen;
        tr.Wet = st.InWater;
        tr.StAt = Time.frameCount;
        if (m.Touch == null || m.Touch.Length != now.Length || m.TouchedAt == null)
        {
            m.Touch = (int[])now.Clone(); // the first look: nothing new
            m.TouchedAt = new float[now.Length];
            for (int k = 0; k < now.Length; k++) m.TouchedAt[k] = Time.time;
            return;
        }
        bool upright = !st.Fallen && (st.Balancing || st.Stance.HasValue);
        float hit = 0f;
        int hitBy = 0;
        Vector3 at = m.Body.Hips.position;
        for (int k = 0; k < now.Length; k++)
        {
            bool on = now[k] != 0, was = m.Touch[k] != 0;
            float away = Time.time - m.TouchedAt[k];
            if (on) m.TouchedAt[k] = Time.time;
            m.Touch[k] = now[k];
            if (!on || was) continue;
            float speed = k < st.PartSpeed.Length ? st.PartSpeed[k] : 0f;
            bool foot = k == 3 || k == 6;
            if (foot && upright)
            {
                if (away > 0.12f && Time.time - m.StepAt > 0.16f && speed > 0.3f)
                {
                    Play(Sfx.Step, at, Mathf.Clamp(speed / 3f, 0.35f, 0.8f));
                    m.StepAt = Time.time;
                }
                continue;
            }
            if (away > 0.2f && speed > 2.2f && speed > hit) { hit = speed; hitBy = k; }
        }
        if (hit > 0f && !st.InWater) BodyFell(m, hitBy, hit, st.Velocity); // (dust: FxDust.cs)
        if (hit > 0f && Time.time - m.SfxAt > 0.25f)
        {
            Play(Sfx.Impact, at, Mathf.Clamp((hit - 1.5f) / 6f, 0.2f, 1f));
            m.SfxAt = Time.time;
        }
    }
}
