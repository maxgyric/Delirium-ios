//! A Garry's Mod view model's (v_ / c_ model) arm animation: its sequences read with the .mdl reader the hero's
//! animations use (delirium-anim), each bone's model-space place found up its parents, for the sandbox to put the
//! hero's own arms where the addon's arms are in first person.
use bevy_math::{Quat, Vec3};
use delirium_anim::mdl::Mdl;
use std::path::PathBuf;
use std::sync::Mutex;

pub const ARMS: [&str; 8] = ["L_Clavicle", "L_UpperArm", "L_Forearm", "L_Hand", "R_Clavicle", "R_UpperArm", "R_Forearm", "R_Hand"];

struct Loaded { spec: String, mdl: Mdl, ids: [Option<usize>; 8] }
static CACHE: Mutex<Option<Loaded>> = Mutex::new(None);

// a bone's side and part by its name, whatever the rig calls it: ValveBiped.Bip01_R_UpperArm, v_weapon.Right_Arm,
// R_Forearm, Bone_L_LowerArm01, r-upperarm, Left_U_Arm... (twist, dummy and helper bones left out)
fn side_part(name: &str) -> Option<(bool, usize)> {
    let n = name.to_ascii_lowercase();
    if ["twist", "dummy", "movement", "control", "handle", "finger", "parent", "nub", "end", "ik", "attach", "pole"].iter().any(|w| n.contains(w)) { return None; }
    let t: String = n.chars().map(|c| if c.is_ascii_alphanumeric() { c } else { '_' }).collect();
    let words: Vec<&str> = t.split('_').filter(|w| !w.is_empty()).collect();
    let left = n.contains("left") || words.iter().any(|w| *w == "l") || t.starts_with("l_") || n.contains("_l_") || n.contains(".l_");
    let right = n.contains("right") || words.iter().any(|w| *w == "r") || t.starts_with("r_") || n.contains("_r_") || n.contains(".r_");
    if left == right { return None; }
    let has = |w: &str| t.contains(w);
    let part = if has("clavicle") || has("collar") || has("shoulder") { 0 }
        else if has("forearm") || has("lowerarm") || has("lower_arm") || words.contains(&"l_arm") || (words.contains(&"arm") && words.iter().any(|w| *w == "lo" || *w == "low")) { 2 }
        else if has("upperarm") || has("upper_arm") || has("uparm") || has("u_arm") || words.contains(&"upper") { 1 }
        else if has("hand") || has("wrist") || has("palm") { 3 }
        else if words.contains(&"arm") { 1 }
        else { return None };
    Some((right, part))
}
fn find(mdl: &Mdl, short: &str) -> Option<usize> {
    let want = format!("valvebiped.bip01_{}", short.to_ascii_lowercase());
    if let Some(i) = mdl.bones.iter().position(|b| b.name.to_ascii_lowercase() == want) { return Some(i); }
    let right = short.starts_with('R');
    let part = match &short[2..] { "Clavicle" => 0, "UpperArm" => 1, "Forearm" => 2, _ => 3 };
    if let Some(i) = mdl.bones.iter().position(|b| side_part(&b.name) == Some((right, part))) { return Some(i); }
    // a wrist the rig names its own way (lwrist, r-rist): the forearm's first child that isn't a twist bone
    if part == 3 {
        let fore = find(mdl, if right { "R_Forearm" } else { "L_Forearm" })?;
        return mdl.bones.iter().position(|b| b.parent == Some(fore) && !b.name.to_ascii_lowercase().contains("twist"));
    }
    None
}

/// (sequence length in seconds, 9 x [x y z qx qy qz qw])
pub fn pose(spec: &str, roots: &[PathBuf], seq: &str, t: f32, looped: bool) -> Result<(f32, Vec<f32>), String> {
    let mut cache = CACHE.lock().map_err(|_| "view model cache poisoned".to_string())?;
    if cache.as_ref().map(|c| c.spec != spec).unwrap_or(true) {
        let (path, content) = crate::weapon::open(spec, roots)?;
        let bytes = content.find(&path).ok_or(format!("{path}: not found"))?;
        let mdl = Mdl::read(bytes.to_vec())?;
        let mut ids = [None; 8];
        for (i, n) in ARMS.iter().enumerate() { ids[i] = find(&mdl, n); }
        *cache = Some(Loaded { spec: spec.to_string(), mdl, ids });
    }
    let c = cache.as_ref().unwrap();
    let mdl = &c.mdl;
    let a = *mdl.seqs.get(&seq.to_ascii_lowercase()).ok_or(format!("no sequence {seq}"))?;
    let ad = &mdl.anims[a];
    let fps = if ad.fps > 0.0 { ad.fps } else { 30.0 };
    let frames = ad.frames.max(1);
    let len = if frames > 1 { (frames - 1) as f32 / fps } else { 0.0 };
    let mut f = t.max(0.0) * fps;
    if frames > 1 {
        let last = (frames - 1) as f32;
        f = if looped { f % last } else { f.min(last) };
    } else { f = 0.0; }
    let f0 = f.floor() as usize;
    let f1 = (f0 + 1).min(frames - 1);
    let k = f - f0 as f32;
    let a0 = mdl.frame(a, f0)?;
    let a1 = if f1 != f0 { mdl.frame(a, f1)? } else { a0.clone() };
    // local frames blended, then each bone's place in the model up its parents
    let n = mdl.bones.len();
    let mut world: Vec<(Vec3, Quat)> = Vec::with_capacity(n);
    for i in 0..n {
        let (p0, q0) = a0[i];
        let (p1, q1) = a1[i];
        let lp = p0.lerp(p1, k);
        let lq = q0.slerp(q1, k).normalize();
        let w = match mdl.bones[i].parent {
            Some(pi) if pi < world.len() => { let (pp, pq) = world[pi]; (pp + pq * lp, (pq * lq).normalize()) }
            _ => (lp, lq),
        };
        world.push(w);
    }
    let mut out = Vec::with_capacity(9 * 7);
    for id in c.ids.iter().copied().chain(std::iter::once(if n > 0 { Some(0) } else { None })) {
        match id {
            Some(i) => { let (p, q) = world[i]; out.extend_from_slice(&[p.x, p.y, p.z, q.x, q.y, q.z, q.w]); }
            None => out.extend_from_slice(&[f32::NAN; 7]),
        }
    }
    Ok((len, out))
}
