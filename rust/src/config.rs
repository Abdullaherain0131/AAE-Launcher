use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
use std::fs::{self, File};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use sysinfo::System;
use zip::write::SimpleFileOptions;
use zip::{CompressionMethod, ZipArchive, ZipWriter};

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct AccountsFile {
    #[serde(default)]
    pub accounts: Vec<serde_json::Value>,
    #[serde(default)]
    pub selected: Option<String>,
    #[serde(default)]
    pub offline: Vec<String>,
    #[serde(default)]
    pub offline_selected: String,
}

impl Default for AccountsFile {
    fn default() -> Self {
        Self {
            accounts: vec![],
            selected: None,
            offline: vec!["PROAAE".to_string()],
            offline_selected: "PROAAE".to_string(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ServerEntry {
    pub name: String,
    pub address: String,
    #[serde(skip)]
    pub ping_ms: Option<u128>,
    #[serde(skip)]
    pub ping_failed: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct LauncherConfig {
    pub github_repo: String,
    pub accent: String,
    pub language: String,
    pub skin_model: String,
    pub use_netboost: bool,
    pub mouse_lock: bool,
    pub servers: Vec<ServerEntry>,
}

impl Default for LauncherConfig {
    fn default() -> Self {
        Self {
            github_repo: "Abdullaherain0131/AAE-Launcher".to_string(),
            accent: "VioletCyan".to_string(),
            language: "TR".to_string(),
            skin_model: "classic".to_string(),
            use_netboost: true,
            mouse_lock: true,
            servers: vec![
                ServerEntry { name: "Mineberry Network [PvP & BedWars]".into(), address: "mc.mineberry.org".into(), ping_ms: None, ping_failed: false },
                ServerEntry { name: "PikaNetwork [BedWars & SkyWars]".into(), address: "play.pika-network.net".into(), ping_ms: None, ping_failed: false },
                ServerEntry { name: "JartexNetwork [Practice & PvP]".into(), address: "play.jartexnetwork.com".into(), ping_ms: None, ping_failed: false },
                ServerEntry { name: "BlockDrop Network [Offline PvP]".into(), address: "mc.blockdrop.org".into(), ping_ms: None, ping_failed: false },
                ServerEntry { name: "HeraMC [BedWars & Duels]".into(), address: "play.heramc.net".into(), ping_ms: None, ping_failed: false },
            ],
        }
    }
}

#[derive(Debug, Clone)]
pub struct GameSettings {
    pub present_mode: String,
    pub render_distance: String,
    pub simulation_distance: String,
    pub workers: String,
    pub gpu_culling: bool,
    pub shadow_cache: bool,
    pub fast_save: bool,
    pub pregen: bool,
    pub fullbright: bool,
    pub zoom: bool,
    pub hud_fps: bool,
    pub hud_ping: bool,
    pub hud_keys: bool,
    pub hud_cps: bool,
    pub hud_armour: bool,
    pub low_fire: bool,
    pub clear_water: bool,
    pub mouse_tweaks: bool,
    pub three_d_skin: bool,
}

impl Default for GameSettings {
    fn default() -> Self {
        Self {
            present_mode: "immediate".into(),
            render_distance: "6".into(),
            simulation_distance: "5".into(),
            workers: "2".into(),
            gpu_culling: true,
            shadow_cache: true,
            fast_save: true,
            pregen: true,
            fullbright: true,
            zoom: true,
            hud_fps: true,
            hud_ping: true,
            hud_keys: true,
            hud_cps: true,
            hud_armour: true,
            low_fire: true,
            clear_water: true,
            mouse_tweaks: true,
            three_d_skin: true,
        }
    }
}

pub struct AppPaths {
    pub launcher_data: PathBuf,
    pub game_dir: PathBuf,
}

impl AppPaths {
    pub fn detect() -> Self {
        let appdata = std::env::var("APPDATA")
            .map(PathBuf::from)
            .unwrap_or_else(|_| PathBuf::from("."));
        let launcher_data = appdata.join("horizon-launcher");
        let game_dir = appdata.join("horizon");
        let _ = fs::create_dir_all(&launcher_data);
        let _ = fs::create_dir_all(game_dir.join("skins"));
        let _ = fs::create_dir_all(game_dir.join("capes"));
        let _ = fs::create_dir_all(game_dir.join("saves"));
        let _ = fs::create_dir_all(game_dir.join("aae-backups"));
        let _ = fs::create_dir_all(game_dir.join("resourcepacks"));
        Self { launcher_data, game_dir }
    }

    pub fn accounts_path(&self) -> PathBuf {
        self.launcher_data.join("accounts.json")
    }

    pub fn settings_json_path(&self) -> PathBuf {
        self.launcher_data.join("settings.json")
    }

    pub fn v5_config_path(&self) -> PathBuf {
        self.launcher_data.join("aae-rust-config.json")
    }

    /// Dynamically resolves the selected Rust version folder from settings.json or falls back to scanning versions/.
    pub fn resolve_rust_version_dir(&self) -> Option<(String, PathBuf, PathBuf)> {
        let versions_root = self.launcher_data.join("versions");
        if let Ok(txt) = fs::read_to_string(self.settings_json_path()) {
            if let Ok(val) = serde_json::from_str::<serde_json::Value>(&txt) {
                if let Some(sel) = val.get("selected").and_then(|v| v.as_str()) {
                    let vdir = versions_root.join(sel);
                    if vdir.join("horizon-client.exe").exists() {
                        if let Some(res) = Self::find_resources_dir(&vdir) {
                            return Some((sel.to_string(), vdir, res));
                        }
                    }
                }
            }
        }
        if let Ok(entries) = fs::read_dir(&versions_root) {
            for ent in entries.flatten() {
                let vdir = ent.path();
                if vdir.join("horizon-client.exe").exists() {
                    if let Some(res) = Self::find_resources_dir(&vdir) {
                        let name = ent.file_name().to_string_lossy().to_string();
                        return Some((name, vdir, res));
                    }
                }
            }
        }
        None
    }

    fn find_resources_dir(version_dir: &Path) -> Option<PathBuf> {
        let local_client = version_dir.join(".local").join("horizon-client");
        if let Ok(entries) = fs::read_dir(local_client) {
            for ent in entries.flatten() {
                let p = ent.path();
                if p.join("horizon-data.bin").exists() || p.join("assets").exists() {
                    return Some(p);
                }
            }
        }
        None
    }
}

pub fn load_accounts(path: &Path) -> AccountsFile {
    if let Ok(txt) = fs::read_to_string(path) {
        if let Ok(mut acc) = serde_json::from_str::<AccountsFile>(&txt) {
            if acc.offline.is_empty() {
                acc.offline.push("PROAAE".to_string());
            }
            if !acc.offline.contains(&acc.offline_selected) {
                acc.offline_selected = acc.offline[0].clone();
            }
            return acc;
        }
    }
    AccountsFile::default()
}

pub fn save_accounts(path: &Path, acc: &AccountsFile) {
    if let Ok(txt) = serde_json::to_string_pretty(acc) {
        let _ = fs::write(path, txt);
    }
}

pub fn load_launcher_config(path: &Path) -> LauncherConfig {
    if let Ok(txt) = fs::read_to_string(path) {
        if let Ok(cfg) = serde_json::from_str::<LauncherConfig>(&txt) {
            return cfg;
        }
    }
    LauncherConfig::default()
}

pub fn save_launcher_config(path: &Path, cfg: &LauncherConfig) {
    if let Ok(txt) = serde_json::to_string_pretty(cfg) {
        let _ = fs::write(path, txt);
    }
}

pub fn read_kv_file(path: &Path) -> BTreeMap<String, String> {
    let mut map = BTreeMap::new();
    if let Ok(txt) = fs::read_to_string(path) {
        for line in txt.lines() {
            if let Some((k, v)) = line.split_once(':') {
                map.insert(k.trim().to_string(), v.trim().to_string());
            }
        }
    }
    map
}

pub fn write_kv_updates(path: &Path, updates: &[(&str, &str)]) -> Result<(), String> {
    let mut lines: Vec<String> = fs::read_to_string(path)
        .map(|s| s.lines().map(|l| l.to_string()).collect())
        .unwrap_or_default();
    let mut written = std::collections::HashSet::new();

    for line in &mut lines {
        let key_opt = line.split_once(':').map(|(k, _)| k.trim().to_string());
        if let Some(key) = key_opt {
            for &(uk, uv) in updates {
                if key.eq_ignore_ascii_case(uk) {
                    *line = format!("{}:{}", uk, uv);
                    written.insert(uk);
                    break;
                }
            }
        }
    }
    for &(uk, uv) in updates {
        if !written.contains(uk) {
            lines.push(format!("{}:{}", uk, uv));
        }
    }
    fs::write(path, lines.join("\n") + "\n").map_err(|e| e.to_string())
}

pub fn load_game_settings(game_dir: &Path) -> GameSettings {
    let gfx = read_kv_file(&game_dir.join("horizon-graphics.txt"));
    let ext = read_kv_file(&game_dir.join("horizon-extras.txt"));
    let opt = read_kv_file(&game_dir.join("options.txt"));

    let b = |m: &BTreeMap<String, String>, k: &str, def: bool| -> bool {
        m.get(k).map(|v| v.eq_ignore_ascii_case("true")).unwrap_or(def)
    };

    GameSettings {
        present_mode: gfx.get("presentMode").cloned().unwrap_or_else(|| "immediate".into()),
        render_distance: opt.get("renderDistance").cloned().unwrap_or_else(|| "6".into()),
        simulation_distance: opt.get("simulationDistance").cloned().unwrap_or_else(|| "5".into()),
        workers: gfx.get("workers").cloned().unwrap_or_else(|| "2".into()),
        gpu_culling: b(&gfx, "gpuCulling", true),
        shadow_cache: b(&gfx, "shadowCache", true),
        fast_save: !b(&opt, "syncChunkWrites", false),
        pregen: b(&ext, "pregen", true),
        fullbright: b(&ext, "fullbright", true),
        zoom: b(&ext, "zoom", true),
        hud_fps: b(&ext, "hudFps", true),
        hud_ping: b(&ext, "hudPing", true),
        hud_keys: b(&ext, "hudKeys", true),
        hud_cps: b(&ext, "hudCps", true),
        hud_armour: b(&ext, "hudArmour", true),
        low_fire: ext.get("lowFire").map(|v| v != "0").unwrap_or(true),
        clear_water: b(&ext, "clearWater", true),
        mouse_tweaks: b(&ext, "mouseTweaks", true),
        three_d_skin: b(&ext, "threeDSkinLayers", true),
    }
}

pub fn save_game_settings(game_dir: &Path, s: &GameSettings) -> Result<(), String> {
    let tf = |v: bool| if v { "true" } else { "false" };
    write_kv_updates(
        &game_dir.join("horizon-graphics.txt"),
        &[
            ("preset", "custom"),
            ("presentMode", &s.present_mode),
            ("workers", &s.workers),
            ("gpuCulling", tf(s.gpu_culling)),
            ("shadowCache", tf(s.shadow_cache)),
            ("caveCulling", "true"),
            ("chunkUpdates", "1"),
            ("uploadBudgetKiB", "8192"),
            ("framePacing", "efficient"),
        ],
    )?;

    write_kv_updates(
        &game_dir.join("horizon-extras.txt"),
        &[
            ("pregen", tf(s.pregen)),
            ("fullbright", tf(s.fullbright)),
            ("zoom", tf(s.zoom)),
            ("zoomKey", "key.keyboard.c"),
            ("fps", tf(s.hud_fps)),
            ("hudFps", tf(s.hud_fps)),
            ("hudPing", tf(s.hud_ping)),
            ("keystrokes", tf(s.hud_keys)),
            ("hudKeys", tf(s.hud_keys)),
            ("hudCps", tf(s.hud_cps)),
            ("keystrokesCps", tf(s.hud_cps)),
            ("hudArmour", tf(s.hud_armour)),
            ("hudArmourPercent", tf(s.hud_armour)),
            ("lowFire", if s.low_fire { "25" } else { "0" }),
            ("clearWater", tf(s.clear_water)),
            ("mouseTweaks", tf(s.mouse_tweaks)),
            ("threeDSkinLayers", tf(s.three_d_skin)),
            ("discordPresence", "false"),
            ("horizonMarks", "false"),
        ],
    )?;

    let vsync = if s.present_mode == "fifo" { "true" } else { "false" };
    let sync_writes = if s.fast_save { "false" } else { "true" };
    let gamma = if s.fullbright { "16.0" } else { "1.0" };
    write_kv_updates(
        &game_dir.join("options.txt"),
        &[
            ("renderDistance", &s.render_distance),
            ("simulationDistance", &s.simulation_distance),
            ("enableVsync", vsync),
            ("syncChunkWrites", sync_writes),
            ("pauseOnLostFocus", "false"),
            ("chunkSectionFadeInTime", "0.0"),
            ("gamma", gamma),
            ("maxFps", "260"),
        ],
    )
}

#[derive(Debug, Clone)]
pub struct HardwareInfo {
    pub cpu_name: String,
    pub threads: usize,
    pub ram_gb: u64,
    pub recommended_profile: String,
}

pub fn detect_hardware() -> HardwareInfo {
    let mut sys = System::new();
    sys.refresh_memory();
    sys.refresh_cpu_all();
    let threads = sys.cpus().len().max(2);
    let cpu_name = sys
        .cpus()
        .first()
        .map(|c| c.brand().trim().to_string())
        .filter(|s| !s.is_empty())
        .unwrap_or_else(|| "Bilinmeyen İşlemci".to_string());
    let ram_gb = (sys.total_memory() as f64 / (1024.0 * 1024.0 * 1024.0)).round() as u64;
    let rec = if ram_gb <= 6 || threads <= 4 {
        "Düşük Sistem / Maksimum FPS"
    } else if ram_gb >= 16 {
        "Dengeli veya Maksimum FPS"
    } else {
        "Dengeli"
    };
    HardwareInfo {
        cpu_name,
        threads,
        ram_gb,
        recommended_profile: rec.to_string(),
    }
}

pub fn list_subdirs(dir: &Path) -> Vec<String> {
    let mut out = vec![];
    if let Ok(entries) = fs::read_dir(dir) {
        for ent in entries.flatten() {
            if ent.path().is_dir() {
                out.push(ent.file_name().to_string_lossy().to_string());
            }
        }
    }
    out.sort();
    out
}

pub fn list_files_with_ext(dir: &Path, ext: &str) -> Vec<String> {
    let mut out = vec![];
    if let Ok(entries) = fs::read_dir(dir) {
        for ent in entries.flatten() {
            let p = ent.path();
            if p.is_file() {
                if let Some(e) = p.extension() {
                    if e.to_string_lossy().eq_ignore_ascii_case(ext) {
                        out.push(ent.file_name().to_string_lossy().to_string());
                    }
                }
            }
        }
    }
    out.sort();
    out
}

pub fn backup_world_zip(game_dir: &Path, world_name: &str) -> Result<String, String> {
    let src = game_dir.join("saves").join(world_name);
    if !src.is_dir() {
        return Err("Dünya klasörü bulunamadı.".into());
    }
    let ts = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0);
    let zip_name = format!("{}_{}.zip", world_name, ts);
    let dst = game_dir.join("aae-backups").join(&zip_name);
    let file = File::create(&dst).map_err(|e| e.to_string())?;
    let mut zip = ZipWriter::new(file);
    let opts = SimpleFileOptions::default().compression_method(CompressionMethod::Deflated);

    fn add_dir(zip: &mut ZipWriter<File>, base: &Path, cur: &Path, opts: SimpleFileOptions) -> Result<(), String> {
        for entry in fs::read_dir(cur).map_err(|e| e.to_string())? {
            let entry = entry.map_err(|e| e.to_string())?;
            let path = entry.path();
            let rel = path.strip_prefix(base).map_err(|e| e.to_string())?;
            let name = rel.to_string_lossy().replace('\\', "/");
            if path.is_dir() {
                zip.add_directory(format!("{}/", name), opts).map_err(|e| e.to_string())?;
                add_dir(zip, base, &path, opts)?;
            } else {
                zip.start_file(name, opts).map_err(|e| e.to_string())?;
                let mut f = File::open(&path).map_err(|e| e.to_string())?;
                let mut buf = Vec::new();
                f.read_to_end(&mut buf).map_err(|e| e.to_string())?;
                zip.write_all(&buf).map_err(|e| e.to_string())?;
            }
        }
        Ok(())
    }

    add_dir(&mut zip, &src, &src, opts)?;
    zip.finish().map_err(|e| e.to_string())?;
    Ok(zip_name)
}

pub fn restore_world_zip(game_dir: &Path, zip_name: &str) -> Result<String, String> {
    let zip_path = game_dir.join("aae-backups").join(zip_name);
    let file = File::open(&zip_path).map_err(|e| e.to_string())?;
    let mut archive = ZipArchive::new(file).map_err(|e| e.to_string())?;
    let stem = Path::new(zip_name)
        .file_stem()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_else(|| "World".into());
    let target_name = format!("{}_Restored", stem);
    let dst_dir = game_dir.join("saves").join(&target_name);
    if dst_dir.exists() {
        let _ = fs::remove_dir_all(&dst_dir);
    }
    fs::create_dir_all(&dst_dir).map_err(|e| e.to_string())?;

    for i in 0..archive.len() {
        let mut entry = archive.by_index(i).map_err(|e| e.to_string())?;
        let out_path = match entry.enclosed_name() {
            Some(p) => dst_dir.join(p),
            None => continue,
        };
        if entry.name().ends_with('/') {
            let _ = fs::create_dir_all(&out_path);
        } else {
            if let Some(parent) = out_path.parent() {
                let _ = fs::create_dir_all(parent);
            }
            let mut out_f = File::create(&out_path).map_err(|e| e.to_string())?;
            std::io::copy(&mut entry, &mut out_f).map_err(|e| e.to_string())?;
        }
    }
    Ok(target_name)
}

pub fn check_github_latest_release(repo: &str) -> Result<(String, String), String> {
    let url = format!("https://api.github.com/repos/{}/releases/latest", repo.trim());
    let resp = ureq::get(&url)
        .set("User-Agent", "AAE-Launcher-Rust/5.0")
        .call()
        .map_err(|e| e.to_string())?;
    let val: serde_json::Value = resp.into_json().map_err(|e| e.to_string())?;
    let tag = val.get("tag_name").and_then(|v| v.as_str()).unwrap_or("v5.0.0").to_string();
    let html_url = val.get("html_url").and_then(|v| v.as_str()).unwrap_or("").to_string();
    Ok((tag, html_url))
}

pub fn sync_github_cosmetics(repo: &str, game_dir: &Path) -> Result<usize, String> {
    let raw_base = format!("https://raw.githubusercontent.com/{}/main/cosmetics/", repo.trim());
    let resp = ureq::get(&format!("{}registry.json", raw_base))
        .set("User-Agent", "AAE-Launcher-Rust/5.0")
        .call()
        .map_err(|e| e.to_string())?;
    let val: serde_json::Value = resp.into_json().map_err(|e| e.to_string())?;

    let mut count = 0usize;
    for section in ["capes", "skins"] {
        if let Some(arr) = val.get(section).and_then(|v| v.as_array()) {
            for item in arr {
                if let Some(rel) = item.get("file").and_then(|v| v.as_str()) {
                    let dst = game_dir.join(rel);
                    if let Some(p) = dst.parent() {
                        let _ = fs::create_dir_all(p);
                    }
                    let dl = ureq::get(&format!("{}{}", raw_base, rel))
                        .set("User-Agent", "AAE-Launcher-Rust/5.0")
                        .call()
                        .map_err(|e| e.to_string())?;
                    let mut bytes = Vec::new();
                    dl.into_reader().read_to_end(&mut bytes).map_err(|e| e.to_string())?;
                    fs::write(&dst, bytes).map_err(|e| e.to_string())?;
                    count += 1;
                }
            }
        }
    }
    Ok(count)
}
