// cargo run -p delirium-bsp --example wepx -- <model spec> <out.glb> [muzzle]  (a gun's world model, or a prop)
fn main() {
    let a: Vec<String> = std::env::args().collect();
    match delirium_bsp::weapon::info(&a[1], &[]) { Ok(t) => println!("{t}"), Err(e) => println!("info: {e}") }
    let gun = a.get(3).map(|s| s.as_str());
    match delirium_bsp::weapon::convert_static(&a[1], &a[2], &[], 512, gun) { Ok(t) => println!("{t}"), Err(e) => println!("convert: {e}") }
    if let Some(s) = a.get(4) {
        match std::fs::read(s).map_err(|e| e.to_string()).and_then(|b| delirium_bsp::weapon::decode_sound(b, s.rsplit('.').next().unwrap_or(""))) {
            Ok((c, r, p)) => println!("sound: {c} ch {r} Hz {} frames", p.len() / c as usize), Err(e) => println!("sound: {e}") }
    }
}
