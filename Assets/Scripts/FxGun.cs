// A shot at the gun's end: a flash of burning gas you can walk round (Resources/Fx/DeliriumGunFlash.shader), its shape
// by the gun; the light it throws on whatever's near and on its own smoke; smoke pushed out ahead, and a thread of it
// off the hot barrel after; the case out of the side (FxBits.cs).
using System.Collections.Generic;
using UnityEngine;

public partial class Game
{
    class GunFlash { public Vector3 At, Fwd; public float Born, Life, Long, Wide, Kind, Seed, Roll; }
    readonly List<GunFlash> gunFlashes = new List<GunFlash>();
    Material flashMat;
    Mesh flashBox;
    MaterialPropertyBlock flashBlock;
    bool flashTried;
    float gunGlow;           // the flash's light on smoke, dying away
    Vector3 gunGlowAt;
    // the hot barrel: smokes on a while after the last shot
    float barrelHeat, barrelNext;
    Vector3 barrelAt;

    bool FlashReady()
    {
        if (flashTried) return flashMat != null;
        flashTried = true;
        var sh = Shader.Find("Hidden/Delirium/GunFlash");
        var n = Resources.Load<Texture2D>("Blood/BloodNoise");
        if (sh == null || n == null) { Debug.LogWarning("[Fx] no gun flash shader"); return false; }
        flashMat = new Material(sh);
        flashMat.SetTexture("_Noise", n);
        flashMat.SetFloat("_Steps", OnQuest ? 9f : 18f);
        flashBlock = new MaterialPropertyBlock();
        flashBox = new Mesh { name = "flash" };
        var v = new Vector3[8];
        for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, i >> 2);
        flashBox.vertices = v;
        flashBox.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
        flashBox.RecalculateBounds();
        return true;
    }

    // the muzzle: `fwd` the barrel, `side` where the shells go
    void FxMuzzle(Vector3 at, Vector3 fwd, Vector3 side, Gun gun)
    {
        FxMake();
        if (fx.Flash == null) return;
        fxMuzzlePos = at;
        fxMuzzleFrame = Time.frameCount;
        fwd.Normalize();
        float kind = gun.Pellets ? 2f : gun.Name == "sniper" ? 3f : gun.Name == "ak47" || gun.Name == "smg" ? 1f : 0f;
        float big = gun.Pellets ? 1.35f : gun.Name == "sniper" ? 1.5f : gun.Name == "deagle" ? 1.3f : gun.Name == "ak47" ? 1.15f : gun.Name == "smg" ? 0.8f : 0.85f;
        big *= Random.Range(0.82f, 1.15f);
        if (FlashReady())
        {
            if (gunFlashes.Count > 8) gunFlashes.RemoveAt(0);
            gunFlashes.Add(new GunFlash
            {
                At = at, Fwd = fwd, Born = Time.time, Life = gun.Pellets || gun.Name == "sniper" ? 0.075f : 0.055f, Kind = kind, Seed = Random.value, Roll = Random.Range(0f, 360f),
                Long = (kind == 2f ? 0.74f : kind == 3f ? 0.74f : kind == 1f ? 0.56f : 0.48f) * big, Wide = (kind == 2f ? 0.29f : kind == 3f ? 0.40f : kind == 1f ? 0.29f : 0.24f) * big,
            });
        }
        else Emit(fx.Flash, P(at + fwd * 0.05f, fwd * 0.4f, 0.2f * big, 0.05f, kSpark));
        // grains still burning
        int grains = OnQuest ? 2 : gun.Pellets ? 9 : 4;
        for (int i = 0; i < grains; i++)
            Emit(fx.Sparks, P(at + fwd * 0.05f, (fwd + Rnd(gun.Pellets ? 0.3f : 0.2f)) * Random.Range(5f, 14f), Random.Range(0.005f, 0.009f), Random.Range(0.05f, 0.16f), kSpark));
        // the smoke pushed out ahead (thinner for a gun that never stops)
        float lit = SunAt(at), thick = gun.Auto ? 0.16f : gun.Pellets ? 0.27f : 0.22f;
        int n = OnQuest ? 1 : gun.Pellets ? 4 : gun.Auto ? 1 : 2;
        for (int i = 0; i < n; i++)
        {
            float s = Random.Range(0.26f, 0.42f) * big;
            PuffAdd(at + fwd * (0.08f + 0.09f * i), fwd * Random.Range(1.2f, 3.4f) * big + Rnd(0.35f), s * 0.3f, s, Random.Range(0.7f, 1.4f), new Color(0.84f, 0.84f, 0.86f, thick), at - Vector3.up * 50f, Vector3.up, lit, 4.2f, 0.28f, Random.Range(14f, 24f));
        }
        barrelHeat = Mathf.Min(barrelHeat + (gun.Auto ? 0.16f : 0.4f), 1.4f);
        barrelAt = at;
        barrelNext = Time.time + 0.12f;
        // the case (a pump's comes out as it's worked: with the shot here)
        CaseOut(at - fwd * (gun.Long ? 0.32f : 0.13f), side.normalized * Random.Range(1.4f, 2.5f) + Vector3.up * Random.Range(0.9f, 1.8f) - fwd * Random.Range(0.1f, 0.5f), fwd, gun);
        fx.Light.transform.position = at + fwd * 0.18f;
        fx.Light.intensity = 3.4f * big;
        fx.Light.enabled = true;
        fxLightT = 0.05f;
        gunGlow = 5.5f * big;
        gunGlowAt = at + fwd * 0.12f;
    }

    // (each frame, once the gun's where it'll be drawn) the flashes, the light on the smoke, the barrel's thread
    void GunFxUpdate(float dt)
    {
        gunGlow = gunGlow < 0.02f ? 0f : gunGlow * Mathf.Exp(-dt * 34f);
        Shader.SetGlobalVector(kIdGunLight, new Vector4(gunGlowAt.x, gunGlowAt.y, gunGlowAt.z, gunGlow));
        if (barrelHeat > 0f)
        {
            barrelHeat -= dt * 0.75f;
            if (Time.time >= barrelNext && Time.time - fxLastShot > 0.1f)
            {
                barrelNext = Time.time + (OnQuest ? 0.14f : 0.075f);
                Vector3 at = gunModel != null && (gunModel.transform.TransformPoint(gunMuzzle) - barrelAt).sqrMagnitude < 4f ? gunModel.transform.TransformPoint(gunMuzzle) : barrelAt;
                PuffAdd(at, Vector3.up * 0.32f + Rnd(0.05f), 0.02f, Random.Range(0.10f, 0.17f), Random.Range(0.8f, 1.3f), new Color(0.88f, 0.88f, 0.9f, 0.16f * Mathf.Clamp01(barrelHeat + 0.2f)), at - Vector3.up * 50f, Vector3.up, 1f, 0.9f, 0.25f);
            }
        }
        for (int i = gunFlashes.Count - 1; i >= 0; i--)
        {
            var f = gunFlashes[i];
            float t = (Time.time - f.Born) / f.Life;
            if (t >= 1f) { gunFlashes.RemoveAt(i); continue; }
            var q = Quaternion.LookRotation(f.Fwd) * Quaternion.Euler(0f, 0f, f.Kind > 2.5f ? 0f : f.Roll); // (a brake's two jets go out sideways)
            float grow = Mathf.Lerp(0.82f, 1.12f, t);
            var size = new Vector3(f.Wide * grow, f.Wide * grow, f.Long * grow);
            flashBlock.SetFloat("_Seed", f.Seed);
            flashBlock.SetFloat("_T", t);
            flashBlock.SetFloat("_Kind", f.Kind);
            // (the eye inside its box: only the box's far side is there to draw on)
            Vector3 e = Quaternion.Inverse(q) * (cam.transform.position - f.At);
            bool inside = Mathf.Abs(e.x) < size.x + 0.1f && Mathf.Abs(e.y) < size.y + 0.1f && e.z > -0.1f && e.z < size.z + 0.1f;
            if (inside && flashInside == null) { flashInside = new Material(flashMat); flashInside.SetFloat("_Cull", 1f); }
            Graphics.DrawMesh(flashBox, Matrix4x4.TRS(f.At, q, size), inside ? flashInside : flashMat, 0, null, 0, flashBlock, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }
    }
    Material flashInside;
    float fxLastShot => gunFlashes.Count > 0 ? gunFlashes[gunFlashes.Count - 1].Born : -9f;
}
