//! (Sandbox) Max Payne 3's shootdodge: its clips read out of your own copy of the game (PC, Steam), for the hero's
//! dive. Nothing of the game is in this repository: this reads its files where you have them.
//!
//! What's read (worked out on the user's copy, MODLOG.md):
//! - RPF4 archives (pc/anim/clip.rpf, the peds' .rpf): a 16-byte entry each as RPF2/3 (name offset, size, offset,
//!   flags) after the header at 0x800, the table AES-256 ECB encrypted (16 rounds a block, as GTA IV's) with a key in
//!   MaxPayne3.exe (found by trying it on the table's root entry); offsets in 8-byte units (& 0x7FFFFF00); a resource
//!   ("RSC\x05", zlib) when the flags' top two bits are set.
//! - A clip dictionary (.wcd): a map of clips (crClipAnimation: name, its animation, start and end seconds); an
//!   animation (frames at 30 a second) of blocks; a block a list of tracks (bone id, kind: 0 position, 1 rotation, 5/6
//!   the mover's), each 3 or 4 channels at word offsets from the track (signed: shared with an earlier track's). A
//!   channel: 1 one float; 3 quantized (q, offset, n words, bits, the values); 4 indirect (q, offset, n words, table
//!   words, index bits, value bits: indices then a table); 7 the common one, read off the game's own decoder
//!   (MaxPayne3.exe 0xe98f40): chunks of 32 frames, a table of each chunk's start bit and start value (word aligned
//!   each), then per frame n zero bits and a one, then `c3` more bits (n << c3 | them), a sign bit when not 0;
//!   the change of the change: inc += d, v += inc. Value = v * q + offset. A rotation's three channels leave one
//!   of x, y, z, w out (the track's last byte, 1-4), the positive square root of what's left.
//! - The skeleton: a fragment's (.wft) bones, 0xE0 bytes each: name, parent, index and id (u16s at 0x14), the local
//!   position at 0x20, rotation at 0x40 (metres; Z up; the rest faces -Y; the clips +Y).
use delirium_data::archive_key::ArchiveKey;
use delirium_data::resource;

fn u32_at(d: &[u8], at: usize) -> u32 { d.get(at..at + 4).map(|b| u32::from_le_bytes(b.try_into().unwrap())).unwrap_or(0) }
fn u16_at(d: &[u8], at: usize) -> u16 { d.get(at..at + 2).map(|b| u16::from_le_bytes([b[0], b[1]])).unwrap_or(0) }
fn i16_at(d: &[u8], at: usize) -> i16 { u16_at(d, at) as i16 }
fn f32_at(d: &[u8], at: usize) -> f32 { f32::from_bits(u32_at(d, at)) }
fn cstr(d: &[u8], at: usize) -> String {
    let s = d.get(at..).unwrap_or_default();
    String::from_utf8_lossy(s.split(|&c| c == 0).next().unwrap_or_default()).into_owned()
}
fn ptr(p: u32) -> Option<usize> { (p >> 28 == 5).then_some((p & 0x0FFF_FFFF) as usize) }

/// The archives' key out of MaxPayne3.exe: the 32 bytes (4-aligned) that decrypt an RPF4's root entry.
pub fn find_key(exe: &[u8], rpf: &[u8]) -> Option<ArchiveKey> {
    if rpf.get(0..4) != Some(b"RPF4") || rpf.len() < 0x810 { return None; }
    let count = u32_at(rpf, 8);
    let root: [u8; 16] = rpf[0x800..0x810].try_into().ok()?;
    (0..exe.len().saturating_sub(32)).step_by(4).find_map(|i| {
        let k: [u8; 32] = exe[i..i + 32].try_into().unwrap();
        if k.iter().filter(|&&b| b == 0).count() > 4 { return None; }
        let key = ArchiveKey::from_bytes(&k);
        let mut e = root;
        key.decrypt(&mut e);
        (u32_at(&e, 0) == 0 && u32_at(&e, 8) & 0x8000_0000 != 0 && u32_at(&e, 12) + 1 == count).then_some(key)
    })
}

pub struct Entry {
    pub path: String,
    offset: usize,
    size: usize,
    flags: u32,
}

/// An RPF4's files (paths with their folders).
pub fn entries(rpf: &[u8], key: &ArchiveKey) -> Result<Vec<Entry>, String> {
    if rpf.get(0..4) != Some(b"RPF4") { return Err("not an RPF4 archive".into()); }
    let (toc_size, count) = (u32_at(rpf, 4) as usize, u32_at(rpf, 8) as usize);
    let mut toc = rpf.get(0x800..0x800 + toc_size).ok_or("RPF4 table past the end")?.to_vec();
    if u32_at(rpf, 16) != 0 { key.decrypt(&mut toc); }
    let names = toc.get(count * 16..).ok_or("RPF4 table too small")?.to_vec();
    let mut parent = vec![usize::MAX; count];
    for i in 0..count {
        let (c, d) = (u32_at(&toc, i * 16 + 8), u32_at(&toc, i * 16 + 12));
        if c & 0x8000_0000 != 0 {
            let first = (c & 0x7FFF_FFFF) as usize;
            for k in first..(first + d as usize).min(count) { if k != i { parent[k] = i; } }
        }
    }
    let mut out = vec![];
    for i in 1..count {
        let (n, b, c, d) = (u32_at(&toc, i * 16), u32_at(&toc, i * 16 + 4), u32_at(&toc, i * 16 + 8), u32_at(&toc, i * 16 + 12));
        if c & 0x8000_0000 != 0 { continue; }
        let mut path = cstr(&names, n as usize);
        let (mut j, mut guard) = (parent[i], 0);
        while j != usize::MAX && j != 0 && guard < 64 {
            path = format!("{}/{path}", cstr(&names, u32_at(&toc, j * 16) as usize));
            j = parent[j];
            guard += 1;
        }
        out.push(Entry { path, offset: ((c & 0x7FFF_FF00) as usize) * 8, size: b as usize, flags: d });
    }
    Ok(out)
}

/// A file out of an RPF4 (a resource: its data, unpacked).
pub fn read(rpf: &[u8], e: &Entry) -> Result<Vec<u8>, String> {
    if e.flags & 0xC000_0000 == 0xC000_0000 {
        let raw = rpf.get(e.offset..e.offset + e.size).ok_or("RPF4 entry past the end")?;
        return Ok(resource::parse(raw)?.data);
    }
    let stored = (e.flags & 0x3FFF_FFFF) as usize;
    let packed = e.flags & 0x4000_0000 != 0;
    let raw = rpf.get(e.offset..e.offset + if packed { stored } else { e.size }).ok_or("RPF4 entry past the end")?;
    Ok(raw.to_vec())
}

#[derive(Clone, Debug)]
pub struct Bone {
    pub name: String,
    pub id: u16,
    pub parent: Option<usize>,
    pub pos: [f32; 3],
    pub rot: [f32; 4],
}

/// The skeleton in a fragment's data: the bone array that starts with index 0 and goes on 0xE0 a bone.
pub fn skeleton(d: &[u8]) -> Result<Vec<Bone>, String> {
    let bone_at = |o: usize| -> Option<(String, u16, u16, Option<usize>)> {
        let name_at = ptr(u32_at(d, o))?;
        if name_at >= d.len() { return None; }
        let name = cstr(d, name_at);
        if name.is_empty() || name.len() > 64 || !name.chars().all(|c| c.is_ascii_graphic()) { return None; }
        let parent = match u32_at(d, o + 0x10) { 0 => None, p => Some(ptr(p)?) };
        Some((name, u16_at(d, o + 0x14), u16_at(d, o + 0x16), parent))
    };
    for start in (0..d.len().saturating_sub(0xE0 * 3)).step_by(4) {
        let Some((n0, i0, _, p0)) = bone_at(start) else { continue };
        if i0 != 0 || p0.is_some() { continue; }
        // the next ones: index 1, 2 and their parents in the array
        let ok = (1..3).all(|k| bone_at(start + k * 0xE0).is_some_and(|(_, i, _, p)| i as usize == k && p.is_some_and(|p| p >= start && (p - start) % 0xE0 == 0)));
        if !ok { continue; }
        let mut bones = vec![];
        let mut o = start;
        while let Some((name, i, id, parent)) = bone_at(o) {
            if i as usize != bones.len() { break; }
            let parent = parent.map(|p| (p - start) / 0xE0);
            let v = |a: usize, n: usize| (0..n).map(|k| f32_at(d, o + a + k * 4)).collect::<Vec<f32>>();
            let (p, q) = (v(0x20, 3), v(0x40, 4));
            bones.push(Bone { name, id, parent, pos: [p[0], p[1], p[2]], rot: [q[0], q[1], q[2], q[3]] });
            o += 0xE0;
        }
        let _ = n0;
        if bones.len() > 10 { return Ok(bones); }
    }
    Err("no skeleton in the fragment".into())
}

/// One clip: its name, and per track (kind, bone id) every frame's values (3 a position, 4 a rotation x, y, z, w).
pub struct Clip {
    pub name: String,
    pub frames: usize,
    pub tracks: Vec<(u8, u16, Vec<Vec<f32>>)>,
}

struct Bits<'a> { d: &'a [u8], at: usize }
impl Bits<'_> {
    fn bit(&self, p: usize) -> u32 { (u32_at(self.d, self.at + (p >> 5) * 4) >> (p & 31)) & 1 }
    fn get(&self, p: usize, n: usize) -> u32 { (0..n).fold(0, |v, i| v | (self.bit(p + i) << i)) }
}

fn channel(d: &[u8], kind: u8, co: usize, frames: usize) -> Result<Vec<f32>, String> {
    Ok(match kind {
        1 => vec![f32_at(d, co); frames],
        3 => {
            let (q, off, bits) = (f32_at(d, co), f32_at(d, co + 4), u16_at(d, co + 10) as usize);
            let b = Bits { d, at: co + 12 };
            (0..frames).map(|f| b.get(f * bits, bits) as f32 * q + off).collect()
        }
        4 => {
            let (q, off) = (f32_at(d, co), f32_at(d, co + 4));
            let (n, a, fb, vb) = (u16_at(d, co + 8) as usize, u16_at(d, co + 10) as usize, u16_at(d, co + 12) as usize, u16_at(d, co + 14) as usize);
            let idx = Bits { d, at: co + 16 };
            let tab = Bits { d, at: co + 16 + n * 4 };
            let count = if vb > 0 { a * 32 / vb } else { 0 };
            (0..frames).map(|f| {
                let i = idx.get(f * fb, fb) as usize;
                (if i < count { tab.get(i * vb, vb) } else { 0 }) as f32 * q + off
            }).collect()
        }
        7 => {
            let (q, off) = (f32_at(d, co), f32_at(d, co + 4));
            let (c1, c2, c3, nch) = (d[co + 8] as usize, d[co + 9] as usize, d[co + 10] as usize, d[co + 11] as usize);
            let base = co + 12;
            let vbase = base + (c1 * nch).div_ceil(32) * 4;
            let dbase = vbase + (c2 * nch).div_ceil(32) * 4;
            let (t, v, db) = (Bits { d, at: base }, Bits { d, at: vbase }, Bits { d, at: dbase });
            let limit = d.len().saturating_sub(dbase) * 8;
            let mut out = Vec::with_capacity(frames);
            for ch in 0..nch {
                let (mut p, mut val, mut inc) = (t.get(c1 * ch, c1) as usize, v.get(c2 * ch, c2) as i64, 0i64);
                for j in 0..32 {
                    if ch * 32 + j >= frames { break; }
                    out.push(val as f32 * q + off);
                    let mut n: i64 = 0;
                    while db.bit(p) == 0 {
                        n += 1;
                        p += 1;
                        if p >= limit { return Err("a channel ran past its data".into()); }
                    }
                    p += 1;
                    for _ in 0..c3 { n = (n << 1) | db.bit(p) as i64; p += 1; }
                    if n != 0 {
                        if db.bit(p) == 1 { n = -n; }
                        p += 1;
                    }
                    inc += n;
                    val += inc;
                }
            }
            out.truncate(frames);
            while out.len() < frames { out.push(*out.last().unwrap_or(&off)); }
            out
        }
        k => return Err(format!("channel kind {k}")),
    })
}

/// An animation's tracks: (kind, bone id) -> every frame.
fn animation(d: &[u8], a: usize) -> Result<Vec<(u8, u16, Vec<Vec<f32>>)>, String> {
    let blocks = ptr(u32_at(d, a + 0x28)).ok_or("animation without blocks")?;
    let nb = u16_at(d, a + 0x2c) as usize;
    let mut out: Vec<(u8, u16, Vec<Vec<f32>>)> = vec![];
    for k in 0..nb {
        let b = ptr(u32_at(d, blocks + k * 4)).ok_or("bad block")?;
        let (frames, ntr) = (u16_at(d, b + 10) as usize, u16_at(d, b + 12) as usize);
        let mut o = b + 16;
        for _ in 0..ntr {
            let id = u32_at(d, o);
            let size = u16_at(d, o + 4) as usize * 4;
            if size == 0 { return Err("a track of no size".into()); }
            let offs: Vec<i64> = (0..4).map(|i| i16_at(d, o + 6 + i * 2) as i64).collect();
            let kinds = [d[o + 14], d[o + 15], d[o + 16], d[o + 17]];
            let (quat, drop) = (d[o + 18] != 0, d[o + 19] as usize);
            let nc = if kinds[3] != 0 { 4 } else { 3 };
            let mut ch = vec![];
            for i in 0..nc {
                let co = (o as i64 + offs[i] * 4) as usize;
                ch.push(channel(d, kinds[i], co, frames)?);
            }
            let values: Vec<Vec<f32>> = if quat && nc == 3 && (1..=4).contains(&drop) {
                // the left-out one: the positive root of what's left
                let mut q = vec![vec![0.0; frames]; 4];
                let mut src = ch.into_iter();
                for c in 0..4 {
                    if c + 1 != drop { q[c] = src.next().unwrap(); }
                }
                for f in 0..frames {
                    let s: f32 = (0..4).filter(|&c| c + 1 != drop).map(|c| q[c][f] * q[c][f]).sum();
                    q[drop - 1][f] = (1.0 - s).max(0.0).sqrt();
                }
                q
            } else { ch };
            let (kind, bone) = ((id >> 16) as u8, (id & 0xFFFF) as u16);
            match out.iter_mut().find(|t| t.0 == kind && t.1 == bone) {
                Some(t) => for (c, v) in t.2.iter_mut().zip(values) { c.extend(v); },
                None => out.push((kind, bone, values)),
            }
            o += size;
        }
    }
    Ok(out)
}

/// The clips of a clip dictionary whose names `keep` says yes to (frames at 30 a second).
pub fn clips(d: &[u8], keep: impl Fn(&str) -> bool) -> Result<Vec<Clip>, String> {
    let buckets = ptr(u32_at(d, 0x14)).ok_or("not a clip dictionary")?;
    let nb = u16_at(d, 0x18) as usize;
    let mut found = vec![];
    for i in 0..nb {
        let mut e = u32_at(d, buckets + i * 4);
        let mut guard = 0;
        while e != 0 && guard < 10000 {
            let o = ptr(e).ok_or("bad map entry")?;
            let c = ptr(u32_at(d, o + 4)).ok_or("bad clip")?;
            let name = cstr(d, ptr(u32_at(d, c + 8)).ok_or("clip without a name")?);
            let name = name.trim_end_matches(".clip").to_ascii_lowercase();
            if keep(&name) {
                if let Some(a) = ptr(u32_at(d, c + 0x28)) {
                    found.push((name, a, f32_at(d, c + 0x2c), f32_at(d, c + 0x30)));
                }
            }
            e = u32_at(d, o + 8);
            guard += 1;
        }
    }
    let mut cache: std::collections::HashMap<usize, Vec<(u8, u16, Vec<Vec<f32>>)>> = Default::default();
    let mut out = vec![];
    for (name, a, start, end) in found {
        if !cache.contains_key(&a) { cache.insert(a, animation(d, a)?); }
        let all = &cache[&a];
        let total = all.iter().map(|t| t.2.first().map_or(0, |c| c.len())).max().unwrap_or(0);
        if total == 0 { continue; }
        let f0 = ((start * 30.0).round() as usize).min(total - 1);
        let f1 = ((end * 30.0).round() as usize).clamp(f0, total - 1);
        let tracks = all.iter().map(|(k, b, ch)| (*k, *b, ch.iter().map(|c| c[f0..=f1.min(c.len() - 1)].to_vec()).collect())).collect();
        out.push(Clip { name, frames: f1 - f0 + 1, tracks });
    }
    out.sort_by(|a, b| a.name.cmp(&b.name));
    Ok(out)
}

/// The shootdodge's clips (pistol and rifle: the launches, the prone aims, the get-ups) and the skeleton, out of
/// the game's folder: MaxPayne3.exe (the key), pc/anim/clip.rpf, a ped's fragment
/// (pc/models/cdimages/streampeds/strm_mp_dlc_spp.rpf).
pub fn shootdodge(game: &std::path::Path) -> Result<(Vec<Bone>, Vec<Clip>), String> {
    let rd = |p: &str| std::fs::read(game.join(p)).map_err(|e| format!("{p}: {e}"));
    let clip_rpf = rd("pc/anim/clip.rpf")?;
    let key = find_key(&rd("MaxPayne3.exe")?, &clip_rpf).ok_or("no archive key in MaxPayne3.exe")?;
    let peds = rd("pc/models/cdimages/streampeds/strm_mp_dlc_spp.rpf")?;
    let pe = entries(&peds, &key)?;
    let frag = pe.iter().find(|e| e.path.ends_with(".wft")).ok_or("no fragment in the peds' archive")?;
    let bones = skeleton(&read(&peds, frag)?)?;
    let ce = entries(&clip_rpf, &key)?;
    let mut all = vec![];
    for dict in ["mped_pstl_core.wcd", "mped_rifle_core.wcd", "getups_pstl.wcd", "getups_rifle.wcd"] {
        let e = ce.iter().find(|e| e.path.eq_ignore_ascii_case(dict)).ok_or(format!("{dict} not in clip.rpf"))?;
        let d = read(&clip_rpf, e)?;
        all.extend(clips(&d, |n| n.contains("_sd_") || n.contains("prone") || n.contains("getup"))?);
    }
    Ok((bones, all))
}

/// The compact file the phone reads ("MP3S"): the skeleton, then the clips (f32s, little-endian).
pub fn write_dat(bones: &[Bone], clips: &[Clip]) -> Vec<u8> {
    let mut o = b"MP3S".to_vec();
    let w32 = |o: &mut Vec<u8>, v: u32| o.extend(v.to_le_bytes());
    let wf = |o: &mut Vec<u8>, v: f32| o.extend(v.to_le_bytes());
    let ws = |o: &mut Vec<u8>, s: &str| { o.push(s.len() as u8); o.extend(s.as_bytes()); };
    w32(&mut o, 1);
    w32(&mut o, bones.len() as u32);
    for b in bones {
        ws(&mut o, &b.name);
        o.extend(b.id.to_le_bytes());
        o.extend((b.parent.map(|p| p as i16).unwrap_or(-1)).to_le_bytes());
        for v in b.pos { wf(&mut o, v); }
        for v in b.rot { wf(&mut o, v); }
    }
    w32(&mut o, clips.len() as u32);
    for c in clips {
        ws(&mut o, &c.name);
        w32(&mut o, c.frames as u32);
        w32(&mut o, c.tracks.len() as u32);
        for (k, b, ch) in &c.tracks {
            o.push(*k);
            o.extend(b.to_le_bytes());
            o.push(ch.len() as u8);
            for col in ch { for f in 0..c.frames { wf(&mut o, *col.get(f).or(col.last()).unwrap_or(&0.0)); } }
        }
    }
    o
}

pub fn read_dat(d: &[u8]) -> Result<(Vec<Bone>, Vec<Clip>), String> {
    if d.get(0..4) != Some(b"MP3S") { return Err("not a shootdodge file (MP3S)".into()); }
    let mut p = 8usize;
    let need = |p: usize, n: usize| if p + n <= d.len() { Ok(()) } else { Err("shootdodge file cut short".to_string()) };
    let rs = |p: &mut usize| -> Result<String, String> {
        need(*p, 1)?;
        let n = d[*p] as usize;
        need(*p + 1, n)?;
        let s = String::from_utf8_lossy(&d[*p + 1..*p + 1 + n]).into_owned();
        *p += 1 + n;
        Ok(s)
    };
    need(p, 4)?;
    let nb = u32_at(d, p) as usize;
    p += 4;
    let mut bones = vec![];
    for _ in 0..nb {
        let name = rs(&mut p)?;
        need(p, 32)?;
        let id = u16_at(d, p);
        let parent = i16_at(d, p + 2);
        let v: Vec<f32> = (0..7).map(|k| f32_at(d, p + 4 + k * 4)).collect();
        p += 32;
        bones.push(Bone { name, id, parent: (parent >= 0).then_some(parent as usize), pos: [v[0], v[1], v[2]], rot: [v[3], v[4], v[5], v[6]] });
    }
    need(p, 4)?;
    let nc = u32_at(d, p) as usize;
    p += 4;
    let mut clips = vec![];
    for _ in 0..nc {
        let name = rs(&mut p)?;
        need(p, 8)?;
        let (frames, nt) = (u32_at(d, p) as usize, u32_at(d, p + 4) as usize);
        p += 8;
        let mut tracks = vec![];
        for _ in 0..nt {
            need(p, 4)?;
            let (k, b, n) = (d[p], u16_at(d, p + 1), d[p + 3] as usize);
            p += 4;
            need(p, n * frames * 4)?;
            let ch = (0..n).map(|c| (0..frames).map(|f| f32_at(d, p + (c * frames + f) * 4)).collect()).collect();
            p += n * frames * 4;
            tracks.push((k, b, ch));
        }
        clips.push(Clip { name, frames, tracks });
    }
    Ok((bones, clips))
}
