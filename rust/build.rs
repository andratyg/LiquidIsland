fn main() {
    println!("cargo:rerun-if-changed=tyg.rc");
    println!("cargo:rerun-if-changed=tyg.manifest");
    println!("cargo:rerun-if-changed=../src/Tyg.ico");
    embed_resource::compile("tyg.rc", embed_resource::NONE)
        .manifest_required()
        .unwrap();
}

