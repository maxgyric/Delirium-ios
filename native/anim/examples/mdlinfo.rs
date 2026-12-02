// (dev) What a Source .mdl holds: its bones and its sequences' animations.
#[path = "../src/mdl.rs"]
mod mdl;
fn main() {
    for p in std::env::args().skip(1) {
        let d = std::fs::read(&p).unwrap();
        match mdl::Mdl::read(d) {
            Ok(m) => {
                println!("{p}: {} bones, {} anims, {} seqs", m.bones.len(), m.anims.len(), m.seqs.len());
                println!("  bones: {}", m.bones.iter().map(|b| b.name.as_str()).collect::<Vec<_>>().join(", "));
                let mut s: Vec<_> = m.seqs.iter().collect();
                s.sort_by_key(|x| x.1);
                for (n, a) in s {
                    let ad = &m.anims[*a];
                    println!("  seq {n} -> anim {} '{}' {} frames @ {} fps flags {}", a, ad.name, ad.frames, ad.fps, ad.flags);
                }
                for (i, a) in m.anims.iter().enumerate() { if i < 60 { println!("  anim {i} '{}' {} frames", a.name, a.frames); } }
            }
            Err(e) => println!("{p}: {e}"),
        }
    }
}
