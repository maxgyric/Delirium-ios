//! A Source model as it moves: a view model (c_ / v_: the gun and, in some, its own arms), a pair of hands, a world
//! model with animations. Its skinned triangles with every body group, its materials' names, its attachments and
//! its sequences (its own and those of the models it includes) in one block for the sandbox, and its bones at any
//! moment of any of them (blends by pose parameters, additive layers, a crossfade from the last one).
use crate::content::Content;
use crate::studio;
use bevy_math::{Mat3, Quat, Vec3};
use delirium_anim::mdl::Mdl;
use std::collections::HashMap;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};

fn i32_at(d: &[u8], at: usize) -> i32 { d.get(at..at + 4).map(|b| i32::from_le_bytes(b.try_into().unwrap())).unwrap_or(0) }
fn i16_at(d: &[u8], at: usize) -> i16 { d.get(at..at + 2).map(|b| i16::from_le_bytes([b[0], b[1]])).unwrap_or(0) }
fn f32_at(d: &[u8], at: usize) -> f32 { f32::from_bits(i32_at(d, at) as u32) }
fn text_at(d: &[u8], at: usize) -> String {
    let s = d.get(at..).unwrap_or_default();
    String::from_utf8_lossy(s.split(|&c| c == 0).next().unwrap_or_default()).into_owned()
}

const LOOPING: i32 = 0x1;
const DELTA: i32 = 0x4;
const REALTIME: i32 = 0x100;
const POST: i32 = 0x10;

struct Layer { seq: usize, flags: i32, start: f32, peak: f32, tail: f32, end: f32 }
struct Event { cycle: f32, event: i32, kind: i32, options: String, name: String }
struct Seq {
    file: usize, // which .mdl it's in
    name: String, act: String, flags: i32,
    anims: Vec<usize>, size: [usize; 2],
    param: [i32; 2], pstart: [f32; 2], pend: [f32; 2],
    fade_in: f32, fade_out: f32,
    weights: Vec<f32>, // a weight for each of its file's bones
    layers: Vec<Layer>, events: Vec<Event>,
    dur: f32, fps: f32, frames: usize,
}
struct Param { name: String, start: f32, end: f32, looped: f32 }
struct File {
    mdl: Mdl,
    /// its bones -> the model's own (by name)
    map: Vec<Option<usize>>,
}
pub struct VModel { pub bones: usize, parents: Vec<Option<usize>>, bind: Vec<(Vec3, Quat)>, files: Vec<File>, seqs: Vec<Seq>, params: Vec<Param>, blob: Vec<u8> }

fn read_seqs(d: &[u8], file: usize, base: usize, nb: usize, mdl: &Mdl, out: &mut Vec<Seq>) {
    let (ns, si) = (i32_at(d, 188).clamp(0, 4096) as usize, i32_at(d, 192) as usize);
    for s in 0..ns {
        let o = si + s * 212;
        let size = [i32_at(d, o + 68).clamp(1, 32) as usize, i32_at(d, o + 72).clamp(1, 32) as usize];
        let aii = i32_at(d, o + 60) as usize;
        let anims: Vec<usize> = (0..size[0] * size[1]).map(|k| i16_at(d, o + aii + k * 2).max(0) as usize).map(|a| a.min(mdl.anims.len().saturating_sub(1))).collect();
        // its length: the blend's (its first animation's: they're made the same)
        let (mut dur, mut fps, mut frames) = (0.0, 30.0, 1);
        if let Some(a) = anims.first().and_then(|&a| mdl.anims.get(a)) {
            fps = if a.fps > 0.0 { a.fps } else { 30.0 };
            frames = a.frames.max(1);
            if frames > 1 { dur = (frames - 1) as f32 / fps; }
        }
        let wi = i32_at(d, o + 156) as usize;
        let weights = (0..nb).map(|b| if wi == 0 { 1.0 } else { f32_at(d, o + wi + b * 4) }).collect();
        let (nl, li) = (i32_at(d, o + 148).clamp(0, 64) as usize, i32_at(d, o + 152) as usize);
        let layers = (0..nl).map(|l| {
            let q = o + li + l * 24;
            Layer { seq: base + i16_at(d, q).max(0) as usize, flags: i32_at(d, q + 4), start: f32_at(d, q + 8), peak: f32_at(d, q + 12), tail: f32_at(d, q + 16), end: f32_at(d, q + 20) }
        }).collect();
        let (ne, ei) = (i32_at(d, o + 24).clamp(0, 256) as usize, i32_at(d, o + 28) as usize);
        let events = (0..ne).map(|e| {
            let q = o + ei + e * 80;
            let kind = i32_at(d, q + 8);
            let name = if kind & 0x400 != 0 { text_at(d, q + i32_at(d, q + 76) as usize) } else { String::new() };
            Event { cycle: f32_at(d, q), event: i32_at(d, q + 4), kind, options: text_at(d, q + 12).chars().take(64).collect(), name }
        }).collect();
        out.push(Seq {
            file, name: text_at(d, o + i32_at(d, o + 4) as usize), act: text_at(d, o + i32_at(d, o + 8) as usize), flags: i32_at(d, o + 12),
            anims, size, param: [i32_at(d, o + 76), i32_at(d, o + 80)], pstart: [f32_at(d, o + 84), f32_at(d, o + 88)], pend: [f32_at(d, o + 92), f32_at(d, o + 96)],
            fade_in: f32_at(d, o + 104), fade_out: f32_at(d, o + 108), weights, layers, events, dur, fps, frames,
        });
    }
}

impl VModel {
    pub fn read(path: &str, content: &Content) -> Result<VModel, String> {
        let find = |p: &str| content.find(p);
        let exists = |p: &str| content.find(p).is_some();
        let bytes = find(path).ok_or(format!("{path}: not found"))?;
        let model = studio::Model::read_all(path, &find, &exists, true)?;
        let own = Mdl::read(bytes.clone())?;
        let nb = own.bones.len();
        let names: HashMap<String, usize> = own.bones.iter().enumerate().map(|(i, b)| (b.name.to_ascii_lowercase(), i)).collect();
        let parents: Vec<Option<usize>> = own.bones.iter().enumerate().map(|(i, b)| b.parent.filter(|&p| p < i)).collect();
        let bind = own.bones.iter().map(|b| (b.pos, b.quat)).collect();
        let mut seqs = vec![];
        read_seqs(&bytes, 0, 0, nb, &own, &mut seqs);
        let mut files = vec![File { map: (0..nb).map(Some).collect(), mdl: own }];
        // $includemodel: their sequences after its own (one of a name it has already is left out, as Source does)
        let mut todo: Vec<(Vec<u8>, usize)> = vec![(bytes.clone(), 0)];
        let mut seen = vec![path.to_ascii_lowercase()];
        while let Some((d, depth)) = todo.pop() {
            if depth > 4 { continue; }
            let (n, at) = (i32_at(&d, 336).clamp(0, 64) as usize, i32_at(&d, 340) as usize);
            for k in 0..n {
                let o = at + k * 8;
                let p = text_at(&d, o + i32_at(&d, o + 4) as usize).replace('\\', "/").to_ascii_lowercase();
                let p = if p.starts_with("models/") { p } else { format!("models/{p}") };
                if seen.contains(&p) { continue; }
                seen.push(p.clone());
                let Some(b) = find(&p) else { continue };
                let Ok(m) = Mdl::read(b.clone()) else { continue };
                let map = m.bones.iter().map(|b| names.get(&b.name.to_ascii_lowercase()).copied()).collect();
                let mut more = vec![];
                read_seqs(&b, files.len(), 0, m.bones.len(), &m, &mut more);
                // (their layers' numbers are their own file's: by name in the whole list)
                let theirs: Vec<String> = more.iter().map(|s| s.name.to_ascii_lowercase()).collect();
                let mut at_of = vec![];
                let mut kept = vec![];
                for s in more {
                    let low = s.name.to_ascii_lowercase();
                    match seqs.iter().position(|q: &Seq| q.name.to_ascii_lowercase() == low) { Some(i) => at_of.push(i), None => { at_of.push(seqs.len() + kept.len()); kept.push(s); } }
                }
                for s in &mut kept { for l in &mut s.layers { l.seq = at_of.get(l.seq).copied().unwrap_or(usize::MAX); } }
                let _ = theirs;
                seqs.extend(kept);
                files.push(File { map, mdl: m });
                todo.push((b, depth + 1));
            }
        }
        let (np, pi) = (i32_at(&bytes, 300).clamp(0, 64) as usize, i32_at(&bytes, 304) as usize);
        let params = (0..np).map(|k| {
            let o = pi + k * 20;
            Param { name: text_at(&bytes, o + i32_at(&bytes, o) as usize), start: f32_at(&bytes, o + 8), end: f32_at(&bytes, o + 12), looped: f32_at(&bytes, o + 16) }
        }).collect();
        let mut v = VModel { bones: nb, parents, bind, files, seqs, params, blob: vec![] };
        v.blob = v.write(&bytes, &model);
        Ok(v)
    }

    // the block the sandbox reads (GmodModel.cs: the same order)
    fn write(&self, d: &[u8], m: &studio::Model) -> Vec<u8> {
        let mut o: Vec<u8> = b"DVM2".to_vec();
        fn i(o: &mut Vec<u8>, v: i32) { o.extend_from_slice(&v.to_le_bytes()); }
        fn f(o: &mut Vec<u8>, v: f32) { o.extend_from_slice(&v.to_le_bytes()); }
        fn s(o: &mut Vec<u8>, t: &str) { let b = t.as_bytes(); i(o, b.len() as i32); o.extend_from_slice(b); }
        i(&mut o, self.bones as i32);
        for b in 0..self.bones {
            s(&mut o, &m.bones[b]);
            i(&mut o, self.parents[b].map(|p| p as i32).unwrap_or(-1));
            for r in 0..3 { for c in 0..4 { f(&mut o, m.pose_to_bone[b][r][c]); } }
        }
        i(&mut o, m.materials.len() as i32);
        for n in &m.materials { s(&mut o, n); }
        i(&mut o, m.skins.len() as i32);
        i(&mut o, m.skins[0].len() as i32);
        for k in &m.skins { for &x in k { i(&mut o, x as i32); } }
        // body parts and their models
        let (nbp, bpi) = (i32_at(d, 232).clamp(0, 64) as usize, i32_at(d, 236) as usize);
        i(&mut o, nbp as i32);
        for p in 0..nbp {
            let q = bpi + p * 16;
            s(&mut o, &text_at(d, q + i32_at(d, q) as usize));
            let (n, mi) = (i32_at(d, q + 4).clamp(0, 64) as usize, i32_at(d, q + 12) as usize);
            i(&mut o, n as i32);
            for k in 0..n { s(&mut o, &text_at(d, q + mi + k * 148).chars().take(64).collect::<String>()); }
        }
        i(&mut o, m.vertices.len() as i32);
        for v in &m.vertices { for x in v.pos { f(&mut o, x); } }
        for v in &m.vertices { for x in v.nrm { f(&mut o, x); } }
        for v in &m.vertices { for x in v.uv { f(&mut o, x); } }
        for v in &m.vertices {
            let k = (v.nbones as usize).clamp(1, 3);
            let sum: f32 = v.weights[..k].iter().sum();
            for a in 0..3 { f(&mut o, if a < k { v.bones[a] as f32 } else { 0.0 }); }
            for a in 0..3 { f(&mut o, if a >= k { 0.0 } else if sum > 1e-6 { v.weights[a] / sum } else if a == 0 { 1.0 } else { 0.0 }); }
        }
        i(&mut o, m.meshes.len() as i32);
        for k in &m.meshes {
            i(&mut o, k.part as i32);
            i(&mut o, k.model as i32);
            i(&mut o, k.material as i32);
            i(&mut o, k.tris.len() as i32 * 3);
            for t in &k.tris {
                // (counter-clockwise about their normals, whichever way the file has them)
                let v = [&m.vertices[t[0] as usize], &m.vertices[t[1] as usize], &m.vertices[t[2] as usize]];
                let e = |a: usize| [0, 1, 2].map(|x| v[a].pos[x] - v[0].pos[x]);
                let (e1, e2) = (e(1), e(2));
                let face = [e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]];
                let turn: f32 = [0, 1, 2].map(|a| face[a] * (v[0].nrm[a] + v[1].nrm[a] + v[2].nrm[a])).iter().sum();
                for k in if turn < 0.0 { [0, 2, 1] } else { [0, 1, 2] } { i(&mut o, t[k] as i32); }
            }
        }
        let (na, at) = (i32_at(d, 240).clamp(0, 128) as usize, i32_at(d, 244) as usize);
        i(&mut o, na as i32);
        for k in 0..na {
            let q = at + k * 92;
            s(&mut o, &text_at(d, q + i32_at(d, q) as usize));
            i(&mut o, i32_at(d, q + 8));
            for x in 0..12 { f(&mut o, f32_at(d, q + 12 + x * 4)); }
        }
        i(&mut o, self.seqs.len() as i32);
        for q in &self.seqs {
            s(&mut o, &q.name);
            s(&mut o, &q.act);
            i(&mut o, q.flags);
            f(&mut o, q.dur);
            f(&mut o, q.fps);
            i(&mut o, q.frames as i32);
            f(&mut o, q.fade_in);
            f(&mut o, q.fade_out);
            i(&mut o, q.events.len() as i32);
            for e in &q.events {
                f(&mut o, e.cycle);
                i(&mut o, e.event);
                i(&mut o, e.kind);
                s(&mut o, &e.options);
                s(&mut o, &e.name);
            }
        }
        i(&mut o, self.params.len() as i32);
        for p in &self.params { s(&mut o, &p.name); f(&mut o, p.start); f(&mut o, p.end); f(&mut o, p.looped); }
        for x in 0..6 { f(&mut o, f32_at(d, 104 + x * 4)); }
        o
    }

    // an animation at a cycle: its bones' local frames, in the model's own bones (None: not one of its)
    fn anim(&self, file: usize, a: usize, cycle: f32) -> Result<Vec<Option<(Vec3, Quat)>>, String> {
        let fl = &self.files[file];
        let ad = fl.mdl.anims.get(a).ok_or("no animation")?;
        let last = ad.frames.max(1) - 1;
        let f = cycle.clamp(0.0, 1.0) * last as f32;
        let f0 = (f.floor() as usize).min(last);
        let f1 = (f0 + 1).min(last);
        let k = f - f0 as f32;
        let delta = ad.flags & DELTA != 0;
        let a0 = fl.mdl.frame_of(a, f0, delta)?;
        let a1 = if f1 != f0 && k > 1e-4 { Some(fl.mdl.frame_of(a, f1, delta)?) } else { None };
        let mut out = vec![None; self.bones];
        for (i, m) in fl.map.iter().enumerate() {
            let Some(b) = *m else { continue };
            out[b] = Some(match &a1 { Some(n) => (a0[i].0.lerp(n[i].0, k), a0[i].1.slerp(n[i].1, k).normalize()), None => a0[i] });
        }
        Ok(out)
    }

    // a sequence at a cycle: its animations blended by its pose parameters
    fn seq_frame(&self, q: &Seq, cycle: f32, params: &[f32]) -> Result<Vec<Option<(Vec3, Quat)>>, String> {
        let axis = |k: usize| -> (usize, usize, f32) {
            let n = q.size[k];
            if n < 2 { return (0, 0, 0.0); }
            let v = if q.param[k] >= 0 { params.get(q.param[k] as usize).copied().unwrap_or(0.5) } else { 0.0 }; // (0-1 over the parameter's own range)
            let (s, e) = match self.params.get(q.param[k].max(0) as usize) { Some(p) => (p.start, p.end), None => (0.0, 1.0) };
            let world = s + (e - s) * v;
            let d = q.pend[k] - q.pstart[k];
            let t = if d.abs() > 1e-6 { ((world - q.pstart[k]) / d).clamp(0.0, 1.0) } else { 0.0 } * (n - 1) as f32;
            let i = (t.floor() as usize).min(n - 1);
            (i, (i + 1).min(n - 1), t - i as f32)
        };
        let ((x0, x1, kx), (y0, y1, ky)) = (axis(0), axis(1));
        let at = |x: usize, y: usize| q.anims.get(y * q.size[0] + x).copied().unwrap_or(0);
        let mix = |a: Vec<Option<(Vec3, Quat)>>, b: Vec<Option<(Vec3, Quat)>>, k: f32| -> Vec<Option<(Vec3, Quat)>> {
            a.into_iter().zip(b).map(|(a, b)| match (a, b) { (Some(a), Some(b)) => Some((a.0.lerp(b.0, k), a.1.slerp(b.1, k).normalize())), (a, b) => a.or(b) }).collect()
        };
        let row = |y: usize| -> Result<Vec<Option<(Vec3, Quat)>>, String> {
            let a = self.anim(q.file, at(x0, y), cycle)?;
            if kx < 1e-3 || x1 == x0 { return Ok(a); }
            Ok(mix(a, self.anim(q.file, at(x1, y), cycle)?, kx))
        };
        let a = row(y0)?;
        if ky < 1e-3 || y1 == y0 { return Ok(a); }
        Ok(mix(a, row(y1)?, ky))
    }

    fn lay(&self, pose: &mut [(Vec3, Quat)], q: &Seq, cycle: f32, weight: f32, params: &[f32], depth: usize) -> Result<(), String> {
        let fr = self.seq_frame(q, cycle, params)?;
        let fl = &self.files[q.file];
        let mut w = vec![1.0f32; self.bones];
        for (i, m) in fl.map.iter().enumerate() { if let Some(b) = *m { w[b] = q.weights.get(i).copied().unwrap_or(1.0); } }
        for b in 0..self.bones {
            let Some((p, r)) = fr[b] else { continue };
            let k = (weight * w[b]).clamp(0.0, 1.0);
            if k <= 0.0 { continue; }
            if q.flags & DELTA != 0 {
                // added on: after the bone's own turn (POST) or before it
                let part = Quat::IDENTITY.slerp(r, k);
                pose[b].1 = if q.flags & POST != 0 { pose[b].1 * part } else { part * pose[b].1 }.normalize();
                pose[b].0 += p * k;
            } else if k >= 0.999 { pose[b] = (p, r); }
            else { pose[b] = (pose[b].0.lerp(p, k), pose[b].1.slerp(r, k).normalize()); }
        }
        if depth > 0 { return Ok(()); }
        for l in &q.layers {
            let Some(lq) = self.seqs.get(l.seq) else { continue };
            // (local ones, and those a pose parameter drives, on the sequence's own cycle)
            let mut s = 1.0;
            let mut c = cycle;
            if l.start != l.end {
                if cycle < l.start || cycle >= l.end { continue; }
                if cycle < l.peak && l.start != l.peak { s = (cycle - l.start) / (l.peak - l.start); }
                else if cycle > l.tail && l.end != l.tail { s = (l.end - cycle) / (l.end - l.tail); }
                if l.flags & 0x10 != 0 { s = 3.0 * s * s - 2.0 * s * s * s; } // STUDIO_AL_SPLINE
                if l.flags & 0x80 == 0 { c = (cycle - l.start) / (l.end - l.start); }
            }
            self.lay(pose, lq, c, s * weight, params, depth + 1)?;
        }
        Ok(())
    }

    fn pose_of(&self, seq: usize, cycle: f32, params: &[f32]) -> Result<Vec<(Vec3, Quat)>, String> {
        let mut pose = self.bind.clone();
        if let Some(q) = self.seqs.get(seq) {
            let c = if q.flags & LOOPING != 0 { cycle.rem_euclid(1.0) } else { cycle.clamp(0.0, 1.0) };
            let c = if q.flags & REALTIME != 0 { c } else { c };
            self.lay(&mut pose, q, c, 1.0, params, 0)?;
        }
        Ok(pose)
    }

    /// The bones in the model's space (3 rows of 4 each): sequence `seq` at `cycle`, `from` still fading out by `fade`
    pub fn eval(&self, seq: usize, cycle: f32, from: Option<(usize, f32, f32)>, params: &[f32], out: &mut [f32]) -> Result<(), String> {
        let mut pose = self.pose_of(seq, cycle, params)?;
        if let Some((s, c, k)) = from.filter(|f| f.2 > 0.001) {
            let was = self.pose_of(s, c, params)?;
            let k = k.clamp(0.0, 1.0);
            let k = 3.0 * k * k - 2.0 * k * k * k;
            for b in 0..self.bones { pose[b] = (pose[b].0.lerp(was[b].0, k), pose[b].1.slerp(was[b].1, k).normalize()); }
        }
        let mut world: Vec<(Vec3, Quat)> = Vec::with_capacity(self.bones);
        for b in 0..self.bones {
            let (p, r) = pose[b];
            let w = match self.parents[b] { Some(i) => { let (pp, pr) = world[i]; (pp + pr * p, (pr * r).normalize()) } None => (p, r) };
            world.push(w);
            let m = Mat3::from_quat(w.1);
            for (row, (mr, t)) in [(m.row(0), w.0.x), (m.row(1), w.0.y), (m.row(2), w.0.z)].into_iter().enumerate() {
                let o = b * 12 + row * 4;
                if o + 4 > out.len() { return Ok(()); }
                out[o] = mr.x; out[o + 1] = mr.y; out[o + 2] = mr.z; out[o + 3] = t;
            }
        }
        Ok(())
    }
    pub fn blob(&self) -> &[u8] { &self.blob }
}

static OPEN: Mutex<Vec<(String, Arc<VModel>)>> = Mutex::new(Vec::new());

/// A model opened (once: the same one again is the same number)
pub fn open(spec: &str, roots: &[PathBuf]) -> Result<usize, String> {
    if let Some(i) = OPEN.lock().map_err(|_| "poisoned")?.iter().position(|(s, _)| s == spec) { return Ok(i); }
    let (path, content) = crate::weapon::open(spec, roots)?;
    let m = Arc::new(VModel::read(&path, &content)?);
    let mut o = OPEN.lock().map_err(|_| "poisoned")?;
    if let Some(i) = o.iter().position(|(s, _)| s == spec) { return Ok(i); }
    o.push((spec.to_string(), m));
    Ok(o.len() - 1)
}
pub fn get(i: usize) -> Option<Arc<VModel>> { OPEN.lock().ok()?.get(i).map(|(_, m)| m.clone()) }
pub fn forget() { if let Ok(mut o) = OPEN.lock() { for (s, _) in o.iter_mut() { s.push('\u{1}'); } } } // (their numbers stay good; the addons are read again)
