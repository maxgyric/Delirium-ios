// First person with a GMod weapon: his own arms play the addon's view model animation. The view model (its v_ or
// c_ model, from the addon) has arm bones (ValveBiped's or the rig's own: L_UpperArm, r-forearm, Bip01 R Hand...);
// each frame the sequence the weapon last played (draw, idle, fire, reload: SendWeaponAnim) is sampled natively
// (dvm_pose), placed in front of his eyes as Garry's Mod draws a view model, and his upper arms and forearms turned
// to point where the addon's do, so his hands (and the gun in his right one) move as the weapon's do in GMod.
using System;
using UnityEngine;

public partial class Game
{
    [System.Runtime.InteropServices.DllImport(BspDll)] static extern float dvm_pose(byte[] spec, byte[] roots, byte[] seq, float t, int looped, float[] outPose);

    string gwVmSeq, gwVmIdle;
    float gwVmStart, gwVmLen;
    bool gwVmLoop;
    readonly float[] gwVmPose = new float[9 * 7];

    // (the model's thread) its first sequence read, so the frame that first uses it doesn't wait for the addon
    void GwVmPreload(Gun gun)
    {
        if (gun.VmSpec == null || gun.Seqs == null || gun.Seqs.Count == 0) return;
        try { dvm_pose(Z(gun.VmSpec), Z(gun.VmRoots ?? ""), Z(gun.Seqs[0].Name), 0f, 0, new float[9 * 7]); } catch (Exception) { }
    }

    // a sequence the weapon played (GwAnim): his arms play it from now; idles loop, the rest end on the idle
    void GwVmPlay(string seq, string act)
    {
        gwVmSeq = seq;
        gwVmStart = Time.time;
        gwVmLoop = act != null && act.Contains("IDLE");
        if (gwVmLoop) gwVmIdle = seq;
        gwVmLen = -1f;
    }

    // (LateUpdate, after his animation and the addons' bone poses, before the camera)
    void GwVmArms()
    {
        if (!GwFirstPerson || hero == null || hero.Body == null) return;
        var gun = kGuns[weapon % kGuns.Length];
        if (gun.VmSpec == null || gun.Seqs == null) return;
        if (gwVmSeq == null)
        {
            // nothing played yet: its idle
            foreach (var q in gun.Seqs) if (q.Act == "ACT_VM_IDLE") { GwVmPlay(q.Name, q.Act); break; }
            if (gwVmSeq == null) return;
        }
        float t = Time.time - gwVmStart;
        if (!gwVmLoop && gwVmLen >= 0f && t > gwVmLen + 0.05f)
        {
            if (gwVmIdle == null) foreach (var q in gun.Seqs) if (q.Act == "ACT_VM_IDLE") { gwVmIdle = q.Name; break; }
            if (gwVmIdle != null) { GwVmPlay(gwVmIdle, "ACT_VM_IDLE"); t = 0f; }
        }
        float len;
        try { len = dvm_pose(Z(gun.VmSpec), Z(gun.VmRoots ?? ""), Z(gwVmSeq), t, gwVmLoop ? 1 : 0, gwVmPose); }
        catch (Exception) { return; }
        if (len < 0f) return;
        gwVmLen = len;
        // the view model sits at his eyes, turned as you look (Source's view model space: x forward, y left, z up)
        var turn = Quaternion.Euler(hCamPitch, hCamYaw, 0f);
        Vector3 eye = GwFpEye(turn);
        GwVmArm(eye, turn, 1, "LeftArm", "LeftForeArm", "LeftHand");
        GwVmArm(eye, turn, 5, "RightArm", "RightForeArm", "RightHand");
    }

    Vector3 GwVmAt(Vector3 eye, Quaternion turn, int bone)
    {
        int o = bone * 7;
        return eye + turn * (new Vector3(-gwVmPose[o + 1], gwVmPose[o + 2], gwVmPose[o]) * kSrc);
    }
    bool GwVmHas(int bone) => !float.IsNaN(gwVmPose[bone * 7]);

    // one arm: its upper arm along the addon's upper arm, its forearm along the addon's forearm
    void GwVmArm(Vector3 eye, Quaternion turn, int upper, string upperName, string foreName, string handName)
    {
        int fore = upper + 1, hand = upper + 2;
        if (!GwVmHas(upper) || !GwVmHas(fore) || !GwVmHas(hand)) return;
        var body = hero.Body;
        Transform u = body.Bone(upperName), f = body.Bone(foreName), h = body.Bone(handName);
        if (u == null || f == null || h == null) return;
        Vector3 vu = GwVmAt(eye, turn, upper), vf = GwVmAt(eye, turn, fore), vh = GwVmAt(eye, turn, hand);
        Vector3 have = f.position - u.position, want = vf - vu;
        if (have.sqrMagnitude > 1e-6f && want.sqrMagnitude > 1e-6f) u.rotation = Quaternion.FromToRotation(have, want) * u.rotation;
        have = h.position - f.position;
        want = vh - vf;
        if (have.sqrMagnitude > 1e-6f && want.sqrMagnitude > 1e-6f) f.rotation = Quaternion.FromToRotation(have, want) * f.rotation;
    }
}
