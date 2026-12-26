fn main() {
    println!("cargo:rerun-if-changed=src/lib.rs");
    println!("cargo:rerun-if-changed=build.rs");
    println!("cargo:rerun-if-env-changed=LUMYTE_NATIVE_OUTPUT");
    let target = std::env::var_os("LUMYTE_NATIVE_OUTPUT")
        .map(|directory| std::path::PathBuf::from(directory).join("NativeMethods.g.cs"))
        .unwrap_or_else(|| {
            std::path::PathBuf::from(
                "../../src/Graphics/Lumyte.Graphics.Text.Parley/Interop/NativeMethods.g.cs",
            )
        });
    std::fs::create_dir_all(target.parent().unwrap()).unwrap();
    // Cache builds write only to the declared generated-output directory.
    // Standalone Cargo retains the source-tree ABI update workflow.
    let generated =
        std::path::PathBuf::from(std::env::var_os("OUT_DIR").unwrap()).join("NativeMethods.g.cs");
    csbindgen::Builder::default()
        .input_extern_file("src/lib.rs")
        .csharp_namespace("Lumyte.Graphics.Text.Parley.Interop")
        .csharp_class_name("NativeMethods")
        .csharp_dll_name("lumyte_text_parley")
        .csharp_dll_name_if("BROWSER", "liblumyte_text_parley")
        .generate_csharp_file(&generated)
        .unwrap();
    let generated_text = std::fs::read_to_string(&generated).unwrap();
    let contents = generated_text
        .lines()
        .map(str::trim_end)
        .collect::<Vec<_>>()
        .join("\n")
        + "\n";
    let contents = contents.into_bytes();
    if std::fs::read(&target).ok().as_deref() != Some(contents.as_slice()) {
        let temporary = target.with_extension(format!("cs.{}.tmp", std::process::id()));
        std::fs::write(&temporary, contents).unwrap();
        std::fs::rename(temporary, &target).unwrap();
    }
}
