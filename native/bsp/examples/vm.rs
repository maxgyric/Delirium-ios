// vm <model.mdl or addon.gma#model>: a view model's body groups, materials and sequences, and a frame of each
fn main() {
    for a in std::env::args().skip(1) {
        match delirium_bsp::vmodel::open(&a, &[]) {
            Ok(i) => {
                let m = delirium_bsp::vmodel::get(i).unwrap();
                let mut o = vec![0f32; m.bones * 12];
                let mut bad = 0;
                for s in 0..200 { for c in [0.0, 0.33, 0.99] { if m.eval(s, c, None, &[], &mut o).is_err() || o.iter().any(|x| !x.is_finite() || x.abs() > 1e4) { bad += 1; } } }
                println!("{a}: {} bones, {} bytes, bad {bad}", m.bones, m.blob().len());
            }
            Err(e) => println!("{a}: {e}"),
        }
    }
}
