// vmb <model> <seq> <cycle>: its ValveBiped arm bones' distances and places in a sequence
fn main() {
    let a: Vec<String> = std::env::args().collect();
    let i = delirium_bsp::vmodel::open(&a[1], &[]).unwrap();
    let m = delirium_bsp::vmodel::get(i).unwrap();
    let mut o = vec![0f32; m.bones * 12];
    m.eval(a[2].parse().unwrap(), a[3].parse().unwrap(), None, &[], &mut o).unwrap();
    let b = m.blob();
    let i32_ = |at: usize| i32::from_le_bytes(b[at..at + 4].try_into().unwrap());
    let (mut at, n) = (8, i32_(4) as usize);
    let mut last: Option<(String, [f32; 3])> = None;
    for k in 0..n {
        let l = i32_(at) as usize;
        let name = String::from_utf8_lossy(&b[at + 4..at + 4 + l]).to_string();
        let par = i32_(at + 4 + l);
        at += 4 + l + 4 + 48;
        let p = [o[k * 12 + 3], o[k * 12 + 7], o[k * 12 + 11]];
        let c = |j: usize| [o[k * 12 + j], o[k * 12 + 4 + j], o[k * 12 + 8 + j]].map(|v| (v * 100.0).round() / 100.0);
        if name.contains("Arm") || name.contains("arm") || name.contains("Hand") || name.contains("Finger1") || name.contains("Finger0") || par < 0 {
            let d = last.as_ref().map(|(_, q)| ((0..3).map(|a| (q[a] - p[a]).powi(2)).sum::<f32>()).sqrt()).unwrap_or(0.0);
            println!("{name} <{par} at {p:.2?} x {:?} y {:?} z {:?} from last {d:.2}", c(0), c(1), c(2));
        }
        last = Some((name, p));
    }
}
