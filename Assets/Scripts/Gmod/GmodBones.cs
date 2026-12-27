// The hero's skeleton as Garry's Mod's player bones (ValveBiped names): an addon reads them (GetBoneMatrix), poses
// them in a BuildBonePositions callback or with ManipulateBone*, and the pose goes back on him each frame, after his
// own animation (LateUpdate, before the camera). Each bone gets a frame like ValveBiped's: its forward along the bone
// to the next one, an arm's elbow bending towards its right (the body's front), worked out once from his standing
// pose, so an addon that aims a forearm or opens a palm turns his the same way.
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

public partial class Game
{
    // ValveBiped's order (gmod.lua's VB list): his joints and the joint each one points to
    static readonly string[] kVbJoint = { "Hips", "Spine", "Spine1", "Spine2", "Spine3", "Neck", "Head",
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
        "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase" };
    static readonly string[] kVbChild = { "Spine", "Spine1", "Spine2", "Spine3", "Neck", "Head", null,
        "LeftArm", "LeftForeArm", "LeftHand", null, "RightArm", "RightForeArm", "RightHand", null,
        "LeftLeg", "LeftFoot", "LeftToeBase", null, "RightLeg", "RightFoot", "RightToeBase", null };

    Mannequin gwBonesOf;
    int[] gwBoneIdx;
    Vector3[] gwBoneF, gwBoneU; // the ValveBiped frame's forward and up in each bone's own axes

    bool GwBonesSetup(Mannequin body)
    {
        if (body == null || body.Bones == null || body.StandLocal == null) return false;
        if (gwBonesOf == body && gwBoneIdx != null) return true;
        int n = body.Bones.Length;
        var index = new Dictionary<Transform, int>();
        for (int i = 0; i < n; i++) if (body.Bones[i] != null) index[body.Bones[i]] = i;
        // the standing pose's rotations in the body's own space (parents first)
        var rest = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            var b = body.Bones[i];
            Quaternion local = i < body.StandLocal.Length ? body.StandLocal[i] : b.localRotation;
            rest[i] = b.parent != null && index.TryGetValue(b.parent, out int p) && p < i ? rest[p] * local : local;
        }
        gwBoneIdx = new int[kVbJoint.Length];
        gwBoneF = new Vector3[kVbJoint.Length];
        gwBoneU = new Vector3[kVbJoint.Length];
        Vector3 lastF = Vector3.up;
        for (int v = 0; v < kVbJoint.Length; v++)
        {
            int mi = body.Index(kVbJoint[v]);
            gwBoneIdx[v] = mi;
            if (mi < 0) continue;
            int ci = kVbChild[v] != null ? body.Index(kVbChild[v]) : -1;
            Vector3 fu = ci >= 0 ? rest[mi] * body.Bones[ci].localPosition : lastF; // (a hand, a toe, the head: on along its parent)
            if (fu.sqrMagnitude < 1e-8f) fu = lastF;
            fu.Normalize();
            lastF = fu;
            // in Source's axes (the body facing +x): its right, its up = right x forward
            Vector3 f = DirToSrc(fu);
            bool arm = v >= 7 && v <= 14, leg = v == 15 || v == 16 || v == 19 || v == 20;
            Vector3 r = arm ? new Vector3(1f, 0f, 0f) : leg ? new Vector3(-1f, 0f, 0f) : new Vector3(0f, -1f, 0f);
            r -= f * Vector3.Dot(r, f);
            if (r.sqrMagnitude < 1e-4f) { r = new Vector3(0f, 0f, 1f); r -= f * Vector3.Dot(r, f); }
            r.Normalize();
            Vector3 u = Vector3.Cross(r, f).normalized; // (Source's: right x forward = up)
            Quaternion inv = Quaternion.Inverse(rest[mi]);
            gwBoneF[v] = inv * DirFromSrc(f.x, f.y, f.z);
            gwBoneU[v] = inv * DirFromSrc(u.x, u.y, u.z);
        }
        gwBonesOf = body;
        return true;
    }

    // H.bones: each ValveBiped bone's forward, left, up and place in Source's space (12 numbers a bone)
    DynValue GwBonesRead(Script lua)
    {
        var t = new Table(lua);
        if (!heroOn || hero == null || !GwBonesSetup(hero.Body)) return DynValue.NewTable(t);
        var bones = hero.Body.Bones;
        int k = 1;
        for (int v = 0; v < kVbJoint.Length; v++)
        {
            int mi = gwBoneIdx[v];
            if (mi < 0) { for (int j = 0; j < 12; j++) t[k++] = 0.0; continue; }
            var b = bones[mi];
            Vector3 f = DirToSrc(b.rotation * gwBoneF[v]), u = DirToSrc(b.rotation * gwBoneU[v]);
            Vector3 l = Vector3.Cross(u, f); // (up x forward = left)
            Vector3 p = ToSrc(b.position);
            t[k++] = f.x; t[k++] = f.y; t[k++] = f.z;
            t[k++] = l.x; t[k++] = l.y; t[k++] = l.z;
            t[k++] = u.x; t[k++] = u.y; t[k++] = u.z;
            t[k++] = p.x; t[k++] = p.y; t[k++] = p.z;
        }
        return DynValue.NewTable(t);
    }

    // (LateUpdate, after his animation) what the addons did to his bones, put on him
    void GwBonesApply()
    {
        if (gw == null || !gwListed || gwPlayer < 0 || !heroOn || hero == null || vrOn) return;
        if (heroMode != 0 || hero.Rising || riding || mp3Dive) return; // (only over his own animation: not a ragdoll's bones)
        if (!GwBonesSetup(hero.Body)) return;
        var r = gw.Call("__gmod_bones", gwPlayer);
        if (r == null || r.Type != DataType.Table) return;
        var t = r.Table;
        int len = t.Length;
        var bones = hero.Body.Bones;
        for (int k = 1; k + 12 <= len; k += 13)
        {
            int v = (int)t.Get(k).Number;
            if (v < 0 || v >= kVbJoint.Length) continue;
            int mi = gwBoneIdx[v];
            if (mi < 0) continue;
            Vector3 f = DirFromSrc(t.Get(k + 1).Number, t.Get(k + 2).Number, t.Get(k + 3).Number);
            Vector3 u = DirFromSrc(t.Get(k + 7).Number, t.Get(k + 8).Number, t.Get(k + 9).Number);
            if (f.sqrMagnitude < 1e-8f || u.sqrMagnitude < 1e-8f) continue;
            f.Normalize();
            u = Vector3.ProjectOnPlane(u, f);
            if (u.sqrMagnitude < 1e-8f) continue;
            var b = bones[mi];
            b.rotation = Quaternion.LookRotation(f, u.normalized) * Quaternion.Inverse(Quaternion.LookRotation(gwBoneF[v], gwBoneU[v]));
            if (v == 0) b.position = FromSrc(t.Get(k + 10).Number, t.Get(k + 11).Number, t.Get(k + 12).Number); // (the pelvis moves him: a slip, a lean)
        }
    }
}
