fn main() {
    let a: Vec<String> = std::env::args().collect();
    let d = std::fs::read(&a[1]).unwrap();
    let i = |o: usize| i32::from_le_bytes(d[o..o + 4].try_into().unwrap());
    let f = |o: usize| f32::from_bits(i(o) as u32);
    let (nb, bi) = (i(156) as usize, i(160) as usize);
    for b in 0..nb {
        let o = bi + b * 216;
        let n = { let s = &d[o + i(o) as usize..]; String::from_utf8_lossy(s.split(|&c| c == 0).next().unwrap()).to_string() };
        let m: Vec<f32> = (0..12).map(|k| f(o + 96 + k * 4)).collect();
        println!("bone {b} {n} parent {} pos {:?} p2b {:?}", i(o + 4), [f(o + 32), f(o + 36), f(o + 40)], m);
    }
    println!("flags {:x}", i(152));
}
