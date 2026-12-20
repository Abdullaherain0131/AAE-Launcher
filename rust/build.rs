fn main() {
    #[cfg(windows)]
    {
        let mut res = winresource::WindowsResource::new();
        res.set_icon("../assets/AAE.ico");
        res.set("ProductName", "AAE Launcher Rust Edition");
        res.set("FileDescription", "AAE Launcher v5.0 — Native Rust Minecraft Launcher & NetBoost");
        res.set("CompanyName", "Abdullah Asim Ersin");
        res.set("LegalCopyright", "Copyright (c) 2026 Abdullah Asim Ersin. MIT License.");
        if let Err(e) = res.compile() {
            println!("cargo:warning=winresource compile skipped: {}", e);
        }
    }
}
