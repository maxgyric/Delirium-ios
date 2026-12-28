//! Garry's Mod (Source engine) maps for Delirium Sandbox: a .bsp from your own game read here and written out as a
//! .glb the sandbox loads like any other map (GlbScene), cached beside its other files. Nothing of the game is in
//! here; the map is yours.
//!
//! The map's shape (brushes, brush entities, displacements), its textures (its pakfile's, your game's packs'), where
//! you start (Spawn). Water is drawn but not stood on ([nocollide] in its name).

pub mod bsp;
pub mod content;
pub mod gma;
pub mod packs;
pub mod player;
pub mod sky;
pub mod studio;
pub mod vpk;
pub mod vtf;
pub mod vmodel;
pub mod weapon;

use bsp::{Map, V3};
use std::ffi::{CStr, c_char};
use std::sync::Mutex;

/// Source's inches to metres
pub const SCALE: f32 = 0.0254;

// Source (X forward, Y left, Z up, inches) to glTF (Y up, right-handed, metres)
fn gl(v: V3) -> V3 { [v[0] * SCALE, v[2] * SCALE, -v[1] * SCALE] }
fn gln(v: V3) -> V3 { [v[0], v[2], -v[1]] }

/// The map as a .glb: a mesh a material, its nodes under one root, a "Spawn" node where you start.
/// A material's picture for the .glb: its PNG, and how it's drawn (0 opaque, 1 cut out, 2 see-through)
pub struct Tex {
    pub png: std::rc::Rc<Vec<u8>>, // shared by the materials with the same picture (a map's cubemap copies)
    pub mode: u8,
    pub tint: [f32; 3], // the material's $color
    pub two_sided: bool, // $nocull
    pub water: bool, // a water surface (its own picture, or one made from its ripples' normal map)
}

/// Is this material water? Its shader (Water, LightmappedGeneric with water's fog) or its name ("NATURE/WATER_...")
pub fn is_water(name: &str, shader: Option<&str>) -> bool {
    let n = name.to_ascii_lowercase();
    shader.map(|s| s.contains("water")).unwrap_or(false) || (n.contains("water") && !n.contains("waterfall"))
}

/// A water's ripples as a picture: its normal map lit from above (white, light and dark where the waves tilt), drawn
/// tinted and see-through by the sandbox's water shader
fn ripples(w: usize, h: usize, normal_rgba: &[u8]) -> Vec<u8> {
    let mut out = Vec::with_capacity(w * h * 4);
    for px in normal_rgba.chunks_exact(4) {
        let nx = px[0] as f32 / 127.5 - 1.0;
        let ny = px[1] as f32 / 127.5 - 1.0;
        let s = (0.74 + 1.1 * (nx * 0.6 + ny * 0.8)).clamp(0.3, 1.0);
        let v = (s * 255.0) as u8;
        out.extend_from_slice(&[v, v, v, 255]);
    }
    out
}

/// Water's tint: its colour under the surface (dark: "$fogcolor") lifted toward a clear blue-green, times its $color
fn water_tint(fog: [f32; 3], tint: [f32; 3]) -> [f32; 3] {
    let clear = [0.55, 0.72, 0.78];
    let mut c = [0.0; 3];
    for i in 0..3 { c[i] = ((fog[i] * 0.45 + clear[i] * 0.55) * tint[i]).clamp(0.05, 1.0); }
    c
}

pub fn to_glb(map: &Map, tex: &std::collections::HashMap<usize, Tex>) -> Vec<u8> {
    let mut bin: Vec<u8> = vec![];
    let mut accessors = vec![];
    let mut views = vec![];
    let mut meshes = vec![];
    let mut materials = vec![];
    let mut nodes = vec![];
    let mut children = vec![];
    let mut images = vec![];
    let mut textures = vec![];
    let mut seen: Vec<(*const Vec<u8>, usize)> = vec![]; // a picture once, its texture's number
    // the baked light: one picture, every material's "lightmap" (extras) and second texture coordinates
    let mut lm_tex = None;
    if let Some(l) = &map.lightmap {
        let png = content::png(l.w, l.h, &l.rgba);
        while bin.len() % 4 != 0 { bin.push(0); }
        let at = bin.len();
        bin.extend_from_slice(&png);
        views.push(format!(r#"{{"buffer":0,"byteOffset":{at},"byteLength":{}}}"#, png.len()));
        images.push(format!(r#"{{"bufferView":{},"mimeType":"image/png","name":"lightmap"}}"#, views.len() - 1));
        textures.push(format!(r#"{{"source":{}}}"#, images.len() - 1));
        lm_tex = Some((textures.len() - 1, l.w as f32, l.h as f32));
    }
    let mut keys: Vec<&usize> = map.batches.keys().collect();
    keys.sort();
    let push = |bytes: &[u8], target: u32, bin: &mut Vec<u8>, views: &mut Vec<String>| -> usize {
        while bin.len() % 4 != 0 { bin.push(0); }
        let at = bin.len();
        bin.extend_from_slice(bytes);
        views.push(format!(r#"{{"buffer":0,"byteOffset":{at},"byteLength":{},"target":{target}}}"#, bytes.len()));
        views.len() - 1
    };
    for &k in keys {
        let b = &map.batches[&k];
        let nocollide = k & NOCOLLIDE != 0;
        let key = k;
        let sky3d = k & SKY3D != 0;
        let ent = ent_of(k);
        let k = k & MAT_MASK;
        if b.pos.is_empty() { continue; }
        let m = &map.materials.get(k);
        let name = m.map(|m| m.name.clone()).unwrap_or_else(|| format!("material{k}"));
        let water = tex.get(&key).or_else(|| tex.get(&k)).map(|t| t.water).unwrap_or(false) || is_water(&name, None);
        let lname = name.to_ascii_lowercase();
        let glass = lname.contains("glass") || lname.contains("window");
        let (w, h) = m.map(|m| (m.width as f32, m.height as f32)).unwrap_or((64.0, 64.0));
        let n = b.pos.len();
        let mut lo = [f32::MAX; 3];
        let mut hi = [f32::MIN; 3];
        let mut pbytes = Vec::with_capacity(n * 12);
        let mut nbytes = Vec::with_capacity(n * 12);
        let mut ubytes = Vec::with_capacity(n * 8);
        let mut lbytes = Vec::with_capacity(n * 8);
        for i in 0..n {
            let p = gl(b.pos[i]);
            for a in 0..3 { lo[a] = lo[a].min(p[a]); hi[a] = hi[a].max(p[a]); }
            for v in p { pbytes.extend_from_slice(&v.to_le_bytes()); }
            for v in gln(b.nrm[i]) { nbytes.extend_from_slice(&v.to_le_bytes()); }
            for v in [b.uv[i][0] / w, b.uv[i][1] / h] { ubytes.extend_from_slice(&v.to_le_bytes()); }
            if let Some((_, lw, lh)) = lm_tex {
                let l = b.luv.get(i).copied().unwrap_or([1.0, 1.0]);
                for v in [l[0] / lw, l[1] / lh] { lbytes.extend_from_slice(&v.to_le_bytes()); }
            }
        }
        let mut ibytes = Vec::with_capacity(n * 4);
        for i in 0..n as u32 { ibytes.extend_from_slice(&i.to_le_bytes()); }
        let vp = push(&pbytes, 34962, &mut bin, &mut views);
        let vn = push(&nbytes, 34962, &mut bin, &mut views);
        let vu = push(&ubytes, 34962, &mut bin, &mut views);
        let vi = push(&ibytes, 34963, &mut bin, &mut views);
        let a0 = accessors.len();
        accessors.push(format!(r#"{{"bufferView":{vp},"componentType":5126,"count":{n},"type":"VEC3","min":[{},{},{}],"max":[{},{},{}]}}"#, lo[0], lo[1], lo[2], hi[0], hi[1], hi[2]));
        accessors.push(format!(r#"{{"bufferView":{vn},"componentType":5126,"count":{n},"type":"VEC3"}}"#));
        accessors.push(format!(r#"{{"bufferView":{vu},"componentType":5126,"count":{n},"type":"VEC2"}}"#));
        accessors.push(format!(r#"{{"bufferView":{vi},"componentType":5125,"count":{n},"type":"SCALAR"}}"#));
        let luv_acc = if lm_tex.is_some() {
            let vl = push(&lbytes, 34962, &mut bin, &mut views);
            accessors.push(format!(r#"{{"bufferView":{vl},"componentType":5126,"count":{n},"type":"VEC2"}}"#));
            format!(r#","TEXCOORD_1":{}"#, accessors.len() - 1)
        } else { String::new() };
        let lm_extra = match lm_tex { Some((t, _, _)) => format!(r#","extras":{{"lightmap":{t}}}"#), None => String::new() };
        let c = m.map(|m| m.color).unwrap_or([0.5; 3]);
        let mi = materials.len();
        // (its texture's under its own key: the 3D skybox's and water's with NOCOLLIDE in it)
        if let Some(t) = tex.get(&key).or_else(|| tex.get(&k)) {
            // its own texture (from the map's pakfile or your game's packs)
            let key = std::rc::Rc::as_ptr(&t.png);
            let ti = match seen.iter().find(|s| s.0 == key) {
                Some(s) => s.1,
                None => {
                    let vimg = push(&t.png, 0, &mut bin, &mut views);
                    if let Some(v) = views.last_mut() { *v = v.replace(r#","target":0"#, ""); }
                    images.push(format!(r#"{{"bufferView":{vimg},"mimeType":"image/png"}}"#));
                    textures.push(format!(r#"{{"source":{}}}"#, images.len() - 1));
                    seen.push((key, textures.len() - 1));
                    textures.len() - 1
                }
            };
            if water {
                // see-through, tinted by the water's own colour under its surface, its ripples moving (the sandbox's
                // water shader: "extras":{"water":true})
                let tint = water_tint(c, t.tint);
                materials.push(format!(
                    r#"{{"name":{},"pbrMetallicRoughness":{{"baseColorTexture":{{"index":{ti}}},"baseColorFactor":[{},{},{},0.55],"metallicFactor":0,"roughnessFactor":0.1}},"alphaMode":"BLEND","doubleSided":true,"extras":{{"water":true}}}}"#,
                    json(&name), tint[0], tint[1], tint[2]
                ));
            } else {
            let mode = match t.mode { 2 => r#","alphaMode":"BLEND""#, 1 => r#","alphaMode":"MASK","alphaCutoff":0.5"#, _ => "" };
            materials.push(format!(
                r#"{{"name":{},"pbrMetallicRoughness":{{"baseColorTexture":{{"index":{ti}}},"baseColorFactor":[{},{},{},1.0],"metallicFactor":0,"roughnessFactor":0.9}}{mode}{}{lm_extra}}}"#,
                json(&name), t.tint[0], t.tint[1], t.tint[2], if t.two_sided { r#","doubleSided":true"# } else { "" }
            ));
            }
        } else {
            if water {
                let tint = water_tint(c, [1.0; 3]);
                materials.push(format!(
                    r#"{{"name":{},"pbrMetallicRoughness":{{"baseColorFactor":[{},{},{},0.5],"metallicFactor":0,"roughnessFactor":0.1}},"alphaMode":"BLEND","doubleSided":true,"extras":{{"water":true}}}}"#,
                    json(&name), tint[0], tint[1], tint[2]
                ));
            } else {
            let alpha = if glass { 0.35 } else { 1.0 };
            materials.push(format!(
                r#"{{"name":{},"pbrMetallicRoughness":{{"baseColorFactor":[{},{},{},{alpha}],"metallicFactor":0,"roughnessFactor":0.9}}{}{lm_extra}}}"#,
                json(&name), c[0].clamp(0.0, 1.0), c[1].clamp(0.0, 1.0), c[2].clamp(0.0, 1.0), if alpha < 1.0 { r#","alphaMode":"BLEND""# } else { "" }
            ));
            }
        }
        let mesh_name = if sky3d { format!("{name} [sky3d] [nocollide]") } else if water || nocollide { format!("{name} [nocollide]") } else { name.clone() };
        // (an entity's own: the sandbox moves it, shows it, hides it as the map says)
        let mesh_name = match ent { Some(e) => format!("{mesh_name} [ent {e}]"), None => mesh_name };
        meshes.push(format!(r#"{{"name":{},"primitives":[{{"attributes":{{"POSITION":{a0},"NORMAL":{},"TEXCOORD_0":{}{luv_acc}}},"indices":{},"material":{mi}}}]}}"#, json(&mesh_name), a0 + 1, a0 + 2, a0 + 3));
        nodes.push(format!(r#"{{"name":{},"mesh":{}}}"#, json(&mesh_name), meshes.len() - 1));
        children.push(nodes.len());
    }
    if let Some((at, yaw)) = map.spawn() {
        // a little up: the origin is the player's feet, sometimes a few units into the floor
        let p = gl([at[0], at[1], at[2] + 4.0]);
        let r = (yaw.to_radians()) * 0.5; // about up (glTF Y: Source's turn left is the same way)
        nodes.push(format!(r#"{{"name":"Spawn","translation":[{},{},{}],"rotation":[0,{},0,{}]}}"#, p[0], p[1], p[2], r.sin(), r.cos()));
        children.push(nodes.len());
    }
    let kids: Vec<String> = children.iter().map(|c| c.to_string()).collect();
    nodes.insert(0, format!(r#"{{"name":"bsp","children":[{}]}}"#, kids.join(",")));
    while bin.len() % 4 != 0 { bin.push(0); }
    let json_text = format!(
        r#"{{"asset":{{"version":"2.0","generator":"Delirium Sandbox (Source map)"}},"scene":0,"scenes":[{{"nodes":[0]}}],"nodes":[{}],"meshes":[{}],"materials":[{}],{}"accessors":[{}],"bufferViews":[{}],"buffers":[{{"byteLength":{}}}]}}"#,
        nodes.join(","), meshes.join(","), materials.join(","),
        if images.is_empty() { String::new() } else { format!(r#""images":[{}],"textures":[{}],"#, images.join(","), textures.join(",")) },
        accessors.join(","), views.join(","), bin.len()
    );
    let mut j = json_text.into_bytes();
    while j.len() % 4 != 0 { j.push(b' '); }
    let total = 12 + 8 + j.len() + 8 + bin.len();
    let mut out = Vec::with_capacity(total);
    out.extend_from_slice(b"glTF");
    out.extend_from_slice(&2u32.to_le_bytes());
    out.extend_from_slice(&(total as u32).to_le_bytes());
    out.extend_from_slice(&(j.len() as u32).to_le_bytes());
    out.extend_from_slice(b"JSON");
    out.extend_from_slice(&j);
    out.extend_from_slice(&(bin.len() as u32).to_le_bytes());
    out.extend_from_slice(b"BIN\0");
    out.extend_from_slice(&bin);
    out
}

/// A batch key's flag: the triangles of models that aren't solid (drawn, not stood on)
pub const NOCOLLIDE: usize = 1 << 24;
/// (a batch key's flag: in the 3D skybox, drawn by a camera of its own behind the map, as Source does)
pub const SKY3D: usize = 1 << 25;
/// (a batch key's material: its low bits; an entity's own meshes have its index + 1 from bit 32: ent_key)
pub const MAT_MASK: usize = 0x00ff_ffff;
pub fn ent_key(i: usize) -> usize { (i + 1) << 32 }
pub fn ent_of(key: usize) -> Option<usize> { let e = key >> 32; (e > 0).then(|| e - 1) }

/// The map's models put in its batches (a material each of theirs, after the map's): how many placed, and which
/// models weren't found or read
fn add_props(map: &mut Map, content: &content::Content) -> (usize, Vec<String>) {
    use std::collections::HashMap;
    let props = std::mem::take(&mut map.props);
    let mut models: HashMap<String, Option<studio::Model>> = HashMap::new();
    let mut mats: HashMap<String, usize> = HashMap::new();
    let mut placed = 0;
    let mut missing = vec![];
    let find = |p: &str| content.find(p);
    let exists = |p: &str| content.find(p).is_some();
    for p in &props {
        let model = models.entry(p.model.clone()).or_insert_with(|| match studio::Model::read(&p.model, &find, &exists) {
            Ok(m) => Some(m),
            Err(_) => None,
        });
        let Some(model) = model.as_ref() else {
            if !missing.contains(&p.model) { missing.push(p.model.clone()); }
            continue;
        };
        let r = studio::angle_matrix(p.angles);
        // one in the 3D skybox: round the map, that much bigger, not stood on
        let sky = map.sky.filter(|(lo, hi, _, _)| (0..3).all(|a| p.origin[a] >= lo[a] - 1.0 && p.origin[a] <= hi[a] + 1.0));
        let (origin, scale, solid) = match sky {
            Some((_, _, o, k)) => ([(p.origin[0] - o[0]) * k, (p.origin[1] - o[1]) * k, (p.origin[2] - o[2]) * k], p.scale * k, false),
            None => (p.origin, p.scale, p.solid),
        };
        let flags = (if sky.is_some() { NOCOLLIDE | SKY3D } else if solid { 0 } else { NOCOLLIDE }) | p.ent.map(ent_key).unwrap_or(0);
        let skin = model.skins.get(p.skin).or(model.skins.first());
        for mesh in &model.meshes {
            let ti = skin.and_then(|s| s.get(mesh.material).copied()).unwrap_or(mesh.material);
            let Some(name) = model.materials.get(ti) else { continue };
            let mi = *mats.entry(name.clone()).or_insert_with(|| {
                map.materials.push(bsp::Material { name: name.clone(), color: [0.7; 3], width: 1, height: 1 });
                map.materials.len() - 1
            });
            let key = mi | flags;
            let luv = map.prop_luv;
            let b = map.batches.entry(key).or_default();
            for t in &mesh.tris {
                let v = [&model.vertices[t[0] as usize], &model.vertices[t[1] as usize], &model.vertices[t[2] as usize]];
                let pos: Vec<bsp::V3> = v.iter().map(|v| {
                    let q = studio::rotate(&r, [v.pos[0] * scale, v.pos[1] * scale, v.pos[2] * scale]);
                    [q[0] + origin[0], q[1] + origin[1], q[2] + origin[2]]
                }).collect();
                let nrm: Vec<bsp::V3> = v.iter().map(|v| studio::rotate(&r, v.nrm)).collect();
                // front faces counter-clockwise (glTF's), by the vertices' own normals
                let face = bsp::cross([pos[1][0] - pos[0][0], pos[1][1] - pos[0][1], pos[1][2] - pos[0][2]], [pos[2][0] - pos[0][0], pos[2][1] - pos[0][1], pos[2][2] - pos[0][2]]);
                let avg = [nrm[0][0] + nrm[1][0] + nrm[2][0], nrm[0][1] + nrm[1][1] + nrm[2][1], nrm[0][2] + nrm[1][2] + nrm[2][2]];
                let order = if bsp::dot(face, avg) < 0.0 { [0, 2, 1] } else { [0, 1, 2] };
                for &i in &order {
                    b.pos.push(pos[i]);
                    b.nrm.push(nrm[i]);
                    b.uv.push(v[i].uv);
                    b.luv.push(luv);
                }
            }
        }
        placed += 1;
    }
    (placed, missing)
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

/// A .bsp file to a .glb file, its textures looked for in its pakfile and under `roots` (your game's packs and
/// folders): a line about it (triangles, materials, textures found), or the reason it couldn't be.
/// The entities (each "key<TAB>value" a line, its brush model's box as "#mins"/"#maxs" in Source's units, a line
/// "--" after each, in the map's order: "[ent N]" in a mesh's name is the Nth) and the sounds they name
fn write_entities(map: &Map, content: &content::Content, glb_path: &str) -> usize {
    let mut out = String::new();
    let mut wanted: Vec<String> = vec![];
    for kv in &map.entities_kv {
        let mut origin = [0f32; 3];
        let mut model = None;
        for (k, v) in kv {
            out.push_str(&format!("{}\t{}\n", k.replace(['\t', '\n'], " "), v.replace(['\t', '\n'], " ")));
            let kl = k.to_ascii_lowercase();
            if kl == "origin" { if let Some(o) = bsp::vec3_of(v) { origin = o; } }
            if kl == "model" { model = v.strip_prefix('*').and_then(|m| m.parse::<usize>().ok()); }
            // a sound file it plays ("message" of an ambient_generic, a door's or button's noise)
            let vl = v.to_ascii_lowercase();
            if vl.ends_with(".wav") || vl.ends_with(".mp3") || vl.ends_with(".ogg") {
                let p = vl.trim_start_matches(|c: char| !c.is_ascii_alphanumeric()).replace('\\', "/");
                if !wanted.contains(&p) { wanted.push(p); }
            }
        }
        if let Some(&(lo, hi)) = model.and_then(|m| map.model_bounds.get(m)) {
            out.push_str(&format!("#mins\t{} {} {}\n#maxs\t{} {} {}\n", lo[0] + origin[0], lo[1] + origin[1], lo[2] + origin[2], hi[0] + origin[0], hi[1] + origin[1], hi[2] + origin[2]));
        }
        out.push_str("--\n");
    }
    let _ = std::fs::write(format!("{glb_path}.ents"), &out);
    let dir = std::path::PathBuf::from(format!("{glb_path}.sounds"));
    let mut n = 0;
    for p in wanted {
        let Some(b) = content.find(&format!("sound/{p}")) else { continue };
        let to = dir.join(&p);
        if let Some(d) = to.parent() { let _ = std::fs::create_dir_all(d); }
        if std::fs::write(&to, &b).is_ok() { n += 1; }
    }
    n
}

pub fn convert(bsp_path: &str, glb_path: &str, roots: &[std::path::PathBuf], max_side: usize) -> Result<String, String> {
    // a Workshop addon (.gma, maybe LZMA-packed): the map asked for ("addon.gma#maps/x.bsp") or its first, its own
    // files first for its textures
    let (bsp_path, pick) = match bsp_path.split_once('#') { Some((a, b)) => (a, Some(b.to_ascii_lowercase())), None => (bsp_path, None) };
    let (data, gma, from) = if bsp_path.to_ascii_lowercase().ends_with(".gma") {
        let g = gma::Gma::open(std::path::Path::new(bsp_path))?;
        let maps = g.maps();
        let chosen = pick.as_ref().and_then(|p| maps.iter().find(|m| *m == p || m.trim_start_matches("maps/").trim_end_matches(".bsp") == p.as_str())).or(maps.first());
        let Some(m) = chosen else {
            let models = g.order.iter().filter(|p| p.ends_with(".mdl")).count();
            return Err(if models > 0 { format!("\"{}\" has no map ({models} models: player models aren't read yet)", g.name) } else { format!("\"{}\" has no map in it", g.name) });
        };
        let d = g.read(m).unwrap_or_default();
        let from = format!("{} ({}{})", m.trim_start_matches("maps/"), g.name, if maps.len() > 1 { format!(", one of its {} maps", maps.len()) } else { String::new() });
        (d, Some(g), from)
    } else {
        (std::fs::read(bsp_path).map_err(|e| format!("{bsp_path}: {e}"))?, None, String::new())
    };
    let mut map = Map::read(&data)?;
    let pak = data.get(map.pak.0..map.pak.0 + map.pak.1).unwrap_or_default();
    let content = content::Content::new(pak, roots, gma);
    let (placed, unplaced) = add_props(&mut map, &content);
    let mut tex = std::collections::HashMap::new();
    let mut missing = vec![];
    // one decode a texture (materials share them)
    let mut done: std::collections::HashMap<String, Option<std::rc::Rc<Vec<u8>>>> = std::collections::HashMap::new();
    let mut water: Vec<(usize, [f32; 3])> = vec![];
    for &key in map.batches.keys() {
        let k = key & MAT_MASK;
        let Some(m) = map.materials.get(k) else { continue };
        let vmt = content.material(&m.name);
        let is_water = is_water(&m.name, vmt.as_ref().map(|v| v.shader.as_str()));
        // water: its colour under the surface
        if let Some(f) = vmt.as_ref().filter(|_| is_water).and_then(|v| v.fog) { water.push((k, f)); }
        let base = vmt.as_ref().and_then(|v| v.base.clone()).unwrap_or_else(|| m.name.clone());
        let base = base.replace('\\', "/").to_ascii_lowercase();
        let mut pic = done.entry(base.clone()).or_insert_with(|| {
            content.find(&format!("materials/{}.vtf", base.trim_end_matches(".vtf"))).and_then(|v| vtf::decode(&v, max_side).ok()).map(|(w, h, rgba)| std::rc::Rc::new(content::png(w, h, &rgba)))
        }).clone();
        // water with no picture of its own: its ripples (its normal map) as one
        if pic.is_none() && is_water {
            if let Some(nm) = vmt.as_ref().and_then(|v| v.normal.clone()) {
                let nm = nm.replace('\\', "/").to_ascii_lowercase();
                pic = done.entry(format!("{nm} [ripples]")).or_insert_with(|| {
                    content.find(&format!("materials/{}.vtf", nm.trim_end_matches(".vtf"))).and_then(|v| vtf::decode(&v, max_side.min(512)).ok()).map(|(w, h, rgba)| std::rc::Rc::new(content::png(w, h, &ripples(w, h, &rgba))))
                }).clone();
            }
        }
        match pic {
            Some(png) => {
                let mode = match &vmt { Some(v) if v.translucent => 2, Some(v) if v.alphatest => 1, _ => 0 };
                let tint = vmt.as_ref().map(|v| v.tint).unwrap_or([1.0; 3]);
                let two_sided = vmt.as_ref().map(|v| v.nocull).unwrap_or(false);
                tex.insert(key, Tex { png: png.clone(), mode, tint, two_sided, water: is_water });
            }
            None => if key == k && !is_water { missing.push(m.name.clone()) },
        }
    }
    for (k, c) in water { if let Some(m) = map.materials.get_mut(k) { m.color = c; } }
    let glb = to_glb(&map, &tex);
    std::fs::write(glb_path, &glb).map_err(|e| format!("{glb_path}: {e}"))?;
    // its sky, fog, sun: beside the .glb (".env": key=values; ".sky.png": the panorama)
    let mut env = sky::environment(&map.entities, map.exposure);
    let mut sky_name = String::new();
    if let Some((w, h, rgba, name)) = sky::panorama(&content, &map.entities, 2048) {
        let png_path = format!("{glb_path}.sky.png");
        if std::fs::write(&png_path, content::png(w, h, &rgba)).is_ok() {
            env.push_str(&format!("\nsky={png_path}"));
            sky_name = name;
        }
    }
    let _ = std::fs::write(format!("{glb_path}.env"), &env);
    // its entities (buttons, doors, lifts, sounds, triggers...) for the sandbox to run: ".ents", and the sounds they
    // play beside it (".sounds/<path>")
    let sounds = write_entities(&map, &content, glb_path);
    let tris: usize = map.batches.values().map(|b| b.pos.len() / 3).sum();
    missing.sort();
    Ok(format!(
        "{}v{}, light x{:.1}, {} triangles, {} materials, {} textured ({} packs{}); {} models placed{}; {}{} faces of the 3D skybox drawn round it, {} tool faces left out; {} entities, {} sounds{}",
        if from.is_empty() { String::new() } else { format!("{from}: ") }, map.version, map.exposure, tris, map.batches.len(), tex.len(), content.packs(),
        if content.missing_archives > 0 { format!(", {} of their archives missing", content.missing_archives) } else { String::new() },
        placed,
        if unplaced.is_empty() { String::new() } else { format!(" ({} models not found, e.g. {})", unplaced.len(), unplaced.iter().take(2).cloned().collect::<Vec<_>>().join(", ")) },
        if sky_name.is_empty() { String::new() } else { format!("sky {sky_name}; ") },
        map.skipped.0, map.skipped.1, map.entities_kv.len(), sounds,
        if missing.is_empty() { String::new() } else { format!("; no texture for {} (e.g. {})", missing.len(), missing.iter().take(3).cloned().collect::<Vec<_>>().join(", ")) }
    ))
}

static ERR: Mutex<String> = Mutex::new(String::new());

/// For C# (the files list): an addon's (.gma) maps, '\n' between them ("maps/x.bsp"), into `out` (`cap` bytes,
/// 0-terminated): how many maps, or -1 (dbsp_error says why).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_maps(gma: *const c_char, out: *mut u8, cap: i32) -> i32 {
    let p = if gma.is_null() { None } else { unsafe { CStr::from_ptr(gma) }.to_str().ok().map(str::to_owned) };
    let Some(p) = p else { return -1 };
    match std::panic::catch_unwind(|| gma::Gma::open(std::path::Path::new(&p)).map(|g| g.maps())) {
        Ok(Ok(maps)) => {
            let text = maps.join("\n");
            let b = text.as_bytes();
            let n = b.len().min((cap.max(1) - 1) as usize);
            if !out.is_null() {
                unsafe {
                    std::ptr::copy_nonoverlapping(b.as_ptr(), out, n);
                    *out.add(n) = 0;
                }
            }
            maps.len() as i32
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// For C# (Models.cs): `bsp` (a .bsp) written to `glb` (a .glb), its textures from its pakfile and the packs and
/// folders under `roots` ('|' between them), no bigger than `max_side`. 0, or -1 (dbsp_error says why); `dbsp_error`
/// afterwards has the line about it either way.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dbsp_convert(bsp: *const c_char, glb: *const c_char, roots: *const c_char, max_side: i32) -> i32 {
    let text = |p: *const c_char| if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) };
    let (Some(b), Some(g)) = (text(bsp), text(glb)) else {
        *ERR.lock().unwrap() = "no path".into();
        return -1;
    };
    let roots: Vec<std::path::PathBuf> = text(roots).unwrap_or_default().split('|').filter(|s| !s.is_empty()).map(std::path::PathBuf::from).collect();
    match std::panic::catch_unwind(|| convert(&b, &g, &roots, max_side.clamp(16, 4096) as usize)) {
        Ok(Ok(s)) => { *ERR.lock().unwrap() = s; 0 }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => { *ERR.lock().unwrap() = "the map reader failed (a bug: tell Claude which map)".into(); -1 }
    }
}

/// For C# (the files list): an addon's player models, "path|name" a line, into `out` (`cap` bytes, 0-terminated):
/// how many, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_models(gma: *const c_char, out: *mut u8, cap: i32) -> i32 {
    let p = if gma.is_null() { None } else { unsafe { CStr::from_ptr(gma) }.to_str().ok().map(str::to_owned) };
    let Some(p) = p else { return -1 };
    match std::panic::catch_unwind(|| gma::Gma::open(std::path::Path::new(&p)).map(|g| player::models(&g))) {
        Ok(Ok(list)) => {
            let text = list.iter().map(|(p, n)| format!("{p}|{}", n.replace(['|', '\n'], " "))).collect::<Vec<_>>().join("\n");
            let b = text.as_bytes();
            let n = b.len().min((cap.max(1) - 1) as usize);
            if !out.is_null() {
                unsafe {
                    std::ptr::copy_nonoverlapping(b.as_ptr(), out, n);
                    *out.add(n) = 0;
                }
            }
            list.len() as i32
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// For C# (Models.cs): a player model ("addon.gma#models/x.mdl") written to `glb` as a rigged .glb, its textures
/// from the addon and the packs under `roots`. 0, or -1 (dbsp_error says why); dbsp_error has the line either way.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dmdl_convert(spec: *const c_char, glb: *const c_char, roots: *const c_char, max_side: i32) -> i32 {
    let text = |p: *const c_char| if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) };
    let (Some(s), Some(g)) = (text(spec), text(glb)) else {
        *ERR.lock().unwrap() = "no path".into();
        return -1;
    };
    let roots: Vec<std::path::PathBuf> = text(roots).unwrap_or_default().split('|').filter(|s| !s.is_empty()).map(std::path::PathBuf::from).collect();
    match std::panic::catch_unwind(|| player::convert(&s, &g, &roots, max_side.clamp(16, 4096) as usize)) {
        Ok(Ok(s)) => { *ERR.lock().unwrap() = s; 0 }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => { *ERR.lock().unwrap() = "the model reader failed (a bug: tell Claude which model)".into(); -1 }
    }
}

/// For C# (the models browser): one file of an addon ("maps/thumb/gm_x.png") written to `out_path`. Its size, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_file(gma: *const c_char, path: *const c_char, out_path: *const c_char) -> i32 {
    let text = |p: *const c_char| if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) };
    let (Some(g), Some(p), Some(o)) = (text(gma), text(path), text(out_path)) else { return -1 };
    match std::panic::catch_unwind(|| -> Option<usize> {
        let a = gma::Gma::open(std::path::Path::new(&g)).ok()?;
        let b = a.read(&p.to_ascii_lowercase())?;
        std::fs::write(&o, &b).ok()?;
        Some(b.len())
    }) {
        Ok(Some(n)) => n.min(i32::MAX as usize) as i32,
        _ => -1,
    }
}

/// For C# (the models browser, on a thread of its own): every map's own picture in an addon (maps/thumb/<map>.png)
/// written to `out_dir`/<map>.png, the addon opened once (a Workshop download is LZMA-packed: seconds to unpack).
/// How many, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_thumbs(gma: *const c_char, out_dir: *const c_char) -> i32 {
    let text = |p: *const c_char| if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) };
    let (Some(g), Some(o)) = (text(gma), text(out_dir)) else { return -1 };
    match std::panic::catch_unwind(|| -> Option<i32> {
        let a = gma::Gma::open(std::path::Path::new(&g)).ok()?;
        let _ = std::fs::create_dir_all(&o);
        let mut n = 0;
        for m in a.maps() {
            let name = m.trim_start_matches("maps/").trim_end_matches(".bsp").to_string();
            for inside in [format!("maps/thumb/{name}.png"), format!("maps/{name}.png"), format!("maps/thumb/{name}.jpg")] {
                if let Some(b) = a.read(&inside) {
                    if std::fs::write(std::path::Path::new(&o).join(format!("{name}.png")), &b).is_ok() { n += 1; }
                    break;
                }
            }
        }
        Some(n)
    }) {
        Ok(Some(n)) => n,
        _ => -1,
    }
}

/// For C# (the files list, on a thread of its own): an addon's maps ("M maps/x.bsp") and player models
/// ("P models/y.mdl|Name") a line each into `out`, its maps' own pictures written to `thumb_dir`/<map>.png on the
/// way: the addon opened once (a Workshop download unpacks: seconds). How many lines, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_list(gma: *const c_char, thumb_dir: *const c_char, out: *mut u8, cap: i32) -> i32 {
    let text = |p: *const c_char| if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) };
    let Some(g) = text(gma) else { return -1 };
    let dir = text(thumb_dir).unwrap_or_default();
    match std::panic::catch_unwind(|| -> Result<Vec<String>, String> {
        let a = gma::Gma::open(std::path::Path::new(&g))?;
        let mut lines = vec![];
        if !dir.is_empty() { let _ = std::fs::create_dir_all(&dir); }
        for m in a.maps() {
            let name = m.trim_start_matches("maps/").trim_end_matches(".bsp").to_string();
            if !dir.is_empty() {
                for inside in [format!("maps/thumb/{name}.png"), format!("maps/{name}.png"), format!("maps/thumb/{name}.jpg")] {
                    if let Some(b) = a.read(&inside) {
                        let _ = std::fs::write(std::path::Path::new(&dir).join(format!("{name}.png")), &b);
                        break;
                    }
                }
            }
            lines.push(format!("M {m}"));
        }
        for (p, n) in player::models(&a) { lines.push(format!("P {p}|{}", n.replace(['|', '\n'], " "))); }
        Ok(lines)
    }) {
        Ok(Ok(lines)) => {
            let text = lines.join("\n");
            let b = text.as_bytes();
            let n = b.len().min((cap.max(1) - 1) as usize);
            if !out.is_null() {
                unsafe {
                    std::ptr::copy_nonoverlapping(b.as_ptr(), out, n);
                    *out.add(n) = 0;
                }
            }
            lines.len() as i32
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// The last line (`dbsp_convert`'s) into `out` (`cap` bytes, 0-terminated); its length.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dbsp_error(out: *mut u8, cap: i32) -> i32 {
    let e = ERR.lock().unwrap();
    let b = e.as_bytes();
    let n = b.len().min((cap.max(1) - 1) as usize);
    if !out.is_null() {
        unsafe {
            std::ptr::copy_nonoverlapping(b.as_ptr(), out, n);
            *out.add(n) = 0;
        }
    }
    n as i32
}

// ---- Garry's Mod weapons (weapon.rs; GmodLua.cs and GmodWeapons.cs) ----

fn c_text(p: *const c_char) -> Option<String> { if p.is_null() { None } else { unsafe { CStr::from_ptr(p) }.to_str().ok().map(str::to_owned) } }
fn c_roots(p: *const c_char) -> Vec<std::path::PathBuf> { c_text(p).unwrap_or_default().split('|').filter(|s| !s.is_empty()).map(std::path::PathBuf::from).collect() }
fn c_out(text: &str, out: *mut u8, cap: i32) -> i32 {
    let b = text.as_bytes();
    let n = b.len().min((cap.max(1) - 1) as usize);
    if !out.is_null() && cap > 0 {
        unsafe {
            std::ptr::copy_nonoverlapping(b.as_ptr(), out, n);
            *out.add(n) = 0;
        }
    }
    b.len().min(i32::MAX as usize) as i32
}

/// An addon's files under `prefixes` ("lua/|sound/") written below `out_dir`: how many, or -1 (dbsp_error says why).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dgma_extract(gma: *const c_char, prefixes: *const c_char, out_dir: *const c_char) -> i32 {
    let (Some(g), Some(o)) = (c_text(gma), c_text(out_dir)) else { return -1 };
    let pre = c_text(prefixes).unwrap_or_default();
    let list: Vec<&str> = pre.split('|').filter(|s| !s.is_empty()).collect();
    match std::panic::catch_unwind(|| weapon::extract(std::path::Path::new(&g), &list, std::path::Path::new(&o))) {
        Ok(Ok(n)) => n as i32,
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// What a model says of itself (weapon::info's lines) into `out`: the text's whole length (call again with more
/// room if it's `cap` or more), or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dmdl_info(spec: *const c_char, roots: *const c_char, out: *mut u8, cap: i32) -> i32 {
    let Some(s) = c_text(spec) else { return -1 };
    let r = c_roots(roots);
    match std::panic::catch_unwind(|| weapon::info(&s, &r)) {
        Ok(Ok(t)) => c_out(&t, out, cap),
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// A model as a static .glb: `gun` non-null (the muzzle attachment's name, may be empty) in a gun's frame, null in
/// Source's. 0 (dbsp_error: its line, "... muzzle x y z size ..."), or -1 (dbsp_error says why).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dmdl_static(spec: *const c_char, glb: *const c_char, roots: *const c_char, max_side: i32, gun: *const c_char) -> i32 {
    let (Some(s), Some(g)) = (c_text(spec), c_text(glb)) else { return -1 };
    let r = c_roots(roots);
    let m = c_text(gun);
    match std::panic::catch_unwind(|| weapon::convert_static(&s, &g, &r, max_side.clamp(16, 4096) as usize, m.as_deref())) {
        Ok(Ok(t)) => { *ERR.lock().unwrap() = t; 0 }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => { *ERR.lock().unwrap() = "the model reader failed (a bug: tell Claude which model)".into(); -1 }
    }
}

static PCM: Mutex<Vec<i16>> = Mutex::new(Vec::new());

/// A sound file decoded (kept till dsnd_pcm takes it): its frames, `info` [channels, rate]; or -1 (dbsp_error).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dsnd_decode(path: *const c_char, info: *mut i32) -> i32 {
    let Some(p) = c_text(path) else { return -1 };
    let ext = p.rsplit('.').next().unwrap_or("").to_ascii_lowercase();
    match std::panic::catch_unwind(|| std::fs::read(&p).map_err(|e| format!("{p}: {e}")).and_then(|b| weapon::decode_sound(b, &ext))) {
        Ok(Ok((ch, rate, pcm))) => {
            let frames = pcm.len() / ch.max(1) as usize;
            if !info.is_null() { unsafe { *info = ch as i32; *info.add(1) = rate as i32; } }
            *PCM.lock().unwrap() = pcm;
            frames as i32
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// The last decoded sound's samples into `out` (`cap` of them): how many.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dsnd_pcm(out: *mut i16, cap: i32) -> i32 {
    let mut pcm = PCM.lock().unwrap();
    let n = pcm.len().min(cap.max(0) as usize);
    if !out.is_null() { unsafe { std::ptr::copy_nonoverlapping(pcm.as_ptr(), out, n); } }
    pcm.clear();
    pcm.shrink_to_fit();
    n as i32
}

static RGBA: Mutex<Vec<u8>> = Mutex::new(Vec::new());

/// A .vtf file decoded (kept till dvtf_rgba takes it): its bytes (width * height * 4), `info` [width, height]; or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvtf_decode(path: *const c_char, max_side: i32, info: *mut i32) -> i32 {
    let Some(p) = c_text(path) else { return -1 };
    match std::panic::catch_unwind(|| weapon::vtf_file(&p, max_side.clamp(4, 4096) as usize)) {
        Ok(Ok((w, h, px))) => {
            if !info.is_null() { unsafe { *info = w as i32; *info.add(1) = h as i32; } }
            let n = px.len() as i32;
            *RGBA.lock().unwrap() = px;
            n
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// The last decoded texture's pixels into `out` (`cap` bytes): how many.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvtf_rgba(out: *mut u8, cap: i32) -> i32 {
    let mut px = RGBA.lock().unwrap();
    let n = px.len().min(cap.max(0) as usize);
    if !out.is_null() { unsafe { std::ptr::copy_nonoverlapping(px.as_ptr(), out, n); } }
    px.clear();
    px.shrink_to_fit();
    n as i32
}

/// Every addon there is (paths, a line each): their files are found wherever a model or a texture is asked for.
/// How many opened.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dpack_set(paths: *const c_char) -> i32 {
    let t = c_text(paths).unwrap_or_default();
    let l: Vec<&str> = t.split('\n').filter(|s| !s.is_empty()).collect();
    vmodel::forget();
    std::panic::catch_unwind(|| packs::set(&l) as i32).unwrap_or(-1)
}

/// A file of the addons ("materials/x.vmt"), or one on the disk, kept till dvtf_rgba takes its bytes: how many, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dpack_read(path: *const c_char) -> i32 {
    let Some(p) = c_text(path) else { return -1 };
    match packs::read(&p) { Some(b) => { let n = b.len() as i32; *RGBA.lock().unwrap() = b; n } None => -1 }
}

/// What a texture says of itself: `info` [width, height, frames, flags, 1 if it has alpha]; 0, or -1 when it isn't there.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvtf_info(path: *const c_char, info: *mut i32) -> i32 {
    let Some(p) = c_text(path) else { return -1 };
    let Some(b) = packs::head(&p, 96) else { return -1 };
    let Ok(i) = vtf::info(&b) else { return -1 };
    let f = u32::from_le_bytes(b[52..56].try_into().unwrap());
    let alpha = matches!(f, 0 | 1 | 6 | 8 | 11 | 12 | 14 | 15 | 19 | 20 | 21 | 24 | 25);
    if !info.is_null() { unsafe { for (k, v) in [i[0], i[1], i[2], i[3], alpha as i32].into_iter().enumerate() { *info.add(k) = v; } } }
    0
}

/// A texture (.vtf of the addons, or on the disk): its `frame` decoded, its largest mip at most `max_side`, kept till
/// dvtf_rgba takes it. Its bytes, `info` [width, height, frames, flags, its own width, its own height]; or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvtf_frame(path: *const c_char, max_side: i32, frame: i32, info: *mut i32) -> i32 {
    let Some(p) = c_text(path) else { return -1 };
    let r = std::panic::catch_unwind(|| {
        let b = packs::read(&p).ok_or(format!("{p}: not found"))?;
        let i = vtf::info(&b)?;
        vtf::decode_frame(&b, max_side.clamp(4, 4096) as usize, frame.max(0) as usize).map(|r| (i, r))
    });
    match r {
        Ok(Ok((i, (w, h, px)))) => {
            if !info.is_null() { unsafe { for (k, v) in [w as i32, h as i32, i[2], i[3], i[0], i[1]].into_iter().enumerate() { *info.add(k) = v; } } }
            let n = px.len() as i32;
            *RGBA.lock().unwrap() = px;
            n
        }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}

/// A model that moves (a view model, hands, a world model): its number, or -1 (dbsp_error says why).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvm_open(spec: *const c_char, roots: *const c_char) -> i32 {
    let Some(s) = c_text(spec) else { return -1 };
    let r = c_roots(roots);
    match std::panic::catch_unwind(|| vmodel::open(&s, &r)) {
        Ok(Ok(i)) => i as i32,
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => { *ERR.lock().unwrap() = "the model reader failed (a bug: tell Claude which model)".into(); -1 }
    }
}

/// Its block (vmodel.rs's write) into `out`: its whole length (call with a null `out` first).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvm_blob(model: i32, out: *mut u8, cap: i32) -> i32 {
    let Some(m) = vmodel::get(model.max(0) as usize) else { return -1 };
    let b = m.blob();
    if !out.is_null() { unsafe { std::ptr::copy_nonoverlapping(b.as_ptr(), out, b.len().min(cap.max(0) as usize)); } }
    b.len() as i32
}

/// Its bones in its own space (Source's axes, inches; 3 rows of 4 numbers each) in sequence `seq` at `cycle` (0-1),
/// the last sequence `from` (-1: none) at `from_cycle` still there by `fade`; `params`: its pose parameters, 0-1.
/// 0, or -1.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn dvm_eval(model: i32, seq: i32, cycle: f32, from: i32, from_cycle: f32, fade: f32, params: *const f32, nparams: i32, out: *mut f32, cap: i32) -> i32 {
    let Some(m) = vmodel::get(model.max(0) as usize) else { return -1 };
    if out.is_null() { return -1; }
    let ps: Vec<f32> = if params.is_null() { vec![] } else { unsafe { std::slice::from_raw_parts(params, nparams.clamp(0, 64) as usize) }.to_vec() };
    let mut buf = vec![0f32; m.bones * 12];
    let r = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| m.eval(seq.max(0) as usize, cycle, (from >= 0).then_some((from as usize, from_cycle, fade)), &ps, &mut buf)));
    match r {
        Ok(Ok(())) => { unsafe { std::ptr::copy_nonoverlapping(buf.as_ptr(), out, buf.len().min(cap.max(0) as usize)); } 0 }
        Ok(Err(e)) => { *ERR.lock().unwrap() = e; -1 }
        Err(_) => -1,
    }
}
