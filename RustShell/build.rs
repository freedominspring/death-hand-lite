fn main() {
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows")
        && std::env::var("CARGO_CFG_TARGET_ENV").as_deref() == Ok("msvc")
    {
        // Export the requests from the executable itself, including with LTO enabled.
        for symbol in [
            "NvOptimusEnablement",
            "AmdPowerXpressRequestHighPerformance",
        ] {
            println!("cargo:rustc-link-arg-bin=death-hand-lite-shell=/EXPORT:{symbol},DATA");
        }
    }
    println!("cargo:rerun-if-changed=build.rs");
    #[cfg(feature = "unified")]
    {
        use gl_generator::{Api, Fallbacks, GlobalGenerator, Profile, Registry};
        let file = std::path::PathBuf::from(std::env::var_os("OUT_DIR").unwrap()).join("gl33.rs");
        let mut bindings = std::fs::File::create(file).unwrap();
        Registry::new(Api::Gl, (3, 3), Profile::Core, Fallbacks::None, [])
            .write_bindings(GlobalGenerator, &mut bindings)
            .unwrap();
    }
}
