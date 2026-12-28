//! Garry's Mod weapons (SWEPs) and the entities they throw, for the sandbox's Lua (GmodLua.cs):
//!  - an addon's Lua and sounds unpacked to a folder (the Lua runs from there; a Workshop download is LZMA-packed,
//!    so it's done once, on a thread);
//!  - a model (.mdl) as a static .glb: a gun's world model in the gun's own frame (+X its barrel, +Y its top, the
//!    hand's grip at the origin, as the sandbox's guns are held), or a prop's in Source's frame (Delirium's maps');
//!  - what the .mdl says of itself: its attachments, its sequences (activity, length, the sounds their frames play:
//!    a CS:S gun's reload sounds are the view model's events), its size;
//!  - a sound (.wav: PCM or ADPCM, .mp3, .ogg) as 16-bit samples.

use crate::content::{png, Content};
use crate::studio;
use std::collections::HashMap;
use std::path::{Path, PathBuf};

fn i32_at(d: &[u8], at: usize) -> i32 { d.get(at..at + 4).map(|b| i32::from_le_bytes(b.try_into().unwrap())).unwrap_or(0) }
fn f32_at(d: &[u8], at: usize) -> f32 { f32::from_bits(i32_at(d, at) as u32) }
fn text_at(d: &[u8], at: usize) -> String {
    let s = d.get(at..).unwrap_or_default();
    String::from_utf8_lossy(s.split(|&c| c == 0).next().unwrap_or_default()).into_owned()
}

fn json(s: &str) -> String {
    let mut o = String::from("\"");
    for c in s.chars() {
        match c {
            '"' => o.push_str("\\\""),
            '\\' => o.push_str("\\\\"),
            c if (c as u32) < 0x20 => o.push_str(&format!("\\u{:04x}", c as u32)),
            c => o.push(c),
        }
    }
    o.push('"');
    o
}

/// Every file of an addon under `prefixes` (e.g. "lua/", "sound/"; lower case) written under `out_dir` (its own
/// path below it). How many.
pub fn extract(gma: &Path, prefixes: &[&str], out_dir: &Path) -> Result<usize, String> {
    let g = crate::gma::Gma::open(gma)?;
    let mut n = 0;
    for p in &g.order {
        if !prefixes.iter().any(|x| !x.starts_with('!') && p.starts_with(x)) { continue; }
        if prefixes.iter().any(|x| x.starts_with('!') && p.starts_with(&x[1..])) { continue; }
        if p.contains("..") { continue; }
        let Some(b) = g.read(p) else { continue };
        let to = out_dir.join(p);
        if let Some(d) = to.parent() { let _ = std::fs::create_dir_all(d); }
        if std::fs::write(&to, &b).is_ok() { n += 1; }
    }
    // every file in it, one a line (which addon has a model)
    let _ = std::fs::create_dir_all(out_dir);
    let _ = std::fs::write(out_dir.join("_files.txt"), g.order.join("\n"));
    // a packed addon (a Workshop download) unpacked whole beside it: its models and textures read from there, not
    // unpacked again for each
    if let Some(d) = g.unpacked() { let _ = std::fs::write(out_dir.join("_whole.gma"), d); }
    Ok(n)
}

/// A model's content: "addon.gma#models/x.mdl", a loose ".../addon/models/x.mdl", or "models/x.mdl" looked for
/// under `roots` (Garry's Mod's own packs, the mods folder's addons)
pub(crate) fn open<'a>(spec: &str, roots: &[PathBuf]) -> Result<(String, Content<'a>), String> {
    let low = spec.replace('\\', "/");
    if let Some((g, p)) = low.split_once('#') {
        let gma = crate::gma::Gma::open(Path::new(g))?;
        return Ok((p.to_ascii_lowercase(), Content::new(&[], roots, Some(gma))));
    }
    let l = low.to_ascii_lowercase();
    if let Some(at) = l.rfind("/models/") {
        let mut c = Content::new(&[], roots, None);
        c.add_loose(PathBuf::from(&low[..at]));
        return Ok((l[at + 1..].to_string(), c));
    }
    Ok((l.trim_start_matches('/').to_string(), Content::new(&[], roots, None)))
}

type M34 = [[f32; 4]; 3];

fn bone_world(mdl: &[u8], b: usize) -> M34 {
    // the bone's place in the model: its poseToBone inverted (a rotation and a move)
    let bi = i32_at(mdl, 160) as usize;
    let o = bi + b * 216 + 96;
    let mut m = [[0f32; 4]; 3];
    for r in 0..3 { for c in 0..4 { m[r][c] = f32_at(mdl, o + (r * 4 + c) * 4); } }
    let rt = [[m[0][0], m[1][0], m[2][0]], [m[0][1], m[1][1], m[2][1]], [m[0][2], m[1][2], m[2][2]]];
    let t = [m[0][3], m[1][3], m[2][3]];
    let mut w = [[0f32; 4]; 3];
    for r in 0..3 {
        for c in 0..3 { w[r][c] = rt[r][c]; }
        w[r][3] = -(rt[r][0] * t[0] + rt[r][1] * t[1] + rt[r][2] * t[2]);
    }
    w
}

fn mul34(a: &M34, b: &M34) -> M34 {
    let mut o = [[0f32; 4]; 3];
    for r in 0..3 {
        for c in 0..4 {
            o[r][c] = a[r][0] * b[0][c] + a[r][1] * b[1][c] + a[r][2] * b[2][c] + if c == 3 { a[r][3] } else { 0.0 };
        }
    }
    o
}

pub struct Attachment { pub name: String, pub world: M34 }

/// The .mdl's attachments in the model's space (bind pose)
pub fn attachments(mdl: &[u8]) -> Vec<Attachment> {
    let (n, at) = (i32_at(mdl, 240).clamp(0, 64) as usize, i32_at(mdl, 244) as usize);
    let nb = i32_at(mdl, 156).max(0) as usize;
    (0..n).map(|k| {
        let o = at + k * 92;
        let name = text_at(mdl, o + i32_at(mdl, o) as usize);
        let bone = i32_at(mdl, o + 8);
        let mut local = [[0f32; 4]; 3];
        for r in 0..3 { for c in 0..4 { local[r][c] = f32_at(mdl, o + 12 + (r * 4 + c) * 4); } }
        let world = if bone >= 0 && (bone as usize) < nb { mul34(&bone_world(mdl, bone as usize), &local) } else { local };
        Attachment { name, world }
    }).collect()
}

/// One line a sequence: "name|ACT_NAME|seconds|cycle:sound;cycle:sound" (sounds: the frames' play-a-sound events),
/// then "A name x y z" an attachment (inches, model space), "B minx miny minz maxx maxy maxz" its hull/size.
pub fn info(spec: &str, roots: &[PathBuf]) -> Result<String, String> {
    let (path, content) = open(spec, roots)?;
    let mdl = content.find(&path).ok_or(format!("{path}: not found"))?;
    if mdl.get(0..4) != Some(b"IDST") { return Err(format!("{path}: not a model")); }
    let mut lines = vec![];
    let (ns, si) = (i32_at(&mdl, 188).clamp(0, 4096) as usize, i32_at(&mdl, 192) as usize);
    let (na, ai) = (i32_at(&mdl, 180).clamp(0, 8192) as usize, i32_at(&mdl, 184) as usize);
    for s in 0..ns {
        let o = si + s * 212;
        let label = text_at(&mdl, o + i32_at(&mdl, o + 4) as usize);
        let act = text_at(&mdl, o + i32_at(&mdl, o + 8) as usize);
        // its first animation's length (frames - 1) / fps
        let mut secs = 0f32;
        let aii = i32_at(&mdl, o + 60);
        if aii != 0 {
            let anim = mdl.get(o + aii as usize..o + aii as usize + 2).map(|b| i16::from_le_bytes([b[0], b[1]])).unwrap_or(-1);
            if anim >= 0 && (anim as usize) < na {
                let ao = ai + anim as usize * 100;
                let fps = f32_at(&mdl, ao + 8);
                let frames = i32_at(&mdl, ao + 16);
                if fps > 0.0 && frames > 1 { secs = (frames - 1) as f32 / fps; }
            }
        }
        let (ne, ei) = (i32_at(&mdl, o + 24).clamp(0, 256) as usize, i32_at(&mdl, o + 28) as usize);
        let mut snd = vec![];
        for e in 0..ne {
            let eo = o + ei + e * 80;
            let cycle = f32_at(&mdl, eo);
            let event = i32_at(&mdl, eo + 4);
            let kind = i32_at(&mdl, eo + 8);
            let options = text_at(&mdl, eo + 12);
            let name = if kind & 0x400 != 0 { text_at(&mdl, eo + i32_at(&mdl, eo + 76) as usize) } else { String::new() };
            // 5004 AE_CL_PLAYSOUND, 5001/5011/5021/5031 muzzle flashes (not wanted), 6004 a footstep
            let sound = event == 5004 || event == 1004 || name.eq_ignore_ascii_case("AE_CL_PLAYSOUND") || name.eq_ignore_ascii_case("AE_SV_PLAYSOUND");
            if sound && !options.is_empty() { snd.push(format!("{cycle}:{}", options.replace(['|', ';', '\n'], " "))); }
        }
        lines.push(format!("S {}|{}|{}|{}", label.replace('|', " "), act, secs, snd.join(";")));
    }
    for a in attachments(&mdl) {
        lines.push(format!("A {} {} {} {}", a.name.replace(' ', "_"), a.world[0][3], a.world[1][3], a.world[2][3]));
    }
    let v = |at: usize| [f32_at(&mdl, at), f32_at(&mdl, at + 4), f32_at(&mdl, at + 8)];
    let (lo, hi) = (v(104), v(116));
    lines.push(format!("B {} {} {} {} {} {}", lo[0], lo[1], lo[2], hi[0], hi[1], hi[2]));
    Ok(lines.join("\n"))
}

/// The frame a gun is held in, in the model's space (inches, Source's axes): the grip (the right hand's bone, or
/// the origin), the barrel's way (the muzzle attachment's), its top; the muzzle's point. None for a model with no
/// way to tell (it's held as a prop is).
struct GunFrame { grip: [f32; 3], x: [f32; 3], y: [f32; 3], z: [f32; 3], muzzle: [f32; 3] }

fn sub(a: [f32; 3], b: [f32; 3]) -> [f32; 3] { [a[0] - b[0], a[1] - b[1], a[2] - b[2]] }
fn dot(a: [f32; 3], b: [f32; 3]) -> f32 { a[0] * b[0] + a[1] * b[1] + a[2] * b[2] }
fn cross(a: [f32; 3], b: [f32; 3]) -> [f32; 3] { [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]] }
fn norm(a: [f32; 3]) -> [f32; 3] { let l = dot(a, a).sqrt().max(1e-9); [a[0] / l, a[1] / l, a[2] / l] }
fn scale(a: [f32; 3], s: f32) -> [f32; 3] { [a[0] * s, a[1] * s, a[2] * s] }

// a bone's own place in its parent's (its pos and quaternion: what a bone-merge chains up from the hand)
fn bone_local(mdl: &[u8], b: usize) -> M34 {
    let o = i32_at(mdl, 160) as usize + b * 216;
    let (px, py, pz) = (f32_at(mdl, o + 32), f32_at(mdl, o + 36), f32_at(mdl, o + 40));
    let (x, y, z, w) = (f32_at(mdl, o + 44), f32_at(mdl, o + 48), f32_at(mdl, o + 52), f32_at(mdl, o + 56));
    [
        [1.0 - 2.0 * (y * y + z * z), 2.0 * (x * y - z * w), 2.0 * (x * z + y * w), px],
        [2.0 * (x * y + z * w), 1.0 - 2.0 * (x * x + z * z), 2.0 * (y * z - x * w), py],
        [2.0 * (x * z - y * w), 2.0 * (y * z + x * w), 1.0 - 2.0 * (x * x + y * y), pz],
    ]
}

fn p2b(mdl: &[u8], b: usize) -> M34 {
    let o = i32_at(mdl, 160) as usize + b * 216 + 96;
    let mut m = [[0f32; 4]; 3];
    for r in 0..3 { for c in 0..4 { m[r][c] = f32_at(mdl, o + (r * 4 + c) * 4); } }
    m
}

fn at34(m: &M34, p: [f32; 3], dir: bool) -> [f32; 3] {
    let w = if dir { 0.0 } else { 1.0 };
    [0, 1, 2].map(|r| m[r][0] * p[0] + m[r][1] * p[1] + m[r][2] * p[2] + m[r][3] * w)
}

/// A world model bone-merged to the player's right hand: each bone's place in the hand's space (the chain of its
/// own pos/quat from the hand down; the hand itself the identity), times its poseToBone: a vertex of that bone in
/// the hand's space. None when it has no hand bone (its vertices are taken as they are, in the model's space).
fn hand_space(mdl: &[u8], model: &studio::Model) -> Option<(usize, Vec<M34>, Vec<M34>)> {
    let hand = model.bones.iter().position(|b| { let l = b.to_ascii_lowercase(); l.contains("r_hand") || l.contains("righthand") || l.contains("hand_r") })?;
    let nb = model.bones.len();
    let id: M34 = [[1.0, 0.0, 0.0, 0.0], [0.0, 1.0, 0.0, 0.0], [0.0, 0.0, 1.0, 0.0]];
    let mut chain: Vec<Option<M34>> = vec![None; nb];
    chain[hand] = Some(id);
    // parents come before their children in a .mdl
    for b in 0..nb {
        if chain[b].is_some() { continue; }
        let p = model.parents[b];
        if p >= 0 && (p as usize) < nb { if let Some(pc) = chain[p as usize] { chain[b] = Some(mul34(&pc, &bone_local(mdl, b))); } }
    }
    // a bone outside the hand's chain: by its bind pose, relative to the hand's bind pose
    let hand_bind_inv = p2b(mdl, hand);
    let chain: Vec<M34> = (0..nb).map(|b| chain[b].unwrap_or_else(|| mul34(&hand_bind_inv, &bone_world(mdl, b)))).collect();
    let skin: Vec<M34> = (0..nb).map(|b| mul34(&chain[b], &p2b(mdl, b))).collect();
    Some((hand, chain, skin))
}

fn gun_frame(mdl: &[u8], model: &studio::Model, muzzle_name: &str, chain: Option<&Vec<M34>>, grip_at: Option<[f32; 3]>, view: bool) -> GunFrame {
    // the grip: the right hand (a CS:S / HL2 world model is bone-merged to the player's hand: its space is the hand's;
    // a view model's: its right hand bone, where the hand holds it)
    let grip = grip_at.unwrap_or([0.0f32; 3]);
    // its extent (for when there's no muzzle)
    let (mut lo, mut hi) = ([f32::MAX; 3], [f32::MIN; 3]);
    for v in &model.vertices { for a in 0..3 { lo[a] = lo[a].min(v.pos[a]); hi[a] = hi[a].max(v.pos[a]); } }
    let mut atts = attachments(mdl);
    if let Some(ch) = chain {
        // in the hand's space: the attachment's bone's chain times its own matrix
        let (n, at) = (i32_at(mdl, 240).clamp(0, 64) as usize, i32_at(mdl, 244) as usize);
        for k in 0..n.min(atts.len()) {
            let o = at + k * 92;
            let bone = i32_at(mdl, o + 8);
            let mut local = [[0f32; 4]; 3];
            for r in 0..3 { for c in 0..4 { local[r][c] = f32_at(mdl, o + 12 + (r * 4 + c) * 4); } }
            if bone >= 0 && (bone as usize) < ch.len() { atts[k].world = mul34(&ch[bone as usize], &local); }
        }
    }
    let want = muzzle_name.to_ascii_lowercase();
    // "1" (M9K's CS:S models): the first attachment; a name: that one; else whichever says muzzle
    let pick = want.parse::<usize>().ok().filter(|&i| i >= 1 && i <= atts.len()).map(|i| i - 1)
        .or_else(|| atts.iter().position(|a| a.name.eq_ignore_ascii_case(&want)))
        .or_else(|| atts.iter().position(|a| a.name.to_ascii_lowercase().contains("muzzle")))
        .or_else(|| if atts.is_empty() { None } else { Some(0) });
    // the barrel: the mesh's long axis (its vertices' principal direction; an attachment's own axes are often off)
    let n = model.vertices.len().max(1) as f32;
    let mut c = [0f32; 3];
    for v in &model.vertices { for a in 0..3 { c[a] += v.pos[a] / n; } }
    let mut cov = [[0f32; 3]; 3];
    for v in &model.vertices { let d = sub(v.pos, c); for i in 0..3 { for j in 0..3 { cov[i][j] += d[i] * d[j]; } } }
    let size = sub(hi, lo);
    let mut x = if size[0] >= size[1] && size[0] >= size[2] { [1.0, 0.0, 0.0] } else if size[1] >= size[2] { [0.0, 1.0, 0.0] } else { [0.0, 0.0, 1.0] };
    for _ in 0..64 { x = norm([0, 1, 2].map(|i| cov[i][0] * x[0] + cov[i][1] * x[1] + cov[i][2] * x[2])); }
    // bone-merged to the hand (a CS:S / HL2 / M9K world model): ValveBiped's right hand holds a gun with its barrel
    // along the hand's +Y and its top toward the hand's -Z (the long axis would tilt with the stock and the magazine)
    // (some are compiled their own way: when the long axis is far from the hand's +Y, the long axis it is)
    let merged = chain.is_some() && dot(x, [0.0, 1.0, 0.0]).abs() > 0.9;
    if merged { x = [0.0, if dot(x, [0.0, 1.0, 0.0]) >= 0.0 { 1.0 } else { -1.0 }, 0.0]; }
    // its ends along that axis
    let (mut amin, mut amax) = (f32::MAX, f32::MIN);
    for v in &model.vertices { let t = dot(v.pos, x); amin = amin.min(t); amax = amax.max(t); }
    // an attachment that's on the gun (some are compiled off to one side: ignored)
    let pad = 0.15 * size[0].max(size[1]).max(size[2]);
    let on_gun = |p: [f32; 3]| (0..3).all(|a| p[a] >= lo[a] - pad && p[a] <= hi[a] + pad);
    let att = pick.map(|i| [atts[i].world[0][3], atts[i].world[1][3], atts[i].world[2][3]]).filter(|&p| on_gun(p));
    // forward: toward the muzzle when it's known, else toward the end further from the grip
    let fwd_end = match att {
        Some(m) => dot(m, x) > (amin + amax) * 0.5,
        None => (amax - dot(grip, x)).abs() >= (amin - dot(grip, x)).abs(),
    };
    if !fwd_end { x = scale(x, -1.0); std::mem::swap(&mut amin, &mut amax); amin = -amin; amax = -amax; }
    // the muzzle: the attachment, or the middle of the front 4% of the gun
    let muzzle = att.unwrap_or_else(|| {
        let cut = amax - (amax - amin) * 0.04;
        let (mut m, mut k) = ([0f32; 3], 0f32);
        for v in &model.vertices { if dot(v.pos, x) >= cut { for a in 0..3 { m[a] += v.pos[a]; } k += 1.0; } }
        if k > 0.0 { scale(m, 1.0 / k) } else { c }
    });
    // its top: the hand's -Z for a bone-merged model; else the model's own up (Source's +Z), less what's along it
    let mut up = if chain.is_some() { [0.0, 0.0, -1.0] } else { [0.0, 0.0, 1.0] };
    if chain.is_some() && !merged {
        // the side across the gun with the least of it below the barrel line is its top... the hand's -Z, else
        // whichever of the hand's axes is most across the barrel
        let cands = [[0.0, 0.0, -1.0], [-1.0, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 0.0, 1.0f32]];
        up = *cands.iter().find(|c| dot(**c, x).abs() < 0.5).unwrap_or(&[0.0, 0.0, -1.0]);
    }
    if dot(up, x).abs() > 0.9 { up = [1.0, 0.0, 0.0]; }
    let mut up = norm(sub(up, scale(x, dot(up, x))));
    // the hand's own +Y is trusted for a bone-merged gun (its maker held it that way); the fit for the rest
    let mut fit_bore = std::env::var("WEPNOFIT").is_err();
    // a view model's muzzle attachment points out of the barrel (its first-person muzzle flash goes that way)
    // (a view model is made along its own axes: the long axis, tilted by the stock and the magazine, is snapped to
    // the nearest of them, the bore's fit left out)
    if view {
        let _ = pick;
        let mut best = 0usize;
        for a in 1..3 { if x[a].abs() > x[best].abs() { best = a; } }
        if x[best].abs() > 0.65 {
            let mut ax = [0f32; 3];
            ax[best] = x[best].signum();
            x = ax;
            up = if best == 2 { [1.0, 0.0, 0.0] } else { [0.0, 0.0, 1.0] };
            up = norm(sub(up, scale(x, dot(up, x))));
        }
        fit_bore = false;
    }
    // the bore: the middle of the gun's front part, slice by slice (its top and bottom, its sides), a line fitted
    // through them with what's far off it (a magazine, a sight, a grip) left out: the barrel tilts that way
    {
        let side = cross(x, up);
        let k = 48usize;
        let (mut vmin, mut vmax, mut wmin, mut wmax) = (vec![f32::MAX; k], vec![f32::MIN; k], vec![f32::MAX; k], vec![f32::MIN; k]);
        let (t0, t1) = (amin + (amax - amin) * 0.60, amin + (amax - amin) * 0.97);
        for v in &model.vertices {
            let t = dot(v.pos, x);
            if t < t0 || t >= t1 { continue; }
            let i = (((t - t0) / (t1 - t0)) * k as f32) as usize;
            let i = i.min(k - 1);
            let (a, b) = (dot(v.pos, up), dot(v.pos, side));
            vmin[i] = vmin[i].min(a); vmax[i] = vmax[i].max(a); wmin[i] = wmin[i].min(b); wmax[i] = wmax[i].max(b);
        }
        let fit = |ys: Vec<(f32, f32)>| -> Option<f32> {
            let mut pts = ys;
            for _ in 0..3 {
                if pts.len() < 4 { return None; }
                let n = pts.len() as f32;
                let (mt, my) = (pts.iter().map(|p| p.0).sum::<f32>() / n, pts.iter().map(|p| p.1).sum::<f32>() / n);
                let (mut sxy, mut sxx) = (0f32, 0f32);
                for p in &pts { sxy += (p.0 - mt) * (p.1 - my); sxx += (p.0 - mt) * (p.0 - mt); }
                let b = if sxx > 1e-6 { sxy / sxx } else { 0.0 };
                let mut res: Vec<f32> = pts.iter().map(|p| (p.1 - (my + b * (p.0 - mt))).abs()).collect();
                let mut sorted = res.clone();
                sorted.sort_by(|a, b| a.partial_cmp(b).unwrap());
                let med = sorted[sorted.len() / 2].max(0.05);
                let keep: Vec<(f32, f32)> = pts.iter().zip(res.drain(..)).filter(|(_, r)| *r <= med * 2.0).map(|(p, _)| *p).collect();
                if keep.len() == pts.len() { return Some(b); }
                pts = keep;
            }
            if pts.len() < 4 { return None; }
            let n = pts.len() as f32;
            let (mt, my) = (pts.iter().map(|p| p.0).sum::<f32>() / n, pts.iter().map(|p| p.1).sum::<f32>() / n);
            let (mut sxy, mut sxx) = (0f32, 0f32);
            for p in &pts { sxy += (p.0 - mt) * (p.1 - my); sxx += (p.0 - mt) * (p.0 - mt); }
            Some(if sxx > 1e-6 { sxy / sxx } else { 0.0 })
        };
        let slot = |i: usize| t0 + (t1 - t0) * (i as f32 + 0.5) / k as f32;
        let bv = fit((0..k).filter(|&i| vmax[i] > vmin[i]).map(|i| (slot(i), (vmin[i] + vmax[i]) * 0.5)).collect());
        let bw = fit((0..k).filter(|&i| wmax[i] > wmin[i]).map(|i| (slot(i), (wmin[i] + wmax[i]) * 0.5)).collect());
        let (bv, bw) = (bv.unwrap_or(0.0).clamp(-0.5, 0.5), bw.unwrap_or(0.0).clamp(-0.5, 0.5));
        // a bone-merged gun keeps the hand's way unless the fit is a small, sure tilt (a pistol's short slide, a
        // machine gun's bipod and handle make it unsure: their hand's way is right)
        let small = bv > 0.03 && bv < 0.21 && bw.abs() < 0.21;
        if std::env::var("WEPDBG").is_ok() { eprintln!("bore fit {bv} {bw} merged {merged}"); }
        if fit_bore && (!merged || small) { x = norm([0, 1, 2].map(|a| x[a] + up[a] * bv + side[a] * bw)); }
        up = norm(sub(up, scale(x, dot(up, x))));
    }
    // the muzzle again along the bore: the front 4% of the gun along it, unless an attachment's there
    let muzzle = if att.is_some() && dot(sub(muzzle, grip), x) > 0.0 && { let d = sub(muzzle, grip); let along = dot(d, x); let off = sub(d, scale(x, along)); dot(off, off).sqrt() < 0.06 * along } { muzzle } else {
        let (mut lo_t, mut hi_t) = (f32::MAX, f32::MIN);
        for v in &model.vertices { let t = dot(v.pos, x); lo_t = lo_t.min(t); hi_t = hi_t.max(t); }
        let cut = hi_t - (hi_t - lo_t) * 0.04;
        let (mut m, mut k) = ([0f32; 3], 0f32);
        for v in &model.vertices { if dot(v.pos, x) >= cut { for a in 0..3 { m[a] += v.pos[a]; } k += 1.0; } }
        if k > 0.0 { let m = scale(m, 1.0 / k); let d = sub(m, grip); let along = dot(d, x); let off = sub(d, scale(x, along)); [0, 1, 2].map(|a| grip[a] + x[a] * hi_t.max(along) + off[a] - x[a] * dot(grip, x)) } else { muzzle }
    };
    // a view model with no right hand bone: its grip, the middle of what hangs below the bore in its back half
    let grip = if view && grip_at.is_none() {
        let (mut t0, mut t1, mut u0) = (f32::MAX, f32::MIN, f32::MAX);
        for v in &model.vertices { let t = dot(v.pos, x); t0 = t0.min(t); t1 = t1.max(t); u0 = u0.min(dot(v.pos, up)); }
        let ub = dot(muzzle, up);
        let len = t1 - t0;
        let (mut m, mut k) = ([0f32; 3], 0f32);
        for v in &model.vertices {
            let (t, u) = (dot(v.pos, x), dot(v.pos, up));
            if t >= t0 + 0.15 * len && t <= t0 + 0.48 * len && u < ub - 0.3 * (ub - u0) { for a in 0..3 { m[a] += v.pos[a]; } k += 1.0; }
        }
        if k > 0.0 { scale(m, 1.0 / k) } else { grip }
    } else { grip };
    let z = cross(x, up);
    if std::env::var("WEPDBG").is_ok() { eprintln!("grip {grip:?} muzzle {muzzle:?} x {x:?} up {up:?} att {att:?} lo {lo:?} hi {hi:?}"); }
    GunFrame { grip, x, y: up, z, muzzle }
}

/// A model as a static .glb (its default skin): `gun` Some(muzzle attachment's name, or "") puts it in the gun's
/// frame (Unity: +X the barrel, +Y its top, the grip at the origin); None in Source's (as Delirium's maps: glTF
/// (x, z, -y)). A line about it ("... muzzle x y z" in Unity's metres, for a gun), or why not.
pub fn convert_static(spec: &str, glb_path: &str, roots: &[PathBuf], max_side: usize, gun: Option<&str>) -> Result<String, String> {
    let (mdl_path, content) = open(spec, roots)?;
    let find = |p: &str| content.find(p);
    let exists = |p: &str| content.find(p).is_some();
    let model = studio::Model::read(&mdl_path, &find, &exists)?;
    let mdl = content.find(&mdl_path).ok_or(format!("{mdl_path}: not found"))?;
    let s = crate::SCALE;
    let mut model = model;
    // a view model ("!v:" before the muzzle's name): the gun as the player sees it, without the arms and hands
    let view = gun.map_or(false, |g| g.starts_with("!v:"));
    let gun = gun.map(|g| g.trim_start_matches("!v:"));
    let mut grip_at = None;
    if view {
        let arm = |name: &str| {
            let l = name.to_ascii_lowercase();
            ["hand", "finger", "arm", "clavicle", "wrist", "thumb", "elbow", "ulna", "bicep", "shoulder", "palm", "pinky", "forearm", "glove", "sleeve"].iter().any(|k| l.contains(k))
        };
        let arm_bone: Vec<bool> = model.bones.iter().map(|b| arm(b)).collect();
        let skin0 = model.skins.first().cloned().unwrap_or_default();
        let mut keep_v = vec![false; model.vertices.len()];
        let mut meshes = vec![];
        for mesh in &model.meshes {
            let mi = skin0.get(mesh.material).copied().unwrap_or(mesh.material);
            let mname = model.materials.get(mi).cloned().unwrap_or_default().to_ascii_lowercase();
            let mlast = mname.rsplit('/').next().unwrap_or("").to_string();
            if ["hand", "arm", "glove", "sleeve", "finger", "skin"].iter().any(|k| mlast.contains(k)) && !mlast.contains("barrel") { continue; }
            let mut m2 = mesh.clone();
            m2.tris.retain(|t| t.iter().all(|&i| {
                let v = &model.vertices[i as usize];
                // its heaviest bone
                let k = (v.nbones as usize).clamp(1, 3);
                let mut best = (0usize, -1f32);
                for j in 0..k { let w = if k == 1 { 1.0 } else { v.weights[j] }; if w > best.1 { best = (v.bones[j] as usize, w); } }
                !arm_bone.get(best.0).copied().unwrap_or(false)
            }));
            for t in &m2.tris { for &i in t { keep_v[i as usize] = true; } }
            meshes.push(m2);
        }
        // only what's left (the frame reads every vertex)
        let mut remap = vec![u32::MAX; model.vertices.len()];
        let mut verts = vec![];
        for (i, v) in model.vertices.iter().enumerate() { if keep_v[i] { remap[i] = verts.len() as u32; verts.push(v.clone()); } }
        if !verts.is_empty() {
            for m in meshes.iter_mut() { for t in m.tris.iter_mut() { for i in t.iter_mut() { *i = remap[*i as usize]; } } }
            model.vertices = verts;
            model.meshes = meshes;
        }
        // the grip: its right hand bone's place in the bind pose
        if let Some(b) = model.bones.iter().position(|b| { let l = b.to_ascii_lowercase(); l.contains("r_hand") || l.contains("r hand") || l.contains("right_hand") || l.contains("righthand") || l.contains("hand_r") }) {
            let w = bone_world(&mdl, b);
            grip_at = Some([w[0][3], w[1][3], w[2][3]]);
        }
    }
    let hs = if gun.is_some() && !view { hand_space(&mdl, &model) } else { None };
    if let Some((_, _, skin)) = &hs {
        for v in model.vertices.iter_mut() {
            let k = (v.nbones as usize).clamp(1, 3);
            let (mut p, mut q, mut tw) = ([0f32; 3], [0f32; 3], 0f32);
            for i in 0..k {
                let b = v.bones[i] as usize;
                let w = if k == 1 { 1.0 } else { v.weights[i].max(0.0) };
                if b >= skin.len() || w <= 0.0 { continue; }
                let a = at34(&skin[b], v.pos, false);
                let n = at34(&skin[b], v.nrm, true);
                for c in 0..3 { p[c] += a[c] * w; q[c] += n[c] * w; }
                tw += w;
            }
            if tw > 1e-6 { v.pos = scale(p, 1.0 / tw); v.nrm = norm(q); }
        }
    }
    let frame = gun.map(|m| gun_frame(&mdl, &model, m, hs.as_ref().map(|h| &h.1), grip_at, view));
    // Source's model space to glTF's
    let to_gl = |p: [f32; 3], is_dir: bool| -> [f32; 3] {
        match &frame {
            Some(f) => {
                let q = if is_dir { p } else { sub(p, f.grip) };
                // gun frame (a, b, c) = (barrel, top, barrel x top); Unity (a, b, -c)... glTF x is Unity's -x
                let (a, b, c) = (dot(q, f.x), dot(q, f.y), dot(q, f.z));
                let k = if is_dir { 1.0 } else { s };
                // Unity: +X barrel, +Y top, +Z = left of the barrel (Source's -z here is its left: x * up = right)
                [-a * k, b * k, -c * k]
            }
            None => { let k = if is_dir { 1.0 } else { s }; [p[0] * k, p[2] * k, -p[1] * k] }
        }
    };

    let mut bin: Vec<u8> = vec![];
    let mut views: Vec<String> = vec![];
    let mut accessors: Vec<String> = vec![];
    let push = |bytes: &[u8], target: Option<u32>, bin: &mut Vec<u8>, views: &mut Vec<String>| -> usize {
        while bin.len() % 4 != 0 { bin.push(0); }
        let at = bin.len();
        bin.extend_from_slice(bytes);
        views.push(match target {
            Some(t) => format!(r#"{{"buffer":0,"byteOffset":{at},"byteLength":{},"target":{t}}}"#, bytes.len()),
            None => format!(r#"{{"buffer":0,"byteOffset":{at},"byteLength":{}}}"#, bytes.len()),
        });
        views.len() - 1
    };
    let n = model.vertices.len();
    let (mut pb, mut nbb, mut ub) = (Vec::with_capacity(n * 12), Vec::with_capacity(n * 12), Vec::with_capacity(n * 8));
    let (mut lo, mut hi) = ([f32::MAX; 3], [f32::MIN; 3]);
    let mut gl_pos = Vec::with_capacity(n);
    let mut gl_nrm = Vec::with_capacity(n);
    for v in &model.vertices {
        let p = to_gl(v.pos, false);
        let q = norm(to_gl(v.nrm, true));
        for a in 0..3 { lo[a] = lo[a].min(p[a]); hi[a] = hi[a].max(p[a]); }
        for x in p { pb.extend_from_slice(&x.to_le_bytes()); }
        for x in q { nbb.extend_from_slice(&x.to_le_bytes()); }
        for x in v.uv { ub.extend_from_slice(&x.to_le_bytes()); }
        gl_pos.push(p);
        gl_nrm.push(q);
    }
    if n == 0 { return Err(format!("{mdl_path}: no vertices")); }
    let vp = push(&pb, Some(34962), &mut bin, &mut views);
    accessors.push(format!(r#"{{"bufferView":{vp},"componentType":5126,"count":{n},"type":"VEC3","min":[{},{},{}],"max":[{},{},{}]}}"#, lo[0], lo[1], lo[2], hi[0], hi[1], hi[2]));
    let vn = push(&nbb, Some(34962), &mut bin, &mut views);
    accessors.push(format!(r#"{{"bufferView":{vn},"componentType":5126,"count":{n},"type":"VEC3"}}"#));
    let vu = push(&ub, Some(34962), &mut bin, &mut views);
    accessors.push(format!(r#"{{"bufferView":{vu},"componentType":5126,"count":{n},"type":"VEC2"}}"#));

    let skin0 = model.skins.first().cloned().unwrap_or_default();
    let mut by_mat: Vec<(usize, Vec<u32>)> = vec![];
    for mesh in &model.meshes {
        let mi = skin0.get(mesh.material).copied().unwrap_or(mesh.material);
        let idx = match by_mat.iter().position(|(m, _)| *m == mi) { Some(i) => i, None => { by_mat.push((mi, vec![])); by_mat.len() - 1 } };
        for t in &mesh.tris {
            // counter-clockwise about the vertices' normals (in glTF's space: the frame turns, never mirrors)
            let v = [gl_pos[t[0] as usize], gl_pos[t[1] as usize], gl_pos[t[2] as usize]];
            let face = cross(sub(v[1], v[0]), sub(v[2], v[0]));
            let avg = [0, 1, 2].map(|a| gl_nrm[t[0] as usize][a] + gl_nrm[t[1] as usize][a] + gl_nrm[t[2] as usize][a]);
            let o = if dot(face, avg) < 0.0 { [0, 2, 1] } else { [0, 1, 2] };
            for i in o { by_mat[idx].1.push(t[i]); }
        }
    }
    let (mut images, mut textures, mut materials, mut prims) = (vec![], vec![], vec![], vec![]);
    let mut tex_of: HashMap<String, Option<usize>> = HashMap::new();
    let mut missing = vec![];
    for (mi, idx) in &by_mat {
        if idx.is_empty() { continue; }
        let mut ib = Vec::with_capacity(idx.len() * 4);
        for i in idx { ib.extend_from_slice(&i.to_le_bytes()); }
        let vi = push(&ib, Some(34963), &mut bin, &mut views);
        accessors.push(format!(r#"{{"bufferView":{vi},"componentType":5125,"count":{},"type":"SCALAR"}}"#, idx.len()));
        let ia = accessors.len() - 1;
        let name = model.materials.get(*mi).cloned().unwrap_or_else(|| format!("material{mi}"));
        let vmt = content.material(&name);
        let base = vmt.as_ref().and_then(|v| v.base.clone()).unwrap_or_else(|| name.clone()).replace('\\', "/").to_ascii_lowercase();
        let ti = match tex_of.get(&base) {
            Some(t) => *t,
            None => {
                let t = content.find(&format!("materials/{}.vtf", base.trim_end_matches(".vtf"))).and_then(|v| crate::vtf::decode(&v, max_side).ok()).map(|(w, h, rgba)| {
                    let iv = push(&png(w, h, &rgba), None, &mut bin, &mut views);
                    images.push(format!(r#"{{"bufferView":{iv},"mimeType":"image/png"}}"#));
                    textures.push(format!(r#"{{"source":{}}}"#, images.len() - 1));
                    textures.len() - 1
                });
                tex_of.insert(base.clone(), t);
                t
            }
        };
        if ti.is_none() { missing.push(name.clone()); }
        let (translucent, alphatest, nocull, tint) = vmt.as_ref().map(|v| (v.translucent, v.alphatest, v.nocull, v.tint)).unwrap_or((false, false, false, [1.0; 3]));
        let mode = if translucent { r#","alphaMode":"BLEND""# } else if alphatest { r#","alphaMode":"MASK","alphaCutoff":0.5"# } else { "" };
        let tex = ti.map(|t| format!(r#""baseColorTexture":{{"index":{t}}},"#)).unwrap_or_default();
        materials.push(format!(
            r#"{{"name":{},"pbrMetallicRoughness":{{{tex}"baseColorFactor":[{},{},{},1],"metallicFactor":0,"roughnessFactor":0.7}}{mode}{}}}"#,
            json(&name), tint[0], tint[1], tint[2], if nocull { r#","doubleSided":true"# } else { "" }
        ));
        prims.push(format!(r#"{{"attributes":{{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2}},"indices":{ia},"material":{}}}"#, materials.len() - 1));
    }
    if prims.is_empty() { return Err(format!("{mdl_path}: no triangles")); }
    let shown = mdl_path.rsplit('/').next().unwrap_or(&mdl_path).trim_end_matches(".mdl").to_string();
    while bin.len() % 4 != 0 { bin.push(0); }
    let json_text = format!(
        r#"{{"asset":{{"version":"2.0","generator":"Delirium Sandbox (GMod model)"}},"scene":0,"scenes":[{{"nodes":[0]}}],"nodes":[{{"name":{},"mesh":0}}],"meshes":[{{"name":{},"primitives":[{}]}}],"materials":[{}],{}{}"accessors":[{}],"bufferViews":[{}],"buffers":[{{"byteLength":{}}}]}}"#,
        json(&shown), json(&shown), prims.join(","), materials.join(","),
        if images.is_empty() { String::new() } else { format!(r#""images":[{}],"#, images.join(",")) },
        if textures.is_empty() { String::new() } else { format!(r#""textures":[{}],"#, textures.join(",")) },
        accessors.join(","), views.join(","), bin.len()
    );
    let mut j = json_text.into_bytes();
    while j.len() % 4 != 0 { j.push(b' '); }
    let mut out = Vec::with_capacity(28 + j.len() + bin.len());
    out.extend_from_slice(b"glTF");
    out.extend_from_slice(&2u32.to_le_bytes());
    out.extend_from_slice(&((12 + 8 + j.len() + 8 + bin.len()) as u32).to_le_bytes());
    out.extend_from_slice(&(j.len() as u32).to_le_bytes());
    out.extend_from_slice(b"JSON");
    out.extend_from_slice(&j);
    out.extend_from_slice(&(bin.len() as u32).to_le_bytes());
    out.extend_from_slice(b"BIN\0");
    out.extend_from_slice(&bin);
    std::fs::write(glb_path, &out).map_err(|e| format!("{glb_path}: {e}"))?;
    let tris: usize = by_mat.iter().map(|(_, i)| i.len() / 3).sum();
    // Unity's: (-glTF x, y, z)
    let size = format!("size {} {} {} {} {} {}", -hi[0], lo[1], lo[2], -lo[0], hi[1], hi[2]);
    let extra = match &frame {
        Some(f) => {
            let m = to_gl(f.muzzle, false);
            format!(" muzzle {} {} {} {size}", -m[0], m[1], m[2])
        }
        None => format!(" {size}"),
    };
    Ok(format!(
        "{shown}: {tris} triangles, {} materials{}{extra}",
        prims.len(),
        if missing.is_empty() { String::new() } else { format!(", no texture for {} (e.g. {})", missing.len(), missing.iter().take(2).cloned().collect::<Vec<_>>().join(", ")) }
    ))
}

/// A sound file's samples: (channels, rate, 16-bit interleaved). .wav (PCM 8/16/24/32-bit, float, MS / IMA ADPCM),
/// .mp3, .ogg: whatever's in the file, by its contents.
pub fn decode_sound(bytes: Vec<u8>, ext: &str) -> Result<(u32, u32, Vec<i16>), String> {
    use symphonia::core::audio::SampleBuffer;
    use symphonia::core::codecs::DecoderOptions;
    use symphonia::core::formats::FormatOptions;
    use symphonia::core::io::MediaSourceStream;
    use symphonia::core::meta::MetadataOptions;
    use symphonia::core::probe::Hint;
    let mss = MediaSourceStream::new(Box::new(std::io::Cursor::new(bytes)), Default::default());
    let mut hint = Hint::new();
    if !ext.is_empty() { hint.with_extension(ext); }
    let probed = symphonia::default::get_probe()
        .format(&hint, mss, &FormatOptions::default(), &MetadataOptions::default())
        .map_err(|e| format!("sound: {e}"))?;
    let mut format = probed.format;
    let track = format.default_track().ok_or("sound: no track")?.clone();
    let mut dec = symphonia::default::get_codecs().make(&track.codec_params, &DecoderOptions::default()).map_err(|e| format!("sound: {e}"))?;
    let (mut ch, mut rate) = (track.codec_params.channels.map(|c| c.count() as u32).unwrap_or(0), track.codec_params.sample_rate.unwrap_or(0));
    let mut out: Vec<i16> = vec![];
    loop {
        let packet = match format.next_packet() { Ok(p) => p, Err(_) => break };
        if packet.track_id() != track.id { continue; }
        match dec.decode(&packet) {
            Ok(buf) => {
                let spec = *buf.spec();
                ch = spec.channels.count() as u32;
                rate = spec.rate;
                let mut sb = SampleBuffer::<i16>::new(buf.capacity() as u64, spec);
                sb.copy_interleaved_ref(buf);
                out.extend_from_slice(sb.samples());
            }
            Err(symphonia::core::errors::Error::DecodeError(_)) => continue,
            Err(_) => break,
        }
        if out.len() > 48000 * 2 * 120 { break; } // two minutes is plenty for a gun
    }
    if ch == 0 || rate == 0 || out.is_empty() { return Err("sound: nothing decoded".into()); }
    Ok((ch, rate, out))
}

/// A texture file (.vtf) as RGBA (its largest mip at most `max_side`): width, height, pixels.
pub fn vtf_file(path: &str, max_side: usize) -> Result<(usize, usize, Vec<u8>), String> {
    let b = std::fs::read(path).map_err(|e| format!("{path}: {e}"))?;
    crate::vtf::decode(&b, max_side)
}
