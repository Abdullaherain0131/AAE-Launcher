#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod config;
mod mouselock;
mod netboost;

use config::{
    backup_world_zip, check_github_latest_release, detect_hardware, list_files_with_ext,
    list_subdirs, load_accounts, load_game_settings, load_launcher_config, restore_world_zip,
    save_accounts, save_game_settings, save_launcher_config, sync_github_cosmetics, AccountsFile,
    AppPaths, GameSettings, HardwareInfo, LauncherConfig, ServerEntry,
};
use eframe::egui::{self, Color32, ColorImage, RichText, Rounding, Stroke, TextureHandle, Vec2};
use mouselock::spawn_mouse_lock_for_pid;
use netboost::{ping_server_tcp, NetBoostTunnel};
use std::fs;
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;

#[cfg(windows)]
use std::os::windows::process::CommandExt;

const APP_VERSION: &str = "5.0.0";
const LOGO_PNG: &[u8] = include_bytes!("../../assets/AAE-Logo.png");

#[derive(PartialEq, Eq, Clone, Copy)]
enum Tab {
    Home,
    Servers,
    Wardrobe,
    Settings,
    Tools,
}

struct CrashReport {
    exit_code: i32,
    hint: String,
    log_tail: String,
}

struct AAELauncherApp {
    paths: AppPaths,
    accounts: AccountsFile,
    cfg: LauncherConfig,
    settings: GameSettings,
    hw: HardwareInfo,
    tab: Tab,
    logo_tex: Option<TextureHandle>,

    // Runtime state
    status: Arc<Mutex<String>>,
    new_account_name: String,
    new_srv_name: String,
    new_srv_addr: String,
    mojang_skin_user: String,
    active_tunnel: Option<NetBoostTunnel>,
    game_running: Arc<AtomicBool>,
    crash_report: Arc<Mutex<Option<CrashReport>>>,
    ping_results: Arc<Mutex<Vec<(usize, Option<u128>)>>>,
    worlds: Vec<String>,
    selected_world: usize,
    backups: Vec<String>,
    selected_backup: usize,
    packs: Vec<String>,
    rust_engine_name: String,
}

impl AAELauncherApp {
    fn new(cc: &eframe::CreationContext<'_>) -> Self {
        let paths = AppPaths::detect();
        let accounts = load_accounts(&paths.accounts_path());
        let cfg = load_launcher_config(&paths.v5_config_path());
        let settings = load_game_settings(&paths.game_dir);
        let hw = detect_hardware();

        let rust_engine_name = paths
            .resolve_rust_version_dir()
            .map(|(n, _, _)| format!("AAE Rust 26.3 ({})", n))
            .unwrap_or_else(|| "AAE Rust 26.3 (Kurulum Bekleniyor)".into());

        let logo_tex = load_logo_texture(&cc.egui_ctx);
        let worlds = list_subdirs(&paths.game_dir.join("saves"));
        let backups = list_files_with_ext(&paths.game_dir.join("aae-backups"), "zip");
        let packs = list_files_with_ext(&paths.game_dir.join("resourcepacks"), "zip");

        let mut app = Self {
            paths,
            accounts,
            cfg,
            settings,
            hw,
            tab: Tab::Home,
            logo_tex,
            status: Arc::new(Mutex::new(
                "Hazır — Native Rust AAE Launcher v5.0 (Sıfır CMD / Yüksek Performans)".into(),
            )),
            new_account_name: String::new(),
            new_srv_name: String::new(),
            new_srv_addr: String::new(),
            mojang_skin_user: String::new(),
            active_tunnel: None,
            game_running: Arc::new(AtomicBool::new(false)),
            crash_report: Arc::new(Mutex::new(None)),
            ping_results: Arc::new(Mutex::new(Vec::new())),
            worlds,
            selected_world: 0,
            backups,
            selected_backup: 0,
            packs,
            rust_engine_name,
        };
        app.apply_theme(&cc.egui_ctx);
        app.ping_all_servers();
        app
    }

    fn accent_color(&self) -> Color32 {
        match self.cfg.accent.as_str() {
            "Emerald" => Color32::from_rgb(16, 185, 129),
            "Crimson" => Color32::from_rgb(244, 63, 94),
            _ => Color32::from_rgb(34, 211, 238), // VioletCyan
        }
    }

    fn apply_theme(&self, ctx: &egui::Context) {
        let mut visuals = egui::Visuals::dark();
        let bg_deep = Color32::from_rgb(9, 12, 22);
        let bg_panel = Color32::from_rgb(13, 18, 34);
        let bg_widget = Color32::from_rgb(22, 30, 54);
        let accent = self.accent_color();

        visuals.window_fill = bg_deep;
        visuals.panel_fill = bg_deep;
        visuals.extreme_bg_color = Color32::from_rgb(6, 8, 16);
        visuals.faint_bg_color = bg_panel;
        visuals.selection.bg_fill = Color32::from_rgb(91, 33, 182);
        visuals.selection.stroke = Stroke::new(1.0, accent);

        visuals.widgets.noninteractive.bg_fill = bg_panel;
        visuals.widgets.noninteractive.rounding = Rounding::same(10.0);
        visuals.widgets.inactive.bg_fill = bg_widget;
        visuals.widgets.inactive.rounding = Rounding::same(8.0);
        visuals.widgets.hovered.bg_fill = Color32::from_rgb(33, 45, 78);
        visuals.widgets.hovered.bg_stroke = Stroke::new(1.0, accent);
        visuals.widgets.hovered.rounding = Rounding::same(8.0);
        visuals.widgets.active.bg_fill = Color32::from_rgb(91, 33, 182);
        visuals.widgets.active.rounding = Rounding::same(8.0);

        ctx.set_visuals(visuals);
    }

    fn set_status(&self, msg: impl Into<String>) {
        if let Ok(mut s) = self.status.lock() {
            *s = msg.into();
        }
    }

    fn refresh_worlds_and_packs(&mut self) {
        self.worlds = list_subdirs(&self.paths.game_dir.join("saves"));
        self.backups = list_files_with_ext(&self.paths.game_dir.join("aae-backups"), "zip");
        self.packs = list_files_with_ext(&self.paths.game_dir.join("resourcepacks"), "zip");
        if self.selected_world >= self.worlds.len() {
            self.selected_world = 0;
        }
        if self.selected_backup >= self.backups.len() {
            self.selected_backup = 0;
        }
    }

    fn ping_all_servers(&self) {
        let targets: Vec<(usize, String)> = self
            .cfg
            .servers
            .iter()
            .enumerate()
            .map(|(i, s)| (i, s.address.clone()))
            .collect();
        let results = self.ping_results.clone();
        for (idx, addr) in targets {
            let res_arc = results.clone();
            thread::spawn(move || {
                let ms = ping_server_tcp(&addr);
                if let Ok(mut r) = res_arc.lock() {
                    r.push((idx, ms));
                }
            });
        }
    }

    fn launch_game(&mut self, server_addr: Option<&str>) {
        let Some((ver_name, ver_dir, res_dir)) = self.paths.resolve_rust_version_dir() else {
            self.set_status("Hata: AAE Rust 26.3 oyun dosyaları bulunamadı! Önce kurulum yapın.");
            return;
        };
        let exe_path = ver_dir.join("horizon-client.exe");

        // Optional Native Rust NetBoost Tunnel
        let mut final_server: Option<String> = None;
        if let Some(addr) = server_addr {
            let trimmed = addr.trim();
            if !trimmed.is_empty() {
                if self.cfg.use_netboost {
                    if let Some(old) = self.active_tunnel.take() {
                        old.stop();
                    }
                    let (host, port) = match trimmed.split_once(':') {
                        Some((h, p)) => (h, p.parse::<u16>().unwrap_or(25565)),
                        None => (trimmed, 25565),
                    };
                    match NetBoostTunnel::start(host, port) {
                        Ok(tunnel) => {
                            let lp = tunnel.local_port;
                            self.active_tunnel = Some(tunnel);
                            final_server = Some(format!("127.0.0.1:{}", lp));
                            self.set_status(format!(
                                "Rust NetBoost aktif (TCP_NODELAY 127.0.0.1:{} -> {}:{})",
                                lp, host, port
                            ));
                        }
                        Err(e) => {
                            self.set_status(format!("NetBoost uyarısı ({}), doğrudan bağlanılıyor...", e));
                            final_server = Some(trimmed.to_string());
                        }
                    }
                } else {
                    final_server = Some(trimmed.to_string());
                }
            }
        }

        let mut cmd = Command::new(&exe_path);
        cmd.current_dir(&self.paths.game_dir)
            .arg("--resources")
            .arg(&res_dir)
            .arg("--game-dir")
            .arg(&self.paths.game_dir)
            .arg("--name")
            .arg(&self.accounts.offline_selected)
            .arg("--pregen");

        if let Some(ref srv) = final_server {
            cmd.arg("--server").arg(srv);
        }

        let skin_path = self.paths.game_dir.join("skins").join("PROAAE.png");
        let cape_path = self.paths.game_dir.join("capes").join("AAE_Cape.png");
        if skin_path.exists() {
            cmd.env("HORIZON_OFFLINE_SKIN", &skin_path);
        }
        if cape_path.exists() {
            cmd.env("HORIZON_OFFLINE_CAPE", &cape_path);
        }
        cmd.env("HORIZON_OFFLINE_SKIN_MODEL", &self.cfg.skin_model);

        #[cfg(windows)]
        {
            const CREATE_NO_WINDOW: u32 = 0x08000000;
            const HIGH_PRIORITY_CLASS: u32 = 0x00000080;
            cmd.creation_flags(CREATE_NO_WINDOW | HIGH_PRIORITY_CLASS);
        }

        match cmd.spawn() {
            Ok(mut child) => {
                let pid = child.id();
                self.game_running.store(true, Ordering::Relaxed);
                if self.cfg.mouse_lock {
                    spawn_mouse_lock_for_pid(pid, self.game_running.clone());
                }
                self.set_status(format!(
                    "AAE Pro ({}) başlatıldı — Oyuncu: {} | PID: {} | Öncelik: Yüksek",
                    ver_name, self.accounts.offline_selected, pid
                ));

                let running_flag = self.game_running.clone();
                let crash_arc = self.crash_report.clone();
                let status_arc = self.status.clone();
                let log_path = self.paths.game_dir.join("logs").join("latest.log");
                let player = self.accounts.offline_selected.clone();

                thread::spawn(move || {
                    let exit = child.wait();
                    running_flag.store(false, Ordering::Relaxed);
                    match exit {
                        Ok(st) if !st.success() => {
                            let code = st.code().unwrap_or(-1);
                            let tail = fs::read_to_string(&log_path)
                                .map(|s| {
                                    let lines: Vec<&str> = s.lines().collect();
                                    let start = lines.len().saturating_sub(25);
                                    lines[start..].join("\n")
                                })
                                .unwrap_or_else(|_| "Log dosyası bulunamadı.".into());
                            let mut hint = format!("Oyun beklenmedik şekilde kapandı (Çıkış kodu: {}).", code);
                            if tail.to_lowercase().contains("vulkan") {
                                hint.push_str("\nÖneri: GPU sürücüsünü güncelleyin veya Ayarlar'dan presentMode=fifo seçin.");
                            }
                            if let Ok(mut cr) = crash_arc.lock() {
                                *cr = Some(CrashReport { exit_code: code, hint, log_tail: tail });
                            }
                        }
                        _ => {
                            if let Ok(mut s) = status_arc.lock() {
                                *s = format!("Oyun temiz kapatıldı (Oyuncu: {}).", player);
                            }
                        }
                    }
                });
            }
            Err(e) => {
                self.set_status(format!("Oyun başlatılamadı: {}", e));
            }
        }
    }

    fn apply_hardware_profile(&mut self, profile: &str) {
        let half_threads = (self.hw.threads / 2).max(2).to_string();
        match profile {
            "low" => {
                self.settings.render_distance = "5".into();
                self.settings.simulation_distance = "4".into();
                self.settings.workers = "2".into();
                self.settings.present_mode = "immediate".into();
            }
            "balanced" => {
                self.settings.render_distance = "8".into();
                self.settings.simulation_distance = "6".into();
                self.settings.workers = half_threads;
                self.settings.present_mode = "immediate".into();
            }
            _ => {
                self.settings.render_distance = "6".into();
                self.settings.simulation_distance = "5".into();
                self.settings.workers = half_threads;
                self.settings.present_mode = "immediate".into();
            }
        }
        self.settings.gpu_culling = true;
        self.settings.shadow_cache = true;
        self.settings.fast_save = true;
        match save_game_settings(&self.paths.game_dir, &self.settings) {
            Ok(()) => self.set_status(format!("Donanım profili uygulandı: {}", profile.to_uppercase())),
            Err(e) => self.set_status(format!("Profil hatası: {}", e)),
        }
    }
}

impl eframe::App for AAELauncherApp {
    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        // Apply async ping results
        if let Ok(mut pr) = self.ping_results.try_lock() {
            for (idx, ms) in pr.drain(..) {
                if let Some(s) = self.cfg.servers.get_mut(idx) {
                    s.ping_ms = ms;
                    s.ping_failed = ms.is_none();
                }
            }
        }

        let accent = self.accent_color();
        let bg_card = Color32::from_rgb(16, 22, 40);
        let border_subtle = Color32::from_rgb(35, 48, 82);

        // Top Bar
        egui::TopBottomPanel::top("top_bar")
            .exact_height(56.0)
            .frame(egui::Frame::none().fill(Color32::from_rgb(11, 15, 28)).inner_margin(egui::Margin::symmetric(16.0, 8.0)))
            .show(ctx, |ui| {
                ui.horizontal_centered(|ui| {
                    if let Some(tex) = &self.logo_tex {
                        ui.add(egui::Image::new(egui::load::SizedTexture::new(tex.id(), Vec2::new(34.0, 34.0))));
                    }
                    ui.add_space(6.0);
                    ui.label(RichText::new("AAE LAUNCHER").strong().size(18.0).color(Color32::WHITE));
                    ui.label(RichText::new(format!("v{} RUST", APP_VERSION)).strong().size(11.0).color(accent));

                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        if ui.button("Sil").clicked() && self.accounts.offline.len() > 1 {
                            let cur = self.accounts.offline_selected.clone();
                            self.accounts.offline.retain(|a| a != &cur);
                            self.accounts.offline_selected = self.accounts.offline[0].clone();
                            save_accounts(&self.paths.accounts_path(), &self.accounts);
                            self.set_status(format!("Hesap silindi. Aktif: {}", self.accounts.offline_selected));
                        }
                        if ui.button("+ Ekle").clicked() {
                            let clean: String = self
                                .new_account_name
                                .chars()
                                .filter(|c| c.is_ascii_alphanumeric() || *c == '_')
                                .collect();
                            if clean.len() >= 3 && clean.len() <= 16 {
                                if !self.accounts.offline.contains(&clean) {
                                    self.accounts.offline.push(clean.clone());
                                }
                                self.accounts.offline_selected = clean.clone();
                                save_accounts(&self.paths.accounts_path(), &self.accounts);
                                self.new_account_name.clear();
                                self.set_status(format!("Hesap eklendi: {}", clean));
                            } else {
                                self.set_status("Kullanıcı adı 3-16 karakter (harf/rakam/_) olmalı.");
                            }
                        }
                        ui.add(
                            egui::TextEdit::singleline(&mut self.new_account_name)
                                .hint_text("Yeni hesap...")
                                .desired_width(110.0),
                        );

                        egui::ComboBox::from_id_salt("account_combo")
                            .selected_text(RichText::new(&self.accounts.offline_selected).strong().color(accent))
                            .show_ui(ui, |ui| {
                                let list = self.accounts.offline.clone();
                                for acc in list {
                                    if ui.selectable_value(&mut self.accounts.offline_selected, acc.clone(), acc).clicked() {
                                        save_accounts(&self.paths.accounts_path(), &self.accounts);
                                    }
                                }
                            });
                        ui.label(RichText::new("Hesap:").color(Color32::from_rgb(148, 163, 184)));
                    });
                });
            });

        // Bottom Status Bar
        egui::TopBottomPanel::bottom("footer")
            .exact_height(30.0)
            .frame(egui::Frame::none().fill(Color32::from_rgb(8, 11, 20)).inner_margin(egui::Margin::symmetric(16.0, 6.0)))
            .show(ctx, |ui| {
                ui.horizontal(|ui| {
                    let st = self.status.lock().map(|s| s.clone()).unwrap_or_default();
                    let dot = if self.game_running.load(Ordering::Relaxed) {
                        Color32::from_rgb(34, 211, 238)
                    } else {
                        Color32::from_rgb(16, 185, 129)
                    };
                    ui.label(RichText::new("●").color(dot));
                    ui.label(RichText::new(st).size(11.5).color(Color32::from_rgb(203, 213, 225)));
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        ui.label(
                            RichText::new("© 2026 Abdullah Asım Ersin  •  MIT  •  Native Rust")
                                .size(11.0)
                                .color(Color32::from_rgb(100, 116, 139)),
                        );
                    });
                });
            });

        // Left Sidebar
        egui::SidePanel::left("sidebar")
            .exact_width(215.0)
            .frame(egui::Frame::none().fill(Color32::from_rgb(12, 16, 30)).inner_margin(egui::Margin::same(12.0)))
            .show(ctx, |ui| {
                ui.label(RichText::new("NAVİGASYON").size(10.5).strong().color(Color32::from_rgb(100, 116, 139)));
                ui.add_space(8.0);

                let navs = [
                    (Tab::Home, "Ana Sayfa"),
                    (Tab::Servers, "Sunucular & NetBoost"),
                    (Tab::Wardrobe, "Gardırop (Skin/Pelerin)"),
                    (Tab::Settings, "Ayarlar & FPS"),
                    (Tab::Tools, "Araçlar & GitHub"),
                ];
                for (t, label) in navs {
                    let selected = self.tab == t;
                    let btn = egui::Button::new(
                        RichText::new(label)
                            .size(13.5)
                            .strong()
                            .color(if selected { Color32::WHITE } else { Color32::from_rgb(148, 163, 184) }),
                    )
                    .fill(if selected { Color32::from_rgb(30, 38, 72) } else { Color32::TRANSPARENT })
                    .stroke(if selected { Stroke::new(1.0, accent) } else { Stroke::NONE })
                    .min_size(Vec2::new(190.0, 38.0));
                    if ui.add(btn).clicked() {
                        self.tab = t;
                    }
                    ui.add_space(4.0);
                }

                ui.add_space(24.0);
                egui::Frame::none()
                    .fill(bg_card)
                    .stroke(Stroke::new(1.0, border_subtle))
                    .rounding(Rounding::same(12.0))
                    .inner_margin(egui::Margin::same(12.0))
                    .show(ui, |ui| {
                        ui.label(RichText::new("HIZLI ARAÇLAR").size(10.5).strong().color(accent));
                        ui.add_space(8.0);
                        if ui.add_sized([166.0, 30.0], egui::Button::new("Oyun Klasörünü Aç")).clicked() {
                            let _ = Command::new("explorer.exe").arg(&self.paths.game_dir).spawn();
                        }
                        ui.add_space(6.0);
                        if ui
                            .add_sized(
                                [166.0, 32.0],
                                egui::Button::new(RichText::new("Hızlı Başlat").strong().color(Color32::WHITE))
                                    .fill(Color32::from_rgb(16, 120, 95)),
                            )
                            .clicked()
                        {
                            self.launch_game(None);
                        }
                    });
            });

        // Main Content
        egui::CentralPanel::default()
            .frame(egui::Frame::none().fill(Color32::from_rgb(9, 12, 22)).inner_margin(egui::Margin::same(22.0)))
            .show(ctx, |ui| {
                egui::ScrollArea::vertical().show(ui, |ui| match self.tab {
                    Tab::Home => self.ui_home(ui, bg_card, border_subtle, accent),
                    Tab::Servers => self.ui_servers(ui, bg_card, border_subtle, accent),
                    Tab::Wardrobe => self.ui_wardrobe(ui, bg_card, border_subtle, accent),
                    Tab::Settings => self.ui_settings(ui, bg_card, border_subtle, accent),
                    Tab::Tools => self.ui_tools(ui, bg_card, border_subtle, accent),
                });
            });

        // Crash Helper Modal Window
        let mut close_crash = false;
        let mut relaunch = false;
        if let Ok(guard) = self.crash_report.lock() {
            if let Some(ref cr) = *guard {
                egui::Window::new("AAE Çökme Raporlayıcı (Crash Helper)")
                    .collapsible(false)
                    .resizable(true)
                    .default_width(560.0)
                    .show(ctx, |ui| {
                        ui.label(RichText::new(format!("Çıkış Kodu: {}", cr.exit_code)).strong().color(Color32::from_rgb(244, 63, 94)));
                        ui.label(&cr.hint);
                        ui.add_space(8.0);
                        egui::ScrollArea::vertical().max_height(200.0).show(ui, |ui| {
                            ui.monospace(&cr.log_tail);
                        });
                        ui.add_space(10.0);
                        ui.horizontal(|ui| {
                            if ui.button("Logu Panoya Kopyala").clicked() {
                                ui.output_mut(|o| o.copied_text = cr.log_tail.clone());
                            }
                            if ui.button("Tekrar Başlat").clicked() {
                                relaunch = true;
                                close_crash = true;
                            }
                            if ui.button("Kapat").clicked() {
                                close_crash = true;
                            }
                        });
                    });
            }
        }
        if close_crash {
            if let Ok(mut cr) = self.crash_report.lock() {
                *cr = None;
            }
        }
        if relaunch {
            self.launch_game(None);
        }
    }
}

impl AAELauncherApp {
    fn ui_home(&mut self, ui: &mut egui::Ui, bg_card: Color32, border: Color32, accent: Color32) {
        // Hero Card
        egui::Frame::none()
            .fill(Color32::from_rgb(20, 24, 52))
            .stroke(Stroke::new(1.2, Color32::from_rgb(88, 56, 175)))
            .rounding(Rounding::same(16.0))
            .inner_margin(egui::Margin::same(22.0))
            .show(ui, |ui| {
                ui.horizontal(|ui| {
                    if let Some(tex) = &self.logo_tex {
                        ui.add(egui::Image::new(egui::load::SizedTexture::new(tex.id(), Vec2::new(72.0, 72.0))));
                        ui.add_space(14.0);
                    }
                    ui.vertical(|ui| {
                        ui.label(RichText::new("RUST EDITION • NATIVE VULKAN ENGINE").size(11.0).strong().color(accent));
                        ui.label(RichText::new("AAE Minecraft 26.3").size(28.0).strong().color(Color32::WHITE));
                        ui.label(
                            RichText::new(format!(
                                "Motor: {}  •  Oyuncu: {}  •  Sıfır .NET / Sıfır CMD",
                                self.rust_engine_name, self.accounts.offline_selected
                            ))
                            .color(Color32::from_rgb(180, 195, 220)),
                        );
                    });
                });
                ui.add_space(18.0);
                ui.horizontal(|ui| {
                    let play_btn = egui::Button::new(RichText::new("▶  OYNA").size(17.0).strong().color(Color32::WHITE))
                        .fill(Color32::from_rgb(109, 40, 217))
                        .stroke(Stroke::new(1.5, accent))
                        .rounding(Rounding::same(12.0))
                        .min_size(Vec2::new(200.0, 48.0));
                    if ui.add(play_btn).clicked() {
                        self.launch_game(None);
                    }
                    ui.add_space(12.0);
                    ui.checkbox(&mut self.cfg.use_netboost, "Rust NetBoost (TCP_NODELAY)");
                    ui.checkbox(&mut self.cfg.mouse_lock, "Akıllı Fare Kilidi (PID)");
                });
            });

        ui.add_space(16.0);

        // Info Cards Row
        ui.columns(3, |cols| {
            let cards = [
                ("DONANIM ALGILAMA", format!("{} İzlek • {} GB RAM", self.hw.threads, self.hw.ram_gb), self.hw.cpu_name.clone()),
                ("AĞ & PİNG MOTORU", "ChunkBatch 8.0 + NetBoost".into(), "Sıfır GC duraklamalı native Rust TCP_NODELAY tüneli.".into()),
                ("GITHUB EKOSİSTEMİ", self.cfg.github_repo.clone(), "Otomatik sürüm kontrolü ve ortak AAE kozmetik kataloğu.".into()),
            ];
            for (i, (title, val, desc)) in cards.into_iter().enumerate() {
                egui::Frame::none()
                    .fill(bg_card)
                    .stroke(Stroke::new(1.0, border))
                    .rounding(Rounding::same(12.0))
                    .inner_margin(egui::Margin::same(14.0))
                    .show(&mut cols[i], |ui| {
                        ui.label(RichText::new(title).size(10.0).strong().color(accent));
                        ui.add_space(4.0);
                        ui.label(RichText::new(val).size(14.0).strong().color(Color32::WHITE));
                        ui.add_space(4.0);
                        ui.label(RichText::new(desc).size(11.5).color(Color32::from_rgb(148, 163, 184)));
                    });
            }
        });
    }

    fn ui_servers(&mut self, ui: &mut egui::Ui, bg_card: Color32, border: Color32, accent: Color32) {
        ui.horizontal(|ui| {
            ui.label(RichText::new("Sunucular & Native Rust NetBoost").size(22.0).strong().color(Color32::WHITE));
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if ui.button("Tüm Pingleri Yenile").clicked() {
                    self.ping_all_servers();
                    self.set_status("Sunucu pingleri ölçülüyor...");
                }
            });
        });
        ui.add_space(10.0);

        if let Some(ref t) = self.active_tunnel {
            let kb = t.bytes_proxied.load(Ordering::Relaxed) / 1024;
            let conns = t.connections.load(Ordering::Relaxed);
            ui.label(
                RichText::new(format!(
                    "Aktif Tünel: 127.0.0.1:{} -> {}:{}  |  Bağlantı: {}  |  Aktarılan: {} KB",
                    t.local_port, t.target_host, t.target_port, conns, kb
                ))
                .color(Color32::from_rgb(16, 185, 129)),
            );
            ui.add_space(8.0);
        }

        let mut join_addr: Option<String> = None;
        let mut remove_idx: Option<usize> = None;

        for (i, srv) in self.cfg.servers.iter().enumerate() {
            egui::Frame::none()
                .fill(bg_card)
                .stroke(Stroke::new(1.0, border))
                .rounding(Rounding::same(10.0))
                .inner_margin(egui::Margin::same(12.0))
                .show(ui, |ui| {
                    ui.horizontal(|ui| {
                        ui.vertical(|ui| {
                            ui.label(RichText::new(&srv.name).strong().size(14.0).color(Color32::WHITE));
                            ui.label(RichText::new(&srv.address).size(12.0).color(Color32::from_rgb(148, 163, 184)));
                        });
                        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                            if ui.button("Sil").clicked() {
                                remove_idx = Some(i);
                            }
                            if ui
                                .add(
                                    egui::Button::new(RichText::new("NetBoost ile Bağlan").strong().color(Color32::WHITE))
                                        .fill(Color32::from_rgb(91, 33, 182)),
                                )
                                .clicked()
                            {
                                join_addr = Some(srv.address.clone());
                            }
                            let ping_txt = match srv.ping_ms {
                                Some(ms) => RichText::new(format!("{} ms", ms)).strong().color(if ms < 130 {
                                    Color32::from_rgb(16, 185, 129)
                                } else {
                                    Color32::from_rgb(245, 158, 11)
                                }),
                                None if srv.ping_failed => RichText::new("Yanıt yok").color(Color32::from_rgb(244, 63, 94)),
                                None => RichText::new("...").color(accent),
                            };
                            ui.label(ping_txt);
                        });
                    });
                });
            ui.add_space(6.0);
        }

        if let Some(i) = remove_idx {
            self.cfg.servers.remove(i);
            save_launcher_config(&self.paths.v5_config_path(), &self.cfg);
        }
        if let Some(addr) = join_addr {
            self.launch_game(Some(&addr));
        }

        ui.add_space(10.0);
        ui.horizontal(|ui| {
            ui.add(egui::TextEdit::singleline(&mut self.new_srv_name).hint_text("Sunucu Adı").desired_width(180.0));
            ui.add(egui::TextEdit::singleline(&mut self.new_srv_addr).hint_text("mc.ornek.com").desired_width(200.0));
            if ui.button("+ Sunucu Ekle").clicked() && !self.new_srv_addr.trim().is_empty() {
                let name = if self.new_srv_name.trim().is_empty() {
                    self.new_srv_addr.trim().to_string()
                } else {
                    self.new_srv_name.trim().to_string()
                };
                self.cfg.servers.push(ServerEntry {
                    name,
                    address: self.new_srv_addr.trim().to_string(),
                    ping_ms: None,
                    ping_failed: false,
                });
                self.new_srv_name.clear();
                self.new_srv_addr.clear();
                save_launcher_config(&self.paths.v5_config_path(), &self.cfg);
                self.ping_all_servers();
            }
        });
    }

    fn ui_wardrobe(&mut self, ui: &mut egui::Ui, bg_card: Color32, border: Color32, accent: Color32) {
        ui.label(RichText::new("Gardırop — Skin & AAE Pelerin Stüdyosu").size(22.0).strong().color(Color32::WHITE));
        ui.add_space(10.0);

        egui::Frame::none()
            .fill(bg_card)
            .stroke(Stroke::new(1.0, border))
            .rounding(Rounding::same(12.0))
            .inner_margin(egui::Margin::same(16.0))
            .show(ui, |ui| {
                ui.label(RichText::new("YEREL SKİN VE PELERİN YÜKLE").size(11.0).strong().color(accent));
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    if ui.button("PNG Skin Seç (PROAAE.png)").clicked() {
                        if let Some(p) = rfd::FileDialog::new().add_filter("PNG", &["png"]).pick_file() {
                            let dst = self.paths.game_dir.join("skins").join("PROAAE.png");
                            match fs::copy(&p, &dst) {
                                Ok(_) => self.set_status("Özel skin güncellendi!"),
                                Err(e) => self.set_status(format!("Skin kopyalama hatası: {}", e)),
                            }
                        }
                    }
                    if ui.button("PNG Pelerin Seç (AAE_Cape.png)").clicked() {
                        if let Some(p) = rfd::FileDialog::new().add_filter("PNG", &["png"]).pick_file() {
                            let dst = self.paths.game_dir.join("capes").join("AAE_Cape.png");
                            match fs::copy(&p, &dst) {
                                Ok(_) => self.set_status("Özel pelerin güncellendi!"),
                                Err(e) => self.set_status(format!("Pelerin kopyalama hatası: {}", e)),
                            }
                        }
                    }
                    ui.radio_value(&mut self.cfg.skin_model, "classic".into(), "Klasik (Steve)");
                    ui.radio_value(&mut self.cfg.skin_model, "slim".into(), "İnce (Alex)");
                });

                ui.add_space(12.0);
                ui.horizontal(|ui| {
                    ui.add(egui::TextEdit::singleline(&mut self.mojang_skin_user).hint_text("Mojang/Minotar kullanıcı adı...").desired_width(220.0));
                    if ui.button("İnternetten Skin İndir").clicked() && !self.mojang_skin_user.trim().is_empty() {
                        let user = self.mojang_skin_user.trim().to_string();
                        let dst = self.paths.game_dir.join("skins").join("PROAAE.png");
                        let st = self.status.clone();
                        self.set_status(format!("Skin indiriliyor: {}...", user));
                        thread::spawn(move || {
                            let url = format!("https://minotar.net/skin/{}", user);
                            match ureq::get(&url).set("User-Agent", "AAE-Launcher-Rust/5.0").call() {
                                Ok(r) => {
                                    let mut buf = Vec::new();
                                    if std::io::Read::read_to_end(&mut r.into_reader(), &mut buf).is_ok() && fs::write(&dst, buf).is_ok() {
                                        if let Ok(mut s) = st.lock() {
                                            *s = format!("Skin indirildi ve uygulandı: {}", user);
                                        }
                                    }
                                }
                                Err(e) => {
                                    if let Ok(mut s) = st.lock() {
                                        *s = format!("Skin indirilemedi: {}", e);
                                    }
                                }
                            }
                        });
                    }
                });
            });
    }

    fn ui_settings(&mut self, ui: &mut egui::Ui, bg_card: Color32, border: Color32, accent: Color32) {
        ui.label(RichText::new("Ayarlar, Performans & Donanım Profilleri").size(22.0).strong().color(Color32::WHITE));
        ui.add_space(10.0);

        egui::Frame::none()
            .fill(bg_card)
            .stroke(Stroke::new(1.0, border))
            .rounding(Rounding::same(12.0))
            .inner_margin(egui::Margin::same(16.0))
            .show(ui, |ui| {
                ui.label(
                    RichText::new(format!(
                        "Algılanan Sistem: {}  |  {} İzlek  |  {} GB RAM  •  Önerilen: {}",
                        self.hw.cpu_name, self.hw.threads, self.hw.ram_gb, self.hw.recommended_profile
                    ))
                    .color(accent),
                );
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    if ui.button("Düşük Sistem Profili").clicked() {
                        self.apply_hardware_profile("low");
                    }
                    if ui.button("Dengeli Profil").clicked() {
                        self.apply_hardware_profile("balanced");
                    }
                    if ui.button("Maksimum FPS Profili").clicked() {
                        self.apply_hardware_profile("maxfps");
                    }
                });
            });

        ui.add_space(12.0);
        egui::Frame::none()
            .fill(bg_card)
            .stroke(Stroke::new(1.0, border))
            .rounding(Rounding::same(12.0))
            .inner_margin(egui::Margin::same(16.0))
            .show(ui, |ui| {
                ui.horizontal(|ui| {
                    ui.label("Sunum Modu (Hz Kilidi):");
                    egui::ComboBox::from_id_salt("present_mode")
                        .selected_text(&self.settings.present_mode)
                        .show_ui(ui, |ui| {
                            ui.selectable_value(&mut self.settings.present_mode, "immediate".into(), "immediate (Limitsiz FPS)");
                            ui.selectable_value(&mut self.settings.present_mode, "mailbox".into(), "mailbox (Yırtılmasız)");
                            ui.selectable_value(&mut self.settings.present_mode, "fifo".into(), "fifo (VSync)");
                        });
                    ui.label("Render Mesafesi:");
                    ui.add(egui::TextEdit::singleline(&mut self.settings.render_distance).desired_width(40.0));
                    ui.label("Worker:");
                    ui.add(egui::TextEdit::singleline(&mut self.settings.workers).desired_width(40.0));
                });

                ui.add_space(10.0);
                ui.columns(2, |cols| {
                    cols[0].checkbox(&mut self.settings.gpu_culling, "GPU Culling");
                    cols[0].checkbox(&mut self.settings.shadow_cache, "Shadow Cache");
                    cols[0].checkbox(&mut self.settings.fast_save, "Hızlı Dünya Kaydı (syncChunkWrites=false)");
                    cols[0].checkbox(&mut self.settings.pregen, "Chunk Pregen");
                    cols[0].checkbox(&mut self.settings.fullbright, "Fullbright (Parlaklık)");
                    cols[0].checkbox(&mut self.settings.zoom, "Zoom (C Tuşu)");

                    cols[1].checkbox(&mut self.settings.hud_fps, "FPS Göstergesi");
                    cols[1].checkbox(&mut self.settings.hud_ping, "Ping Göstergesi");
                    cols[1].checkbox(&mut self.settings.hud_keys, "Keystrokes");
                    cols[1].checkbox(&mut self.settings.hud_cps, "CPS Göstergesi");
                    cols[1].checkbox(&mut self.settings.low_fire, "Alçak Ateş (PvP)");
                    cols[1].checkbox(&mut self.settings.clear_water, "Berrak Su");
                });

                ui.add_space(12.0);
                if ui
                    .add(
                        egui::Button::new(RichText::new("Ayarları Diske Kaydet").strong().color(Color32::WHITE))
                            .fill(Color32::from_rgb(16, 120, 95)),
                    )
                    .clicked()
                {
                    save_launcher_config(&self.paths.v5_config_path(), &self.cfg);
                    match save_game_settings(&self.paths.game_dir, &self.settings) {
                        Ok(()) => self.set_status("Tüm grafik, PvP ve oyun ayarları kaydedildi!"),
                        Err(e) => self.set_status(format!("Kaydetme hatası: {}", e)),
                    }
                }
            });
    }

    fn ui_tools(&mut self, ui: &mut egui::Ui, bg_card: Color32, border: Color32, accent: Color32) {
        ui.label(RichText::new("Araçlar, Dünya Yedekleme & GitHub").size(22.0).strong().color(Color32::WHITE));
        ui.add_space(10.0);

        // World Backup & Restore
        egui::Frame::none()
            .fill(bg_card)
            .stroke(Stroke::new(1.0, border))
            .rounding(Rounding::same(12.0))
            .inner_margin(egui::Margin::same(16.0))
            .show(ui, |ui| {
                ui.label(RichText::new("DÜNYA YEDEKLEME & KURTARMA (.ZIP)").size(11.0).strong().color(accent));
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    let cur_w = self.worlds.get(self.selected_world).cloned().unwrap_or_else(|| "Dünya yok".into());
                    egui::ComboBox::from_id_salt("worlds_cb").selected_text(&cur_w).show_ui(ui, |ui| {
                        for (i, w) in self.worlds.iter().enumerate() {
                            ui.selectable_value(&mut self.selected_world, i, w);
                        }
                    });
                    if ui.button("Yedekle (.zip)").clicked() {
                        if let Some(w) = self.worlds.get(self.selected_world).cloned() {
                            match backup_world_zip(&self.paths.game_dir, &w) {
                                Ok(z) => {
                                    self.refresh_worlds_and_packs();
                                    self.set_status(format!("Dünya yedeklendi: {}", z));
                                }
                                Err(e) => self.set_status(format!("Yedekleme hatası: {}", e)),
                            }
                        }
                    }
                    if ui.button("Yenile").clicked() {
                        self.refresh_worlds_and_packs();
                    }
                });

                ui.add_space(6.0);
                ui.horizontal(|ui| {
                    let cur_b = self.backups.get(self.selected_backup).cloned().unwrap_or_else(|| "Yedek yok".into());
                    egui::ComboBox::from_id_salt("backups_cb").selected_text(&cur_b).show_ui(ui, |ui| {
                        for (i, b) in self.backups.iter().enumerate() {
                            ui.selectable_value(&mut self.selected_backup, i, b);
                        }
                    });
                    if ui.button("Yedeği Geri Yükle").clicked() {
                        if let Some(b) = self.backups.get(self.selected_backup).cloned() {
                            match restore_world_zip(&self.paths.game_dir, &b) {
                                Ok(w) => {
                                    self.refresh_worlds_and_packs();
                                    self.set_status(format!("Dünya geri yüklendi: {}", w));
                                }
                                Err(e) => self.set_status(format!("Geri yükleme hatası: {}", e)),
                            }
                        }
                    }
                });
            });

        ui.add_space(12.0);

        // GitHub Updater, Cosmetics & Theme
        egui::Frame::none()
            .fill(bg_card)
            .stroke(Stroke::new(1.0, border))
            .rounding(Rounding::same(12.0))
            .inner_margin(egui::Margin::same(16.0))
            .show(ui, |ui| {
                ui.label(RichText::new("GITHUB GÜNCELLEYİCİ, ORTAK KOZMETİK & TEMA").size(11.0).strong().color(accent));
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    ui.label("GitHub Repo:");
                    ui.add(egui::TextEdit::singleline(&mut self.cfg.github_repo).desired_width(240.0));
                    if ui.button("Kaydet").clicked() {
                        save_launcher_config(&self.paths.v5_config_path(), &self.cfg);
                        self.set_status("GitHub repo kaydedildi.");
                    }
                });
                ui.add_space(8.0);
                ui.horizontal(|ui| {
                    if ui.button("Güncelleme Kontrol Et").clicked() {
                        let repo = self.cfg.github_repo.clone();
                        let st = self.status.clone();
                        self.set_status("GitHub Releases kontrol ediliyor...");
                        thread::spawn(move || match check_github_latest_release(&repo) {
                            Ok((tag, _url)) => {
                                if let Ok(mut s) = st.lock() {
                                    *s = format!("GitHub en güncel sürüm: {} (Mevcut: v{})", tag, APP_VERSION);
                                }
                            }
                            Err(e) => {
                                if let Ok(mut s) = st.lock() {
                                    *s = format!("Güncelleme kontrol hatası: {}", e);
                                }
                            }
                        });
                    }
                    if ui.button("Ortak AAE Pelerin/Skin Senkronize Et").clicked() {
                        let repo = self.cfg.github_repo.clone();
                        let gdir = self.paths.game_dir.clone();
                        let st = self.status.clone();
                        self.set_status("Ortak AAE kozmetikleri indiriliyor...");
                        thread::spawn(move || match sync_github_cosmetics(&repo, &gdir) {
                            Ok(n) => {
                                if let Ok(mut s) = st.lock() {
                                    *s = format!("Ortak AAE kozmetikleri senkronize edildi ({} dosya).", n);
                                }
                            }
                            Err(e) => {
                                if let Ok(mut s) = st.lock() {
                                    *s = format!("Kozmetik senkronizasyon hatası: {}", e);
                                }
                            }
                        });
                    }
                    if ui.button("+ Kaynak Paketi Ekle (.zip)").clicked() {
                        if let Some(p) = rfd::FileDialog::new().add_filter("ZIP", &["zip"]).pick_file() {
                            if let Some(fname) = p.file_name() {
                                let dst = self.paths.game_dir.join("resourcepacks").join(fname);
                                let _ = fs::copy(&p, &dst);
                                self.refresh_worlds_and_packs();
                                self.set_status(format!("Kaynak paketi eklendi ({} toplam).", self.packs.len()));
                            }
                        }
                    }
                });

                ui.add_space(10.0);
                ui.horizontal(|ui| {
                    ui.label("Tema Vurgu Rengi:");
                    for name in ["VioletCyan", "Emerald", "Crimson"] {
                        if ui.selectable_label(self.cfg.accent == name, name).clicked() {
                            self.cfg.accent = name.into();
                            save_launcher_config(&self.paths.v5_config_path(), &self.cfg);
                            self.apply_theme(ui.ctx());
                        }
                    }
                });
            });
    }
}

fn load_logo_texture(ctx: &egui::Context) -> Option<TextureHandle> {
    let img = image::load_from_memory(LOGO_PNG).ok()?.to_rgba8();
    let (w, h) = img.dimensions();
    let ci = ColorImage::from_rgba_unmultiplied([w as usize, h as usize], img.as_raw());
    Some(ctx.load_texture("aae_logo", ci, egui::TextureOptions::LINEAR))
}

fn load_window_icon() -> Option<egui::IconData> {
    let img = image::load_from_memory(LOGO_PNG).ok()?.to_rgba8();
    let (w, h) = img.dimensions();
    Some(egui::IconData {
        rgba: img.into_raw(),
        width: w,
        height: h,
    })
}

fn main() -> eframe::Result<()> {
    let mut viewport = egui::ViewportBuilder::default()
        .with_title("AAE Launcher v5.0 — Rust Edition")
        .with_inner_size([1120.0, 690.0])
        .with_min_inner_size([960.0, 600.0]);
    if let Some(icon) = load_window_icon() {
        viewport = viewport.with_icon(Arc::new(icon));
    }

    let options = eframe::NativeOptions {
        viewport,
        ..Default::default()
    };

    eframe::run_native(
        "AAE Launcher v5.0 — Rust Edition",
        options,
        Box::new(|cc| Ok(Box::new(AAELauncherApp::new(cc)))),
    )
}
