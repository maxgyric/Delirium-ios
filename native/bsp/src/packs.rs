//! Every addon the sandbox has (.gma), kept open: any file of any of them by its path ("materials/x.vtf"), read where
//! it lies in its .gma (nothing unpacked to disk). A weapon's textures, its base's animations, a hands model may each
//! be in another addon.
use crate::gma::Gma;
use std::collections::HashMap;
use std::path::Path;
use std::sync::{Arc, Mutex};

struct Packs { list: Vec<(String, Arc<Gma>)>, index: HashMap<String, usize> }
static PACKS: Mutex<Option<Packs>> = Mutex::new(None);

/// The addons, in order (the first that has a file wins); ones already open are kept as they are
pub fn set(paths: &[&str]) -> usize {
    let mut had: HashMap<String, Arc<Gma>> = HashMap::new();
    if let Ok(mut p) = PACKS.lock() { if let Some(o) = p.take() { for (k, g) in o.list { had.insert(k, g); } } }
    let mut list = vec![];
    let mut index = HashMap::new();
    for p in paths {
        let g = match had.remove(*p) { Some(g) => g, None => match Gma::open(Path::new(p)) { Ok(g) => Arc::new(g), Err(_) => continue } };
        for f in &g.order { index.entry(f.clone()).or_insert(list.len()); }
        list.push((p.to_string(), g));
    }
    let n = list.len();
    if let Ok(mut p) = PACKS.lock() { *p = Some(Packs { list, index }); }
    n
}

pub fn find(path: &str) -> Option<Vec<u8>> {
    let g = {
        let p = PACKS.lock().ok()?;
        let p = p.as_ref()?;
        p.list[*p.index.get(path)?].1.clone()
    };
    g.read(path)
}

/// A file by what the sandbox calls it: a path on the disk, or a path in one of the addons
pub fn read(spec: &str) -> Option<Vec<u8>> {
    let low = spec.replace('\\', "/");
    find(low.trim_start_matches('/').to_ascii_lowercase().as_str()).or_else(|| std::fs::read(spec).ok())
}

/// A file's first bytes (a texture's header: how big it is, without reading the megabytes after)
pub fn head(spec: &str, n: usize) -> Option<Vec<u8>> {
    let low = spec.replace('\\', "/").trim_start_matches('/').to_ascii_lowercase();
    let g = PACKS.lock().ok().and_then(|p| p.as_ref().and_then(|p| p.index.get(&low).map(|&i| p.list[i].1.clone())));
    if let Some(g) = g { return g.head(&low, n); }
    use std::io::Read;
    let mut f = std::fs::File::open(spec).ok()?;
    let mut b = vec![0u8; n];
    let k = f.read(&mut b).ok()?;
    b.truncate(k);
    Some(b)
}
