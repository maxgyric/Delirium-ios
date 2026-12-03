//! Max Payne 3's shootdodge clips out of your own copy of the game into the file the phone reads:
//! cargo run --release --example mp3dat -- "D:/Steam/steamapps/common/Max Payne 3/Max Payne 3" maxpayne3_shootdodge.dat
fn main() {
    let a: Vec<String> = std::env::args().collect();
    if a.len() < 3 { eprintln!("mp3dat <Max Payne 3 folder (MaxPayne3.exe)> <out.dat>"); std::process::exit(2); }
    match delirium_anim::mp3::shootdodge(std::path::Path::new(&a[1])) {
        Ok((bones, clips)) => {
            let d = delirium_anim::mp3::write_dat(&bones, &clips);
            std::fs::write(&a[2], &d).expect("write");
            println!("{} bones, {} clips, {} bytes -> {}", bones.len(), clips.len(), d.len(), a[2]);
        }
        Err(e) => { eprintln!("{e}"); std::process::exit(1); }
    }
}
